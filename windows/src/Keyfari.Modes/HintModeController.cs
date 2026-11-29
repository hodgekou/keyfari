// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Keyfari.Accessibility;
using Keyfari.Core;
using Keyfari.Input;
using Keyfari.Overlay;
using TopLevelWindows = Keyfari.Accessibility.Windows;

namespace Keyfari.Modes;

/// <summary>
/// Runs one activation of label click mode: query, show labels, read keys, click.
/// The focused window comes first. With <see cref="Settings.HintAllWindows"/> on, the other visible
/// windows are read alongside it: those on the display under the pointer share the short labels
/// and appear together with the focused window, the rest follow with longer labels of their own.
/// </summary>
internal sealed class HintModeController(ModeContext context) : IModeController
{
    /// <summary>How long a click chain waits for the interface to settle before it queries again.</summary>
    public static readonly TimeSpan ChainDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// How long the first labels wait for the other windows on the pointer's display once the
    /// focused window is known. A window that takes longer joins the later ones.
    /// </summary>
    private static readonly TimeSpan NearbyDeadline = TimeSpan.FromMilliseconds(300);

    /// <summary>How long the windows on other displays may take before they go without labels.</summary>
    private static readonly TimeSpan DistantDeadline = TimeSpan.FromMilliseconds(2500);

    /// <summary>
    /// How many text regions recognition found last time, per application. It sizes the block of
    /// labels set aside for recognition, which has to be decided before recognition finishes.
    /// Only touched on the UI thread.
    /// </summary>
    private static readonly Dictionary<string, int> DetectedCounts = new(StringComparer.Ordinal);

    private const int DefaultReserve = 40;

    /// <summary>An element with a label, and what is needed to click it.</summary>
    /// <param name="Element">The element.</param>
    /// <param name="AppId">The application it belongs to, for label memory and statistics.</param>
    /// <param name="Window">The window the element was read from, checked before the click; null for a taskbar button.</param>
    /// <param name="IsBackground">Whether that window has to come forward before it takes a click.</param>
    /// <param name="IsSecondary">Whether its label came from the block for later windows, which is not remembered.</param>
    private sealed record Target(ElementSnapshot Element, string AppId, WindowInfo? Window, bool IsBackground, bool IsSecondary = false);

    /// <summary>What one background window turned out to hold.</summary>
    private sealed record WindowResult(BackgroundWindow Window, IReadOnlyList<QueriedElement> Elements);

    /// <summary>Cancels the query, the background windows and text recognition of one generation.</summary>
    private CancellationTokenSource? queryCancellation;
    private CancellationTokenSource? deadlineCancellation;
    /// <summary>Counts the queries, so results of an abandoned one are recognised and dropped.</summary>
    private int generation;

    /// <summary>The focused window's elements, once known, and the window for text recognition.</summary>
    private (IReadOnlyList<QueriedElement> Elements, WindowInfo? Window)? focused;
    /// <summary>The background windows of this query, or null while they are still being listed.</summary>
    private IReadOnlyList<BackgroundWindow>? windows;
    /// <summary>Results by position in <see cref="windows"/>.</summary>
    private readonly Dictionary<int, WindowResult> windowResults = [];
    /// <summary>Positions in <see cref="windows"/> that are on the display under the pointer.</summary>
    private readonly HashSet<int> nearby = [];
    /// <summary>Positions in <see cref="windows"/> whose elements already carry labels.</summary>
    private readonly HashSet<int> labelled = [];
    private bool nearbyExpired;
    private bool distantExpired;
    private bool hasShownFirstLabels;
    private bool hasAddedDistantLabels;
    /// <summary>Whether text recognition is still running and may add labels.</summary>
    private bool isDetecting;

    private List<Target> targets = [];
    private List<string> labels = [];
    /// <summary>Labels generated together with the shown ones and kept for elements that recognition adds.</summary>
    private List<string> reservedLabels = [];
    /// <summary>The application of the focused window of this query.</summary>
    private string appId = "";
    private HintSession? session;
    /// <summary>Where a drag starts, once the user picked an element up. The next label ends the drag.</summary>
    private Target? dragStart;
    private bool isActive;

