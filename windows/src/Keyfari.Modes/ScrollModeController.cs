// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Keyfari.Accessibility;
using Keyfari.Core;
using Keyfari.Input;

namespace Keyfari.Modes;

/// <summary>Runs one activation of scroll mode: find scroll areas, outline the active one, scroll on keys.</summary>
internal sealed class ScrollModeController(ModeContext context, WindowInfo window) : IModeController
{
    /// <summary>The digits pick an area, so more than ten could not all be reached by number.</summary>
    private const int MaximumAreas = 10;

    private readonly ScrollSynthesizer scroller = new();
    private CancellationTokenSource? queryCancellation;
    /// <summary>Ends the mode when no key was pressed for the time set in the settings.</summary>
    private CancellationTokenSource? idleCancellation;
    /// <summary>How many keys are down right now. The idle wait does not run while one is held.</summary>
    private int heldKeys;
    private IReadOnlyList<Rect> areas = [];
    private ScrollSession? session;
    private bool isActive;

    private Settings Settings => context.Settings;

    public bool Start()
    {
        context.Interceptor.SwallowOnly = null;
        bool started;
        try
        {
            started = context.Interceptor.Start(
                stroke => Guarded(() => KeyDown(stroke)),
                keyCode => Guarded(() => KeyUp(keyCode)));
        }
        catch
        {
            scroller.Dispose();
            throw;
        }
        if (!started)
        {
            scroller.Dispose();
            return false;
        }
        isActive = true;
        var cancellation = queryCancellation = new CancellationTokenSource();
        QueryAsync(cancellation.Token).Forget("scroll", Stop);
        return true;
    }

    public void Stop()
    {
        if (!isActive) return;
        isActive = false;
        try
        {
            queryCancellation?.Cancel();
            queryCancellation = null;
            idleCancellation?.Cancel();
            idleCancellation = null;
            session = null;
            areas = [];
        }
        finally
        {
            try
            {
                // Wheel input that kept going after the mode ended would scroll whatever is under the pointer.
                scroller.Stop();
                scroller.Dispose();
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
    }

    private void Guarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Log.Error("scroll", "Handling a key failed", exception);
            Stop();
        }
    }

    private async Task QueryAsync(CancellationToken cancellationToken)
    {
        var found = await Safely.QueryAsync(
            () => context.Query.QueryScrollAreasAsync(window, MaximumAreas, cancellationToken), "scroll areas");
        if (!isActive || cancellationToken.IsCancellationRequested) return;
        found = found.Where(area => Safely.IsUsable(area) && !area.IsEmpty).Take(MaximumAreas).ToList();
        Log.Notice("scroll", $"Found {found.Count} scroll areas");
        if (found.Count == 0)
        {
            context.Warn();
            Stop();
            return;
        }
        areas = found;
        session = new ScrollSession(
            found.Count,
            ScrollKeys.Parse(Settings.ScrollKeys, Settings.HalfPageKeys) ?? ScrollKeys.Standard,
            Settings.ArrowKeysScroll);
        Select(0);
        RestartIdleTimer();
    }

    private void Select(int index)
    {
        var area = areas[index];
        context.Overlay.ShowScrollArea(area, Settings.ShowScrollAreaNumbers ? index : null);
        // Wheel input goes to whatever is under the pointer.
        MouseSynthesizer.Move(area.Center);
    }

    /// <summary>
    /// Starts the wait for the idle timeout again. A key that is held keeps scrolling, so the
    /// wait only runs out once nothing is held.
    /// </summary>
    private void RestartIdleTimer()
    {
        idleCancellation?.Cancel();
        idleCancellation = null;
        if (Settings.ScrollIdleTimeout <= 0 || heldKeys != 0) return;
        var cancellation = idleCancellation = new CancellationTokenSource();
        IdleAsync(TimeSpan.FromSeconds(Settings.ScrollIdleTimeout), cancellation.Token).Forget("scroll", Stop);
    }

    private async Task IdleAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        await Task.Delay(timeout, cancellationToken);
        if (isActive) Stop();
    }

    private void KeyDown(KeyStroke stroke)
    {
        if (!stroke.IsRepeat) heldKeys++;
        idleCancellation?.Cancel();
        idleCancellation = null;
        if (context.OnShortcut(stroke)) return;
        if (session is not { } current)
        {
            if (stroke.KeyCode == KeyCode.Escape) Stop();
            return;
        }
        var scrollEvent = current.KeyDown(stroke, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
        Apply(scrollEvent, current.AreaIndex);
    }

    private void KeyUp(ushort keyCode)
    {
        heldKeys = Math.Max(heldKeys - 1, 0);
        if (!isActive) return;
        RestartIdleTimer();
        if (session is not { } current) return;
        Apply(current.KeyUp(keyCode), current.AreaIndex);
    }

    private void Apply(ScrollEvent scrollEvent, int areaIndex)
    {
        switch (scrollEvent)
        {
            case ScrollEvent.Start start:
                var speed = Settings.ScrollSpeed * (start.Dash ? Settings.DashMultiplier : 1);
                scroller.Start(
                    start.Direction,
                    Math.Max((int)Math.Round(speed, MidpointRounding.AwayFromZero), 1),
                    Settings.ReverseHorizontal,
                    Settings.ReverseVertical);
                break;
            case ScrollEvent.Stop:
                scroller.Stop();
                break;
            case ScrollEvent.HalfPage halfPage:
                scroller.Scroll(halfPage.Direction, (int)(areas[areaIndex].Height / 2), Settings.ReverseHorizontal, Settings.ReverseVertical);
                break;
            case ScrollEvent.Top:
                scroller.ScrollToTop();
                break;
            case ScrollEvent.Bottom:
                scroller.ScrollToBottom();
                break;
            case ScrollEvent.SelectArea select:
                scroller.Stop();
                Select(select.Index);
                break;
            case ScrollEvent.Exit:
                Stop();
                break;
        }
    }
}
