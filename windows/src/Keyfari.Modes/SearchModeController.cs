// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Accessibility;
using Keyfari.Core;
using Keyfari.Input;
using Keyfari.Overlay;

namespace Keyfari.Modes;

/// <summary>
/// Runs one activation of search click mode: query, filter by typed text, act on Enter.
/// The focused window is searched first. With <see cref="Settings.HintAllWindows"/> on, the other visible
/// windows are read alongside it and join the search as they arrive, after the focused window's elements.
/// </summary>
internal sealed class SearchModeController(ModeContext context) : IModeController
{
    /// <summary>How long a second Enter may follow a click to turn it into a double click.</summary>
    private static readonly TimeSpan DoubleClickWindow = TimeSpan.FromMilliseconds(300);

    /// <summary>An element that can be searched, and what is needed to click it.</summary>
    /// <param name="Element">The element.</param>
    /// <param name="AppId">The application the element belongs to, for the statistics.</param>
    /// <param name="Window">The window the element was read from, checked before the click; null for a taskbar button.</param>
    /// <param name="IsBackground">Whether that window has to come forward before it takes a click.</param>
    private sealed record Item(ElementSnapshot Element, string AppId, WindowInfo? Window, bool IsBackground);

    private CancellationTokenSource? cancellation;
    /// <summary>Counts the queries, so results of an abandoned one are recognised and dropped.</summary>
    private int generation;
    /// <summary>What the focused window holds, with recognized text once it arrived.</summary>
    private List<Item> focusedItems = [];
    /// <summary>What each background window holds, by its position from the front.</summary>
    private readonly Dictionary<int, List<Item>> windowItems = [];
    /// <summary>Everything that is searched, in the order the session knows it.</summary>
    private List<Item> items = [];
    private string appId = "";
    /// <summary>The element of the click that a second Enter would double.</summary>
    private Item? armedItem;
    private SearchSession? session;
    /// <summary>The key strokes that changed the session, replayed when more elements join.</summary>
    private readonly List<KeyStroke> appliedStrokes = [];
    /// <summary>Set while waiting for the second Enter of a double click.</summary>
    private Point? armedPoint;
    private bool isActive;

    private Settings Settings => context.Settings;

    public bool Start()
    {
        context.Interceptor.SwallowOnly = null;
        if (!context.Interceptor.Start(stroke => Guarded(() => Handle(stroke)), _ => { })) return false;
        isActive = true;
        RunQuery(TimeSpan.Zero);
        return true;
    }

    public void Stop()
    {
        if (!isActive) return;
        isActive = false;
        try
        {
            CancelTasks();
            session = null;
            ClearItems();
            appliedStrokes.Clear();
            armedPoint = null;
            armedItem = null;
        }
        finally
        {
            try
            {
                context.Overlay.Hide();
            }
            finally
            {
                try
                {
                    context.Interceptor.Stop();
                }
                finally
                {
                    context.OnExit(this);
                }
            }
        }
    }

