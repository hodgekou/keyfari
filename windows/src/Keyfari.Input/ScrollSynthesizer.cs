// SPDX-License-Identifier: GPL-3.0-only
// Derived from ChunkyScroller.swift in Vimac (https://github.com/nchudleigh/vimac),
// Copyright © 2020 Dexter Leng, licensed under GPL-3.0.

using System.Diagnostics;
using Keyfari.Core;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Keyfari.Input;

/// <remarks>
/// <para>
/// Windows has no pixel scroll events. A wheel event carries a delta in units of <c>WHEEL_DELTA</c>
/// (120, one notch), and the application scrolls <c>SPI_GETWHEELSCROLLLINES</c> lines per notch,
/// or a page when that setting is <c>WHEEL_PAGESCROLL</c>. Deltas smaller than a notch are allowed,
/// and modern applications scroll by that fraction, which is what makes the motion smooth.
/// </para>
/// <para>
/// How tall a line is depends on the application. The conversion assumes Chromium's 100/3 pixels per
/// line (100 pixels per notch at the default three lines), since browsers and Electron applications are
/// where scrolling matters most. WPF applications use 16 pixels per line and scroll about half as far;
/// classic list views scroll whole items and round small deltas away until they add up to a line.
/// </para>
/// <para>
/// Frames are posted from a thread of its own, so a busy UI thread cannot make the scrolling stutter,
/// and timed with a high-resolution waitable timer: the default 15.6 ms timer tick would turn
/// sixty frames a second into thirty-two. Each frame scrolls by the time actually elapsed,
/// so a late frame catches up instead of slowing the scroll down.
/// </para>
/// </remarks>
public sealed partial class ScrollSynthesizer
{
    private const double FrameSeconds = 1.0 / 60;
    /// <summary>Frames that <see cref="Scroll"/> spreads its distance over, as on macOS.</summary>
    private const int ScrollFrames = 8;
    private const int EdgeFrames = 10;
    /// <summary>
    /// The largest multiple of <c>WHEEL_DELTA</c> the 16-bit delta of a wheel message holds: 273 notches,
    /// several hundred lines. <see cref="EdgeFrames"/> of them reach the end of all but the longest documents.
    /// </summary>
    private const int MaximumDelta = 32_760;
    private const double PixelsPerLine = 100.0 / 3;
    /// <summary>A guess at the height of a page, for users who set the wheel to scroll one screen at a time.</summary>
    private const double PixelsPerPage = 600;
    private const uint WheelPageScroll = uint.MaxValue;
    private const uint DefaultScrollLines = 3;
    private const uint TimerModifyState = 0x0002;
    private const uint Synchronize = 0x0010_0000;

    private readonly Lock gate = new();
    private readonly AutoResetEvent wake = new(false);
    private Thread? thread;
    private Job? job;
    private bool isDisposed;

    /// <summary>Wheel deltas per frame; positive scrolls towards the top and towards the right.</summary>
    private sealed record Job(double Horizontal, double Vertical, int? Frames);

    public partial void Start(ScrollDirection direction, int pixelsPerTick, bool reverseHorizontal, bool reverseVertical)
    {
        var (horizontal, vertical) = WheelDelta(direction, pixelsPerTick, reverseHorizontal, reverseVertical);
        Run(new Job(horizontal, vertical, null));
    }

    public partial void Scroll(ScrollDirection direction, int pixels, bool reverseHorizontal, bool reverseVertical)
    {
        var (horizontal, vertical) = WheelDelta(direction, pixels / (double)ScrollFrames, reverseHorizontal, reverseVertical);
        Run(new Job(horizontal, vertical, ScrollFrames));
    }

    /// <summary>
    /// Scrolls the content under the pointer to its top with the largest wheel turns there are,
    /// as the macOS version does. Ctrl+Home would act on the keyboard focus instead, which may be another
    /// pane, a text field whose caret it moves, or a spreadsheet whose selection it moves.
    /// </summary>
    public partial void ScrollToTop() => Run(new Job(0, MaximumDelta, EdgeFrames));

    public partial void ScrollToBottom() => Run(new Job(0, -MaximumDelta, EdgeFrames));

    public partial void Stop()
    {
        lock (gate) job = null;
    }

    public partial void Dispose()
    {
        Thread? running;
        lock (gate)
        {
            if (isDisposed) return;
            isDisposed = true;
            job = null;
            running = thread;
        }
        wake.Set();
        // The thread wakes at least once a frame, so it is gone well within this.
        if (running is null || running.Join(TimeSpan.FromMilliseconds(500))) wake.Dispose();
    }

    private void Run(Job next)
    {
        // A held Ctrl turns the wheel into zoom, Shift into sideways scrolling; see AddReleaseOfHeldModifiers.
        var inputs = new List<INPUT>(4);
        SyntheticEvent.AddReleaseOfHeldModifiers(inputs, keep: Modifiers.None);
        SyntheticEvent.Send(inputs);

        lock (gate)
        {
            ObjectDisposedException.ThrowIf(isDisposed, this);
            job = next;
            thread ??= StartThread();
        }
        wake.Set();
    }

