// SPDX-License-Identifier: GPL-3.0-only

using global::Windows.Win32.Foundation;
using global::Windows.Win32.UI.Accessibility;
using Keyfari.Core;

namespace Keyfari.Accessibility;

/// <summary>
/// The UI Automation client and its prepared requests. It is created, used and released on the
/// query thread of one <see cref="ElementQuery"/> only.
/// </summary>
internal sealed class AutomationClient : IDisposable
{
    /// <summary>The taskbar has a few dozen buttons; this leaves room for a crowded notification area.</summary>
    private const int TaskbarNodeBudget = 1500;

    /// <summary>
    /// How long a process whose tree did not arrive in one request is read element by element.
    /// It expires because a request can also time out while the application is only briefly busy.
    /// </summary>
    private const long LargeTreeMemoryMilliseconds = 5 * 60 * 1000;

    private const string TaskbarAppId = "explorer.exe";

    private static readonly HashSet<string> TaskbarButtonRoles = ["Button", "SplitButton", "MenuItem"];

    private readonly IUIAutomation2 automation;
    private readonly IUIAutomationCondition controlView;
    private readonly IUIAutomationCondition documentTargets;
    private readonly RequestPair hintRequests;
    private readonly RequestPair scrollRequests;
    private readonly Dictionary<int, long> largeTrees = [];
    private uint appliedTimeout;

    public AutomationClient()
    {
        // CUIAutomation8 is the client that honours IUIAutomation2's timeouts.
        automation = (IUIAutomation2)new CUIAutomation8();
        controlView = automation.ControlViewCondition;
        documentTargets = CreateDocumentTargets();
        hintRequests = CreateRequests(HintProperties.Ids);
        scrollRequests = CreateRequests(ScrollProperties.Ids);
    }

    /// <summary>
    /// Two requests for the same properties. The subtree request fetches a whole window in one
    /// cross-process call, keeping only cached copies of the elements. The element request fetches
    /// one element at a time and keeps live references, so that its children can be asked for in
    /// turn; it is the fallback for trees too large to arrive within the timeout.
    /// </summary>
    private readonly record struct RequestPair(IUIAutomationCacheRequest Subtree, IUIAutomationCacheRequest Element);

    private RequestPair CreateRequests(UIA_PROPERTY_ID[] properties)
    {
        var subtree = automation.CreateCacheRequest();
        var element = automation.CreateCacheRequest();
        foreach (var id in properties)
        {
            subtree.AddProperty(id);
            element.AddProperty(id);
        }
        // The control view leaves out the purely structural nodes that the raw view adds.
        subtree.TreeScope = TreeScope.TreeScope_Subtree;
        subtree.TreeFilter = controlView;
        subtree.AutomationElementMode = AutomationElementMode.AutomationElementMode_None;
        element.TreeScope = TreeScope.TreeScope_Element;
        element.TreeFilter = controlView;
        element.AutomationElementMode = AutomationElementMode.AutomationElementMode_Full;
        return new RequestPair(subtree, element);
    }