    private Settings Settings => context.Settings;

    public bool Start()
    {
        context.Interceptor.SwallowOnly = null;
        // Keys are swallowed from the first moment so that nothing typed during the query reaches the application.
        if (!context.Interceptor.Start(stroke => Guarded(() => Handle(stroke)), _ => { })) return false;
        isActive = true;
        RunQuery(TimeSpan.Zero);
        return true;
    }

    public void Stop()
    {
        if (!isActive) return;
        isActive = false;
        // Whatever goes wrong on the way out, the keyboard is given back and the labels go away.
        try
        {
            CancelTasks();
            ClearState();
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

    /// <summary>Runs a key handler; a failure ends the mode instead of leaving the keyboard swallowed.</summary>
    private void Guarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Log.Error("hint", "Handling a key failed", exception);
            Stop();
        }
    }

    private void Forget(Task task) => task.Forget("hint", Stop);

    private bool IsCurrent(int queryGeneration) => isActive && generation == queryGeneration;

    private void CancelTasks()
    {
        // The generation moves first: a cancelled continuation that runs inline already sees it.
        generation++;
        queryCancellation?.Cancel();
        queryCancellation = null;
        deadlineCancellation?.Cancel();
        deadlineCancellation = null;
    }

    private void ClearState()
    {
        session = null;
        dragStart = null;
        targets = [];
        labels = [];
        reservedLabels = [];
        focused = null;
        windows = null;
        windowResults.Clear();
        nearby.Clear();
        labelled.Clear();
        nearbyExpired = false;
        distantExpired = false;
        hasShownFirstLabels = false;
        hasAddedDistantLabels = false;
        isDetecting = false;
    }

    // Query

    private void RunQuery(TimeSpan delay)
    {
        CancelTasks();
        var queryGeneration = generation;
        var cancellation = queryCancellation = new CancellationTokenSource();
        Forget(RunQueryAsync(delay, queryGeneration, cancellation.Token));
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
        var started = Stopwatch.GetTimestamp();
        appId = target.AppId;
        QueryBackgroundWindows(target.Window, queryGeneration, cancellationToken);

        var found = await FocusedElements.QueryAsync(context.Query, target, Settings.HintTaskbar, cancellationToken);
        if (!IsCurrent(queryGeneration)) return;
        Log.Notice("hint", $"Found {found.Count} elements after {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0} ms");

        focused = (found, target.Window);
        StartDeadline(NearbyDeadline, queryGeneration, () => nearbyExpired = true);
        Advance();
    }

    /// <summary>Lists the other visible windows and reads each of them.</summary>
    private void QueryBackgroundWindows(WindowInfo? focusedWindow, int queryGeneration, CancellationToken cancellationToken)
    {
        if (!Settings.HintAllWindows)
        {
            windows = [];
            return;
        }
        Forget(QueryBackgroundWindowsAsync(focusedWindow?.Handle ?? 0, queryGeneration, cancellationToken));
    }

    private async Task QueryBackgroundWindowsAsync(nint focusedHandle, int queryGeneration, CancellationToken cancellationToken)
    {
        var pointer = MouseSynthesizer.PointerPosition();
        var displays = TopLevelWindows.DisplayBounds();
        var ignoredApps = Settings.IgnoredApps;
        var found = await Task.Run(() => BackgroundWindows.List(focusedHandle, ignoredApps), cancellationToken);
        if (!IsCurrent(queryGeneration)) return;

        windows = found;
        int? pointerDisplay = null;
        if (pointer is { } location)
        {
            for (var index = 0; index < displays.Count; index++)
            {
                if (!displays[index].Contains(location)) continue;
                pointerDisplay = index;
                break;
            }
        }
        for (var index = 0; index < found.Count; index++)
        {
            if (ScreenGeometry.IndexOfScreen(found[index].Info.Frame, displays) == pointerDisplay) nearby.Add(index);
            Forget(ReadAsync(found[index], index, queryGeneration, cancellationToken));
        }
        Advance();
    }