    private Thread StartThread()
    {
        var started = new Thread(Loop)
        {
            Name = "Keyfari scrolling",
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
        };
        started.Start();
        return started;
    }

    private void Loop()
    {
        using var timer = PInvoke.CreateWaitableTimerEx(
            null, null, PInvoke.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TimerModifyState | Synchronize);
        while (true)
        {
            Job? current;
            lock (gate)
            {
                if (isDisposed) return;
                current = job;
            }
            if (current is null)
            {
                wake.WaitOne();
                continue;
            }
            Play(current, timer);
        }
    }

    /// <summary>Posts the frames of one job until it ends or another job replaces it.</summary>
    private void Play(Job current, SafeFileHandle timer)
    {
        var clock = Stopwatch.StartNew();
        long sentFrames = 0;
        double horizontal = 0, vertical = 0;
        while (true)
        {
            // The first frame goes out at once, as on macOS, and each later one a frame after the one before.
            var dueFrames = (long)(clock.Elapsed.TotalSeconds / FrameSeconds) + 1;
            if (current.Frames is { } total) dueFrames = Math.Min(dueFrames, total);

            lock (gate)
            {
                // Posted under the lock, so no frame goes out after Stop returns.
                if (job != current) return;
                var frames = dueFrames - sentFrames;
                if (frames > 0)
                {
                    // Fractions of a delta carry over, so small speeds still add up to the right distance.
                    horizontal += current.Horizontal * frames;
                    vertical += current.Vertical * frames;
                    var dx = (int)Math.Clamp(Math.Truncate(horizontal), -MaximumDelta, MaximumDelta);
                    var dy = (int)Math.Clamp(Math.Truncate(vertical), -MaximumDelta, MaximumDelta);
                    horizontal -= dx;
                    vertical -= dy;
                    Post(dx, dy);
                    sentFrames = dueFrames;
                }
                if (current.Frames is { } count && sentFrames >= count)
                {
                    job = null;
                    return;
                }
            }

            var wait = TimeSpan.FromSeconds(sentFrames * FrameSeconds) - clock.Elapsed;
            if (wait > TimeSpan.Zero) Sleep(timer, wait);
        }
    }

    private static unsafe void Sleep(SafeFileHandle timer, TimeSpan duration)
    {
        // A negative due time is relative, in units of 100 ns.
        if (!timer.IsInvalid && PInvoke.SetWaitableTimer(timer, -duration.Ticks, 0, null, null, false))
        {
            PInvoke.WaitForSingleObject(timer, uint.MaxValue);
        }
        else
        {
            Thread.Sleep(duration);
        }
    }

    private static void Post(int dx, int dy)
    {
        var inputs = new List<INPUT>(2);
        if (dy != 0) inputs.Add(SyntheticEvent.Mouse(MOUSE_EVENT_FLAGS.MOUSEEVENTF_WHEEL, data: dy));
        if (dx != 0) inputs.Add(SyntheticEvent.Mouse(MOUSE_EVENT_FLAGS.MOUSEEVENTF_HWHEEL, data: dx));
        SyntheticEvent.Send(inputs);
    }

    /// <summary>
    /// The wheel deltas that scroll <paramref name="pixels"/> in <paramref name="direction"/>.
    /// A positive vertical delta scrolls towards the top, a positive horizontal one towards the right.
    /// </summary>
    private static (double Horizontal, double Vertical) WheelDelta(
        ScrollDirection direction, double pixels, bool reverseHorizontal, bool reverseVertical)
    {
        var amount = double.IsFinite(pixels) ? Math.Clamp(pixels, 0, 100_000) : 0;
        var horizontal = (reverseHorizontal ? -1 : 1) * amount * DeltaPerPixel(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETWHEELSCROLLCHARS);
        var vertical = (reverseVertical ? -1 : 1) * amount * DeltaPerPixel(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETWHEELSCROLLLINES);
        return direction switch
        {
            ScrollDirection.Left => (-horizontal, 0),
            ScrollDirection.Right => (horizontal, 0),
            ScrollDirection.Up => (0, vertical),
            ScrollDirection.Down => (0, -vertical),
            _ => (0, 0),
        };
    }

    /// <summary>Read on every call, so a change in the mouse settings applies to the next scroll.</summary>
    private static unsafe double DeltaPerPixel(SYSTEM_PARAMETERS_INFO_ACTION setting)
    {
        uint lines = DefaultScrollLines;
        if (!PInvoke.SystemParametersInfo(setting, 0, &lines, 0)) lines = DefaultScrollLines;
        // Zero switches wheel scrolling off; nothing will move, whatever the delta.
        var notchPixels = lines switch
        {
            WheelPageScroll => PixelsPerPage,
            0 => DefaultScrollLines * PixelsPerLine,
            _ => lines * PixelsPerLine,
        };
        return PInvoke.WHEEL_DELTA / notchPixels;
    }
}
