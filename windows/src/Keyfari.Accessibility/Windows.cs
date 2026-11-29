// SPDX-License-Identifier: GPL-3.0-only

using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.Graphics.Gdi;
using global::Windows.Win32.UI.WindowsAndMessaging;
using Keyfari.Core;

namespace Keyfari.Accessibility;

public static unsafe partial class Windows
{
    /// <summary>A window smaller than this in either direction is a tooltip or an indicator, not a window to work in.</summary>
    private const double MinimumSide = 80;

    /// <summary>Below this visible share a window is treated as covered.</summary>
    private const double MinimumVisibleFraction = 0.08;

    public static partial WindowInfo? Foreground()
    {
        var hwnd = PInvoke.GetForegroundWindow();
        if (hwnd.IsNull) return null;
        var className = TopLevelWindows.ClassName(hwnd);
        // Clicking the desktop or the taskbar gives it the focus; neither is a window to label as one.
        if (TopLevelWindows.IsShell(className)) return null;
        return TopLevelWindows.Describe(hwnd, className, TopLevelWindows.Frame(hwnd));
    }

    public static partial IReadOnlyList<WindowInfo> VisibleWindows(nint except, IReadOnlySet<int> excludedProcessIds, int limit)
    {
        var result = new List<WindowInfo>();
        if (limit <= 0) return result;

        var ownProcess = Environment.ProcessId;
        var inFront = new List<Rect>();
        // The list runs front to back, so every window seen so far covers the ones that follow.
        foreach (var hwnd in TopLevelWindows.InZOrder())
        {
            if (!TopLevelWindows.IsOccluder(hwnd, ownProcess, out var frame)) continue;
            var isCandidate = IsCandidate(hwnd, except, excludedProcessIds, frame, inFront, out var className);
            if (isCandidate)
            {
                result.Add(TopLevelWindows.Describe(hwnd, className, frame));
                if (result.Count >= limit) break;
            }
            inFront.Add(frame);
        }
        return result;
    }

    private static bool IsCandidate(
        HWND hwnd, nint except, IReadOnlySet<int> excludedProcessIds, Rect frame, List<Rect> inFront, out string className)
    {
        className = "";
        if ((nint)hwnd.Value == except) return false;
        if (frame.Width < MinimumSide || frame.Height < MinimumSide) return false;
        if (TopLevelWindows.ExtendedStyle(hwnd).HasFlag(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW)) return false;

        className = TopLevelWindows.ClassName(hwnd);
        if (TopLevelWindows.IsShell(className)) return false;

        // A packaged application is excluded by its own process, not only by ApplicationFrameHost's.
        if (excludedProcessIds.Contains(TopLevelWindows.ProcessOf(hwnd))) return false;
        if (className == TopLevelWindows.FrameHostClass
            && excludedProcessIds.Contains(TopLevelWindows.OwningProcess(hwnd, className)))
        {
            return false;
        }

        return WindowOcclusion.VisibleFraction(frame, inFront) >= MinimumVisibleFraction;
    }

    public static partial IReadOnlyList<Rect> FramesInFrontOf(nint window)
    {
        var ownProcess = Environment.ProcessId;
        var frames = new List<Rect>();
        foreach (var hwnd in TopLevelWindows.InZOrder())
        {
            if ((nint)hwnd.Value == window) break;
            if (TopLevelWindows.IsOccluder(hwnd, ownProcess, out var frame)) frames.Add(frame);
        }
        return frames;
    }

    public static partial Rect? FrameOf(nint window)
    {
        var hwnd = new HWND((void*)window);
        if (window == 0 || !PInvoke.IsWindow(hwnd)) return null;
        var frame = TopLevelWindows.Frame(hwnd);
        return frame.IsEmpty ? null : frame;
    }

    public static partial nint WindowAt(Point point)
    {
        // WindowFromPoint hit-tests the way a click does: hidden, disabled and click-through
        // (layered and transparent) windows are passed over. It returns the deepest child window,
        // so its root is what a top-level WindowInfo names.
        var child = PInvoke.WindowFromPoint(new System.Drawing.Point((int)Math.Floor(point.X), (int)Math.Floor(point.Y)));
        if (child.IsNull) return 0;
        var root = PInvoke.GetAncestor(child, GET_ANCESTOR_FLAGS.GA_ROOT);
        return root.IsNull ? (nint)child.Value : (nint)root.Value;
    }

    public static partial bool IsTaskbar(nint window)
    {
        if (window == 0) return false;
        var className = TopLevelWindows.ClassName(new HWND((void*)window));
        return className is TopLevelWindows.PrimaryTaskbarClass or TopLevelWindows.SecondaryTaskbarClass;
    }

    public static partial IReadOnlyList<Rect> DisplayBounds()
    {
        var displays = new List<Rect>();
        MONITORENUMPROC callback = (_, _, bounds, _) =>
        {
            // Without a device context the rectangle is the display's bounds in virtual-screen coordinates.
            if (bounds is not null) displays.Add(TopLevelWindows.ToRect(*bounds));
            return true;
        };
        PInvoke.EnumDisplayMonitors(HDC.Null, (RECT*)null, callback, default);
        GC.KeepAlive(callback);
        return displays;
    }
}