    private async Task ReadAsync(BackgroundWindow window, int index, int queryGeneration, CancellationToken cancellationToken)
    {
        var elements = await BackgroundWindows.ElementsAsync(context.Query, window, cancellationToken);
        if (!IsCurrent(queryGeneration)) return;
        windowResults[index] = new WindowResult(window, elements);
        Advance();
    }

    private void StartDeadline(TimeSpan duration, int queryGeneration, Action expire)
    {
        deadlineCancellation?.Cancel();
        var cancellation = deadlineCancellation = new CancellationTokenSource();
        Forget(DeadlineAsync(duration, queryGeneration, expire, cancellation.Token));
    }

    private async Task DeadlineAsync(TimeSpan duration, int queryGeneration, Action expire, CancellationToken cancellationToken)
    {
        await Task.Delay(duration, cancellationToken);
        if (!IsCurrent(queryGeneration)) return;
        expire();
        Advance();
    }

    /// <summary>Shows whatever has become ready. Called whenever a result or a deadline arrives.</summary>
    private void Advance()
    {
        if (!isActive || focused is not { } current) return;

        if (!hasShownFirstLabels)
        {
            // Wait for the windows next to the focused one, but not for long.
            var nearbyReady = windows is not null && nearby.All(windowResults.ContainsKey);
            if (!nearbyReady && !nearbyExpired) return;
            hasShownFirstLabels = true;
            var ready = nearby.Order().Where(windowResults.ContainsKey).ToList();
            labelled.UnionWith(ready);
            ShowFirstLabels(current.Elements, ready.Select(index => windowResults[index]).ToList(), current.Window);
            if (!isActive) return;
            DetectText(current.Window, current.Elements);
            StartDeadline(DistantDeadline, generation, () => distantExpired = true);
        }

        if (hasAddedDistantLabels || windows is null) return;
        var allRead = Enumerable.Range(0, windows.Count).All(windowResults.ContainsKey);
        if (!allRead && !distantExpired) return;
        hasAddedDistantLabels = true;
        deadlineCancellation?.Cancel();
        deadlineCancellation = null;
        var rest = Enumerable.Range(0, windows.Count)
            .Where(index => !labelled.Contains(index) && windowResults.ContainsKey(index))
            .Select(index => windowResults[index])
            .ToList();
        AddDistantLabels(rest);
    }

    // Labels

    /// <summary>
    /// The letter kept out of the first labels so later windows can have labels of their own.
    /// Only needed when later windows can exist at all.
    /// </summary>
    private char? SecondaryLead => Settings.HintAllWindows ? StableLabels.SecondaryLead(Settings.HintAlphabet) : null;

    /// <summary>Whether text recognition runs for this query: it reads the focused window, so there has to be one.</summary>
    private bool Detects(WindowInfo? window) => context.Vision is not null && window is not null;

    private void ShowFirstLabels(IReadOnlyList<QueriedElement> focusedElements, IReadOnlyList<WindowResult> nearbyResults, WindowInfo? window)
    {
        var found = focusedElements.Select(element => new Target(element.Snapshot, element.AppId, window, IsBackground: false)).ToList();
        foreach (var result in nearbyResults)
        {
            found.AddRange(result.Elements.Select(element => new Target(element.Snapshot, element.AppId, result.Window.Info, IsBackground: true)));
        }
        // With recognition on, an empty tree is not the end: the text regions may still arrive.
        // Neither is it with more windows still being read.
        var moreToCome = Detects(window) || (Settings.HintAllWindows && !hasAddedDistantLabels);
        if (found.Count == 0 && !moreToCome)
        {
            context.Warn();
            Stop();
            return;
        }

        // All labels are generated at once, including a block for recognition, so the ones added
        // later can never be a prefix of the ones already on screen, or the other way round.
        var reserve = Detects(window) ? DetectedCounts.GetValueOrDefault(appId, DefaultReserve) + 10 : 0;
        var all = context.Host.Labels.Assign(
            found.Select(target => target.Element).ToList(),
            found.Select(target => target.AppId).ToList(),
            Settings.HintAlphabet,
            reserve,
            useMemory: Settings.StableLabels,
            excludedLead: SecondaryLead);

        targets = found;
        labels = all.Take(found.Count).ToList();
        reservedLabels = all.Skip(found.Count).ToList();
        session = new HintSession(labels);
        context.Overlay.ShowHints(labels.Zip(found, (label, target) => new HintItem(label, target.Element.ClickPoint)).ToList());
    }