    /// <summary>
    /// What is worth a label inside a document: visible control elements that can be invoked,
    /// toggled, selected or expanded, and links and text fields. It stands in for the search keys
    /// that the macOS version hands to AXUIElementsForSearchPredicate.
    /// </summary>
    private IUIAutomationCondition CreateDocumentTargets()
    {
        var parts = new List<IUIAutomationCondition>();
        try
        {
            foreach (var pattern in (UIA_PROPERTY_ID[])[
                UIA_PROPERTY_ID.UIA_IsInvokePatternAvailablePropertyId,
                UIA_PROPERTY_ID.UIA_IsTogglePatternAvailablePropertyId,
                UIA_PROPERTY_ID.UIA_IsSelectionItemPatternAvailablePropertyId,
                UIA_PROPERTY_ID.UIA_IsExpandCollapsePatternAvailablePropertyId])
            {
                parts.Add(automation.CreatePropertyCondition(pattern, true));
            }
            foreach (var controlType in (UIA_CONTROLTYPE_ID[])[
                UIA_CONTROLTYPE_ID.UIA_HyperlinkControlTypeId,
                UIA_CONTROLTYPE_ID.UIA_EditControlTypeId,
                UIA_CONTROLTYPE_ID.UIA_ComboBoxControlTypeId])
            {
                // Control types are compared as VT_I4.
                parts.Add(automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_ControlTypePropertyId, (int)controlType));
            }
            var anyTarget = automation.CreateOrConditionFromNativeArray([.. parts], parts.Count);
            parts.Add(anyTarget);
            var onScreen = automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_IsOffscreenPropertyId, false);
            parts.Add(onScreen);
            return automation.CreateAndConditionFromNativeArray([controlView, onScreen, anyTarget], 3);
        }
        finally
        {
            // The combined condition holds its own references to its parts.
            foreach (var part in parts) ComObjects.Release(part);
        }
    }

    /// <summary>Applies the timeout to connecting to an application and to each request it answers.</summary>
    public void ApplyTimeout(TimeSpan timeout)
    {
        var milliseconds = (uint)Math.Clamp(timeout.TotalMilliseconds, 1, int.MaxValue);
        if (milliseconds == appliedTimeout) return;
        automation.ConnectionTimeout = milliseconds;
        automation.TransactionTimeout = milliseconds;
        appliedTimeout = milliseconds;
    }

    public IReadOnlyList<QueriedElement> QueryWindow(WindowInfo window, int budget, CancellationToken cancellationToken)
    {
        var hwnd = new HWND(window.Handle);
        var processId = window.ProcessId;
        var appId = window.AppId;
        // A packaged application's frame may have been described by its host process; the elements belong to the application.
        var className = TopLevelWindows.ClassName(hwnd);
        if (className == TopLevelWindows.FrameHostClass)
        {
            var owner = TopLevelWindows.OwningProcess(hwnd, className);
            if (owner != 0 && owner != processId)
            {
                processId = owner;
                appId = Windows.AppIdOf(owner);
            }
        }

        var tree = ReadTree(hwnd, processId, window.Frame, budget, cancellationToken);
        if (tree is null) return [];
        var identities = tree.StableIdentities("");
        var result = new List<QueriedElement>();
        foreach (var index in tree.HintableIndices())
        {
            result.Add(new QueriedElement(tree.Snapshot(index, ElementSource.Window, identities[index]), processId, appId));
        }
        return result;
    }

    public IReadOnlyList<QueriedElement> QueryTaskbar(CancellationToken cancellationToken)
    {
        var displays = Windows.DisplayBounds();
        var result = new List<QueriedElement>();
        var taskbars = TopLevelWindows.Taskbars();
        for (var position = 0; position < taskbars.Count; position++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hwnd = taskbars[position];
            if (!TopLevelWindows.IsShown(hwnd)) continue;
            var processId = TopLevelWindows.ProcessOf(hwnd);
            var tree = ReadTree(hwnd, processId, TopLevelWindows.Frame(hwnd), TaskbarNodeBudget, cancellationToken);
            if (tree is null) continue;

            var prefix = position == 0
                ? $"{TopLevelWindows.PrimaryTaskbarClass}/"
                : $"{TopLevelWindows.SecondaryTaskbarClass}[{position - 1}]/";
            var identities = tree.StableIdentities(prefix);
            foreach (var index in TaskbarButtons(tree))
            {
                var snapshot = tree.Snapshot(index, ElementSource.Taskbar, identities[index]);
                // An auto-hiding taskbar keeps its buttons while it is parked beyond the edge of the display.
                if (!ScreenGeometry.IsOnScreen(snapshot.Frame, displays)) continue;
                result.Add(new QueriedElement(snapshot, processId, TaskbarAppId));
            }
        }
        return result;
    }

    /// <summary>
    /// Every button on the taskbar is clickable, but the Windows 11 taskbar does not offer a pattern
    /// on all of them, so buttons count as well as what <see cref="Hintability"/> picks.
    /// </summary>
    private static List<int> TaskbarButtons(ElementTree tree)
    {
        var indices = new SortedSet<int>(tree.HintableIndices());
        for (var index = 1; index < tree.Count; index++)
        {
            if (TaskbarButtonRoles.Contains(tree[index].Role)) indices.Add(index);
        }
        return [.. indices];
    }

    public IReadOnlyList<Rect> QueryScrollAreas(WindowInfo window, int maximumAreas, int budget, CancellationToken cancellationToken)
    {
        IReadOnlyList<Rect> fallback = window.Frame.IsEmpty ? [] : [window.Frame];
        var hwnd = new HWND(window.Handle);
        var root = Root(hwnd, window.ProcessId, scrollRequests, searchesDocuments: false, out var children);
        if (root is null) return fallback;

        var areas = new List<Rect>();
        var clip = window.Frame.IsEmpty ? TopLevelWindows.Frame(hwnd) : window.Frame;
        TreeWalk.Run(root, clip, children, budget, cancellationToken,
            (IUIAutomationElement element, Rect state, out Rect childState) =>
            {
                childState = state;
                var properties = ScrollProperties.Read(element);
                if (properties.IsOffscreen) return false;
                if (!properties.IsScrollable) return true;
                // Nested scroll areas are reached by scrolling the outer one, so the walk stops here.
                if (properties.Frame.Intersection(state) is { IsEmpty: false } visible) areas.Add(visible);
                return false;
            });

        if (areas.Count == 0) return fallback;
        return areas.OrderByDescending(area => area.Area).Take(Math.Max(maximumAreas, 1)).ToList();
    }

    private ElementTree? ReadTree(HWND hwnd, int processId, Rect clip, int budget, CancellationToken cancellationToken)
    {
        var root = Root(hwnd, processId, hintRequests, searchesDocuments: true, out var children);
        return root is null ? null : ElementTree.Read(root, clip, children, budget, cancellationToken);
    }

    /// <summary>
    /// The window's element with its tree. The whole tree is asked for in one request; when that
    /// does not arrive within the timeout, the window is read again element by element, which
    /// respects the node budget and cancellation along the way, and the process is remembered so
    /// that the next activation does not wait for the timeout first.
    ///
    /// Read element by element, a browser page would take one request per node. As on macOS, where
    /// web areas are searched instead of walked, a document is asked once for all its targets, and
    /// they become its children without being walked into. Chromium answers one search far faster.
    /// </summary>
    private IUIAutomationElement? Root(
        HWND hwnd, int processId, RequestPair requests, bool searchesDocuments, out ChildSource children)
    {
        children = (IUIAutomationElement element, out bool areLeaves) =>
        {
            areLeaves = false;
            return element.GetCachedChildren();
        };
        if (!IsLargeTree(processId))
        {
            try
            {
                return automation.ElementFromHandleBuildCache(hwnd, requests.Subtree);
            }
            catch (Exception exception) when (ComErrors.IsTimeout(exception))
            {
                var now = Environment.TickCount64;
                if (largeTrees.Count >= 64)
                {
                    foreach (var (expired, _) in largeTrees.Where(entry => entry.Value <= now).ToList()) largeTrees.Remove(expired);
                }
                largeTrees[processId] = now + LargeTreeMemoryMilliseconds;
            }
            catch (Exception exception) when (ComErrors.IsProviderFailure(exception))
            {
                return null;
            }
        }

        var condition = controlView;
        var targets = documentTargets;
        var request = requests.Element;
        children = (IUIAutomationElement element, out bool areLeaves) =>
        {
            areLeaves = searchesDocuments && element.CachedControlType == UIA_CONTROLTYPE_ID.UIA_DocumentControlTypeId;
            return areLeaves
                ? element.FindAllBuildCache(TreeScope.TreeScope_Descendants, targets, request)
                : element.FindAllBuildCache(TreeScope.TreeScope_Children, condition, request);
        };
        try
        {
            return automation.ElementFromHandleBuildCache(hwnd, request);
        }
        catch (Exception exception) when (ComErrors.IsProviderFailure(exception))
        {
            return null;
        }
    }

    private bool IsLargeTree(int processId)
    {
        if (!largeTrees.TryGetValue(processId, out var expiry)) return false;
        if (Environment.TickCount64 < expiry) return true;
        largeTrees.Remove(processId);
        return false;
    }

    public void Dispose()
    {
        ComObjects.Release(hintRequests.Subtree);
        ComObjects.Release(hintRequests.Element);
        ComObjects.Release(scrollRequests.Subtree);
        ComObjects.Release(scrollRequests.Element);
        ComObjects.Release(documentTargets);
        ComObjects.Release(controlView);
        ComObjects.Release(automation);
    }
}
