// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Accessibility;
using Keyfari.Core;
using TopLevelWindows = Keyfari.Accessibility.Windows;

namespace Keyfari.Modes;

/// <summary>A window on screen that does not have the keyboard focus.</summary>
/// <param name="Info">The window.</param>
/// <param name="Occluders">Frames of the windows in front of it, when it was listed.</param>
internal sealed record BackgroundWindow(WindowInfo Info, IReadOnlyList<Rect> Occluders);

/// <summary>What the modes share when they reach into windows that do not have the keyboard focus.</summary>
internal static class BackgroundWindows
{
    /// <summary>How long a window that was brought forward needs before it takes a click.</summary>
    public static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(150);

    /// <summary>The most background windows read in one activation, counted from the front.</summary>
    public const int Limit = 12;

    /// <summary>How many nodes one background window may cost; less than the focused window, which matters most.</summary>
    private const int NodeBudget = 1500;

    /// <summary>A window smaller than this in either direction is a tooltip or an indicator, not a window to work in.</summary>
    private const double MinimumSide = 80;

    /// <summary>Below this visible share a window is treated as covered.</summary>
    private const double MinimumVisibleFraction = 0.08;

    /// <summary>
    /// How many windows are listed before filtering. The ones left out below still cover the
    /// ones behind them, so the limit is applied only to the windows that are kept.
    /// </summary>
    private const int CandidateLimit = 64;

    /// <summary>
    /// The visible windows other than <paramref name="focused"/>, front to back, at most <see cref="Limit"/>.
    /// Blocking: it asks Windows about every window, so call it off the UI thread.
    /// </summary>
    /// <param name="focused">The focused window, which is read separately; 0 when there is none.</param>
    /// <param name="ignoredApps">Applications whose windows are left alone.</param>
    public static IReadOnlyList<BackgroundWindow> List(nint focused, IReadOnlyList<string> ignoredApps)
    {
        var ignored = ignoredApps.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var excluded = new HashSet<int> { Environment.ProcessId };
        var result = new List<BackgroundWindow>();
        foreach (var window in TopLevelWindows.VisibleWindows(focused, excluded, CandidateLimit))
        {
            if (result.Count >= Limit) break;
            var frame = window.Frame;
            if (!Safely.IsUsable(frame) || frame.Width < MinimumSide || frame.Height < MinimumSide) continue;
            if (ignored.Contains(window.AppId)) continue;
            // Windows drops input sent to a process that runs at a higher integrity level, so a
            // label on an administrator's window would do nothing.
            if (TopLevelWindows.IsElevated(window.ProcessId)) continue;
            var inFront = TopLevelWindows.FramesInFrontOf(window.Handle);
            if (WindowOcclusion.VisibleFraction(frame, inFront) < MinimumVisibleFraction) continue;
            result.Add(new BackgroundWindow(window, inFront));
        }
        return result;
    }

    /// <summary>Everything in <paramref name="window"/> that should get a label and is not covered by a window in front.</summary>
    public static async Task<IReadOnlyList<QueriedElement>> ElementsAsync(
        ElementQuery query, BackgroundWindow window, CancellationToken cancellationToken)
    {
        var found = await Safely.QueryAsync(
            () => query.QueryWindowAsync(window.Info, NodeBudget, cancellationToken), "background window");
        return found
            .Where(element => Safely.IsUsable(element.Snapshot.Frame))
            .Where(element =>
            {
                var point = element.Snapshot.ClickPoint;
                return window.Info.Frame.Contains(point) && WindowOcclusion.IsVisible(point, window.Occluders);
            })
            .Select(element => element.AppId.Length > 0 ? element : element with { AppId = window.Info.AppId })
            .ToList();
    }

    /// <summary>
    /// Brings <paramref name="window"/> to the front and waits until it listens. A click on a window
    /// in the background mostly just activates it, so it comes forward first, like it would
    /// under a real pointer, and the click then lands on a window that listens.
    /// </summary>
    /// <returns>
    /// Whether the click at <paramref name="point"/> may go ahead: false when Windows refused to bring the
    /// window forward, when it was cancelled, or when the window is no longer where its labels were drawn.
    /// A click sent anyway would land on whatever window is there now.
    /// </returns>
    public static async Task<bool> BringForwardAsync(WindowInfo window, Point point, CancellationToken cancellationToken)
    {
        var handle = window.Handle;
        // Off the UI thread: arranging another process's window can wait on that process.
        var raised = await Task.Run(() => TopLevelWindows.BringToFront(handle), CancellationToken.None);
        if (!raised)
        {
            Log.Notice("windows", "Windows refused to bring a background window forward; nothing is clicked");
            return false;
        }
        try
        {
            await Task.Delay(SettleDelay, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        return ClickGuard.IsStillThere(window, point);
    }
}