    /// <summary>
    /// Adds labels for the windows that were not part of the first labels: those on other
    /// displays, and any on the pointer's display that took too long.
    /// </summary>
    private void AddDistantLabels(IReadOnlyList<WindowResult> results)
    {
        var added = results
            .SelectMany(result => result.Elements.Select(element => new Target(element.Snapshot, element.AppId, result.Window.Info, IsBackground: true, IsSecondary: true)))
            .ToList();
        if (added.Count == 0 || SecondaryLead is not { } lead || session is null)
        {
            FinishIfEmpty();
            return;
        }
        var newLabels = StableLabels.SecondaryLabels(added.Count, Settings.HintAlphabet, lead, labels.Concat(reservedLabels).ToList());
        if (newLabels.Count != added.Count)
        {
            FinishIfEmpty();
            return;
        }
        Log.Notice("hint", $"Adding {added.Count} elements from {results.Count} more windows");
        Append(added, newLabels);
    }

    /// <summary>
    /// Adds labels for on-screen text once recognition finishes. The labels already shown do not change.
    /// Only the focused window is read this way: recognition is too slow to run on every window.
    /// </summary>
    private void DetectText(WindowInfo? window, IReadOnlyList<QueriedElement> existing)
    {
        if (context.Vision is not { } vision || window is null || queryCancellation is not { } cancellation) return;
        isDetecting = true;
        Forget(DetectTextAsync(vision, window, existing.Select(element => element.Snapshot).ToList(), generation, cancellation.Token));
    }

    private async Task DetectTextAsync(
        VisionAugmenter vision, WindowInfo window, IReadOnlyList<ElementSnapshot> existing, int queryGeneration, CancellationToken cancellationToken)
    {
        var extras = await vision.AdditionalElementsAsync(window.Frame, existing, cancellationToken);
        if (!IsCurrent(queryGeneration) || session is null) return;

        DetectedCounts[appId] = extras.Count;
        // More regions than reserved labels: the rest go without, and the reserve grows next time.
        var added = extras.Take(reservedLabels.Count).Select(element => new Target(element, appId, window, IsBackground: false)).ToList();
        isDetecting = false;
        if (added.Count == 0)
        {
            FinishIfEmpty();
            return;
        }
        var newLabels = reservedLabels.Take(added.Count).ToList();
        reservedLabels.RemoveRange(0, added.Count);
        Append(added, newLabels);
    }

    private void Append(IReadOnlyList<Target> added, IReadOnlyList<string> newLabels)
    {
        if (session is not { } current) return;
        targets.AddRange(added);
        labels.AddRange(newLabels);
        current.Append(newLabels);
        context.Overlay.AppendHints(
            newLabels.Zip(added, (label, target) => new HintItem(label, target.Element.ClickPoint)).ToList(),
            current.Prefix);
    }

    /// <summary>Leaves the mode once nothing has a label and nothing more can arrive.</summary>
    private void FinishIfEmpty()
    {
        if (targets.Count > 0 || isDetecting || !hasAddedDistantLabels) return;
        context.Warn();
        Stop();
    }

    // Keys