    private void Guarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Log.Error("search", "Handling a key failed", exception);
            Stop();
        }
    }

    private void Forget(Task task) => task.Forget("search", Stop);

    private bool IsCurrent(int queryGeneration) => isActive && generation == queryGeneration;

    private void CancelTasks()
    {
        generation++;
        cancellation?.Cancel();
        cancellation = null;
    }

    private void ClearItems()
    {
        focusedItems = [];
        windowItems.Clear();
        items = [];
    }

    private void RunQuery(TimeSpan delay)
    {
        CancelTasks();
        var queryGeneration = generation;
        var source = cancellation = new CancellationTokenSource();
        Forget(RunQueryAsync(delay, queryGeneration, source.Token));
    }

    private async Task RunQueryAsync(TimeSpan delay, int queryGeneration, CancellationToken cancellationToken)
    {
        if (delay > TimeSpan.Zero) await Task.Delay(delay, cancellationToken);
        if (!IsCurrent(queryGeneration)) return;
        if (context.Target() is not { } target)
        {
            Stop();
            return;
        }
        appId = target.AppId;
        SearchBackgroundWindows(target.Window, queryGeneration, cancellationToken);
        var found = await FocusedElements.QueryAsync(context.Query, target, Settings.HintTaskbar, cancellationToken);
        if (!IsCurrent(queryGeneration)) return;
        // With recognition on, an empty tree is not the end: the text regions may still arrive.
        // Neither is it while other windows are being read.
        var detects = context.Vision is not null && target.Window is not null;
        if (found.Count == 0 && !detects && !Settings.HintAllWindows)
        {
            context.Warn();
            Stop();
            return;
        }
        Log.Notice("search", $"Searching {found.Count} elements");
        appliedStrokes.Clear();
        focusedItems = found.Select(element => new Item(element.Snapshot, element.AppId, target.Window, IsBackground: false)).ToList();
        Rebuild();
        DetectText(target.Window, found, queryGeneration, cancellationToken);
    }

    /// <summary>Lists the other visible windows and reads each of them.</summary>
    private void SearchBackgroundWindows(WindowInfo? focusedWindow, int queryGeneration, CancellationToken cancellationToken)
    {
        if (!Settings.HintAllWindows) return;
        Forget(SearchBackgroundWindowsAsync(focusedWindow?.Handle ?? 0, queryGeneration, cancellationToken));
    }

    private async Task SearchBackgroundWindowsAsync(nint focusedHandle, int queryGeneration, CancellationToken cancellationToken)
    {
        var ignoredApps = Settings.IgnoredApps;
        var windows = await Task.Run(() => BackgroundWindows.List(focusedHandle, ignoredApps), cancellationToken);
        if (!IsCurrent(queryGeneration)) return;
        for (var index = 0; index < windows.Count; index++)
        {
            Forget(ReadAsync(windows[index], index, queryGeneration, cancellationToken));
        }
    }

    private async Task ReadAsync(BackgroundWindow window, int index, int queryGeneration, CancellationToken cancellationToken)
    {
        var found = await BackgroundWindows.ElementsAsync(context.Query, window, cancellationToken);
        if (!IsCurrent(queryGeneration) || found.Count == 0) return;
        windowItems[index] = found.Select(element => new Item(element.Snapshot, element.AppId, window.Info, IsBackground: true)).ToList();
        // Not before the focused window is known: its elements come first.
        if (session is not null) Rebuild();
    }

    /// <summary>Puts everything found so far in order and searches it for what was typed so far.</summary>
    private void Rebuild()
    {
        static IEnumerable<Item> Sorted(IReadOnlyList<Item> group)
        {
            // Reading order works on the elements alone, so each one is matched back to its item;
            // of equal elements the earlier item comes first, as a stable sort would have it.
            var positions = new Dictionary<ElementSnapshot, Queue<int>>();
            for (var index = 0; index < group.Count; index++)
            {
                if (!positions.TryGetValue(group[index].Element, out var queue)) positions[group[index].Element] = queue = new Queue<int>();
                queue.Enqueue(index);
            }
            return ReadingOrder.Sorted(group.Select(item => item.Element))
                .Select(element => positions.TryGetValue(element, out var queue) && queue.TryDequeue(out var index) ? group[index] : null)
                .OfType<Item>()
                .ToList();
        }

        items = Sorted(focusedItems)
            .Concat(windowItems.Keys.Order().SelectMany(key => Sorted(windowItems[key])))
            .ToList();
        var fresh = new SearchSession(items.Select(item => item.Element.SearchText), Settings.HintAlphabet, context.Transliterator);
        // Whatever was typed so far applies to the new set of elements too.
        foreach (var stroke in appliedStrokes)
        {
            fresh.Handle(stroke);
        }
        session = fresh;
        Render();
    }

    /// <summary>Adds on-screen text to the searchable elements once recognition finishes.</summary>
    private void DetectText(WindowInfo? window, IReadOnlyList<QueriedElement> existing, int queryGeneration, CancellationToken cancellationToken)
    {
        if (context.Vision is not { } vision || window is null) return;
        Forget(DetectTextAsync(vision, window, existing.Select(element => element.Snapshot).ToList(), queryGeneration, cancellationToken));
    }

    private async Task DetectTextAsync(
        VisionAugmenter vision, WindowInfo window, IReadOnlyList<ElementSnapshot> existing, int queryGeneration, CancellationToken cancellationToken)
    {
        var extras = await vision.AdditionalElementsAsync(window.Frame, existing, cancellationToken);
        if (!IsCurrent(queryGeneration) || session is null) return;
        if (extras.Count == 0)
        {
            if (items.Count == 0 && !Settings.HintAllWindows)
            {
                context.Warn();
                Stop();
            }
            return;
        }
        focusedItems.AddRange(extras.Select(element => new Item(element, appId, window, IsBackground: false)));
        Rebuild();
    }

    private void Render()
    {
        if (session is null) return;
        var hints = session.Labels
            .Zip(session.Matches, (label, index) => new HintItem(label, items[index].Element.ClickPoint))
            .ToList();
        var focusFrame = session.FocusedIndex is { } focused ? items[focused].Element.ClippedFrame : (Rect?)null;
        context.Overlay.ShowSearch(session.Query, hints, session.Focus, session.LabelPrefix, focusFrame);
    }

    private void Handle(KeyStroke stroke)
    {
        if (armedPoint is { } point && armedItem is { } armed)
        {
            // Only Enter is intercepted while armed. Its auto-repeat must not count as a second press.
            if (stroke.IsRepeat) return;
            // The first click may have closed or moved the window, or opened another one over the spot.
            if (ClickGuard.MayClick(armed.Window, armed.Element, point))
            {
                MouseSynthesizer.SecondClick(point);
                context.Succeed(1);
                context.RecordClick(armed.AppId, 1, false);
            }
            else
            {
                context.Refuse("The window changed before the click, so nothing was clicked.");
            }
            Stop();
            return;
        }
        if (context.OnShortcut(stroke)) return;

        if (session is not { } current)
        {
            if (stroke.KeyCode == KeyCode.Escape) Stop();
            return;
        }

        switch (current.Handle(stroke))
        {
            case SearchEvent.Updated:
                appliedStrokes.Add(stroke);
                Render();
                break;
            case SearchEvent.Rejected:
                context.Warn();
                break;
            case SearchEvent.Act act:
                Perform(act.Action, items[act.Index]);
                break;
            case SearchEvent.Exit:
                Stop();
                break;
        }
    }

    private void Perform(ClickAction action, Item item)
    {
        var point = item.Element.ClickPoint;
        CancelTasks();
        session = null;
        context.Overlay.Hide();

        // Moving the pointer cannot do harm, so only clicks are checked.
        if (action == ClickAction.MoveOnly)
        {
            Finish(action, item, point);
            return;
        }
        if (!item.IsBackground || item.Window is not { } window)
        {
            // The matches were listed a while ago; the window may have moved or been covered since.
            if (!ClickGuard.MayClick(item.Window, item.Element, point))
            {
                context.Refuse("The window changed before the click, so nothing was clicked.");
                Stop();
                return;
            }
            Finish(action, item, point);
            return;
        }
        // Keys typed while the window comes forward are still swallowed, and Esc still leaves.
        var queryGeneration = generation;
        var source = cancellation = new CancellationTokenSource();
        Forget(BringForwardAndFinishAsync(window, action, item, point, queryGeneration, source.Token));
    }

    private async Task BringForwardAndFinishAsync(
        WindowInfo window, ClickAction action, Item item, Point point, int queryGeneration, CancellationToken cancellationToken)
    {
        var ready = await BackgroundWindows.BringForwardAsync(window, point, cancellationToken);
        if (cancellationToken.IsCancellationRequested || !IsCurrent(queryGeneration)) return;
        if (!ready)
        {
            context.Refuse("The window changed before the click, so nothing was clicked.");
            Stop();
            return;
        }
        Finish(action, item, point);
    }

    private void Finish(ClickAction action, Item item, Point point)
    {
        MouseSynthesizer.Perform(action, point);
        context.RememberClick(item.Element, item.AppId, action);
        context.Succeed(action.ClickCount());
        context.RecordClick(item.AppId, action.ClickCount(), true);

        if (Settings.ChainClicks && action != ClickAction.MoveOnly && !item.Element.AcceptsText)
        {
            ClearItems();
            RunQuery(HintModeController.ChainDelay);
        }
        else if (action == ClickAction.Left)
        {
            // Keep only Enter for a moment: a second press makes this a double click.
            // Every other key goes straight to the application.
            armedPoint = point;
            armedItem = item;
            context.Interceptor.SwallowOnly = new HashSet<ushort> { KeyCode.Enter };
            CancelTasks();
            var source = cancellation = new CancellationTokenSource();
            Forget(DisarmAsync(source.Token));
        }
        else
        {
            Stop();
        }
    }

    private async Task DisarmAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(DoubleClickWindow, cancellationToken);
        Stop();
    }
}