    private void Handle(KeyStroke stroke)
    {
        if (context.OnShortcut(stroke)) return;

        if (session is not { } current)
        {
            // Still querying: only leaving the mode makes sense.
            if (stroke.KeyCode == KeyCode.Escape) Stop();
            return;
        }

        switch (current.Handle(stroke))
        {
            case HintEvent.Updated updated:
                context.Overlay.Update(updated.Prefix);
                break;
            case HintEvent.Rejected:
                context.Warn();
                break;
            case HintEvent.Rotate:
                context.Overlay.Rotate();
                break;
            case HintEvent.PickedUp pickedUp:
                // Nothing is sent yet: the drag happens once its end is known, so Esc undoes it for free.
                dragStart = targets[pickedUp.Index];
                current.ClearPrefix();
                context.Overlay.Update("");
                context.Overlay.MarkDragStart(dragStart.Element.ClickPoint);
                break;
            case HintEvent.Matched matched:
                if (dragStart is { } start)
                {
                    Drag(start, targets[matched.Index]);
                    return;
                }
                var target = targets[matched.Index];
                if (Settings.StableLabels && !target.IsSecondary
                    && context.Host.Labels.Remember(labels[matched.Index], target.Element, target.AppId, DateTimeOffset.Now))
                {
                    context.Host.SaveLabels();
                }
                Perform(matched.Action, target);
                break;
            case HintEvent.Exit:
                Stop();
                break;
        }
    }

    private void Drag(Target start, Target end)
    {
        Stop();
        // Both ends were labelled earlier; either window may have moved or been covered since.
        if (!MayClick(start) || !MayClick(end))
        {
            context.Refuse("The window changed before the drag, so nothing was dragged.");
            return;
        }
        DragAsync(start, end).Forget("hint");
    }

    private static bool MayClick(Target target) => ClickGuard.MayClick(target.Window, target.Element, target.Element.ClickPoint);

    private async Task DragAsync(Target start, Target end)
    {
        await MouseSynthesizer.DragAsync(start.Element.ClickPoint, end.Element.ClickPoint);
        context.Succeed(1);
        context.RecordClick(start.AppId, 1, true);
    }

    private void Perform(ClickAction action, Target target)
    {
        // A chain stops on text fields, otherwise the text typed next would be read as labels.
        var continues = Settings.ChainClicks && action != ClickAction.MoveOnly && !target.Element.AcceptsText;
        if (continues)
        {
            CancelTasks();
            ClearState();
            context.Overlay.Hide();
        }
        else
        {
            Stop();
        }

        var point = target.Element.ClickPoint;
        void Click()
        {
            MouseSynthesizer.Perform(action, point);
            context.RememberClick(target.Element, target.AppId, action);
            context.Succeed(action.ClickCount());
            context.RecordClick(target.AppId, action.ClickCount(), true);
        }

        // Moving the pointer cannot do harm, so only clicks are checked.
        if (action == ClickAction.MoveOnly)
        {
            Click();
            return;
        }
        if (!target.IsBackground || target.Window is not { } window)
        {
            // The labels were drawn a while ago; the window may have moved or been covered since.
            if (!MayClick(target))
            {
                context.Refuse("The window changed before the click, so nothing was clicked.");
                if (continues) Stop();
                return;
            }
            Click();
            if (continues) RunQuery(ChainDelay);
            return;
        }
        // The window is in the background: it comes forward first and takes the click once it listens.
        Forget(BringForwardAndClickAsync(window, point, Click, continues));
    }

    private async Task BringForwardAndClickAsync(WindowInfo window, Point point, Action click, bool continues)
    {
        var ready = await BackgroundWindows.BringForwardAsync(window, point, CancellationToken.None);
        // Esc may have ended the chain while the window came forward; then nothing is clicked.
        if (continues && !isActive) return;
        if (!ready)
        {
            context.Refuse("The window changed before the click, so nothing was clicked.");
            if (continues) Stop();
            return;
        }
        click();
        if (continues && isActive) RunQuery(ChainDelay);
    }
}
