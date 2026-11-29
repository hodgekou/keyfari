// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace Keyfari.Overlay;

/// <summary>
/// One display. <see cref="Bounds"/> and <see cref="WorkArea"/> are in screen coordinates (physical pixels);
/// <see cref="Scale"/> is its DPI over 96, the factor between its pixels and WPF's device-independent units.
/// </summary>
internal sealed record DisplayInfo(nint Monitor, Rect Bounds, Rect WorkArea, double Scale);

internal static unsafe class Displays
{
    /// <summary>All displays, the primary one first, as the screen list on macOS starts with it.</summary>
    public static IReadOnlyList<DisplayInfo> Enumerate()
    {
        var result = new List<DisplayInfo>();
        MONITORENUMPROC callback = (monitor, _, _, _) =>
        {
            if (Describe(monitor) is { } display) result.Add(display);
            return true;
        };
        PInvoke.EnumDisplayMonitors(HDC.Null, (RECT?)null, callback, default);
        GC.KeepAlive(callback);
        // The primary display is the one at the origin of screen coordinates.
        return result
            .OrderByDescending(display => display.Bounds.X == 0 && display.Bounds.Y == 0)
            .ThenBy(display => display.Bounds.X)
            .ThenBy(display => display.Bounds.Y)
            .ToList();
    }

    /// <summary>The display that holds <paramref name="point"/>, or the nearest one.</summary>
    public static DisplayInfo? Nearest(Point point)
    {
        var x = (int)Math.Clamp(Math.Round(point.X), int.MinValue, int.MaxValue);
        var y = (int)Math.Clamp(Math.Round(point.Y), int.MinValue, int.MaxValue);
        var monitor = PInvoke.MonitorFromPoint(new System.Drawing.Point(x, y), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        return monitor.IsNull ? null : Describe(monitor);
    }

    /// <summary>The display of the window the user is working in, where the search bar belongs.</summary>
    public static nint ForegroundMonitor()
    {
        var monitor = PInvoke.MonitorFromWindow(PInvoke.GetForegroundWindow(), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);
        return (nint)monitor.Value;
    }

    /// <summary>Where the pointer's tip is, or null when it cannot be read, as on the secure desktop.</summary>
    public static Point? CursorPosition() =>
        PInvoke.GetCursorPos(out var position) ? new Point(position.X, position.Y) : null;

    private static DisplayInfo? Describe(HMONITOR monitor)
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (!PInvoke.GetMonitorInfo(monitor, ref info)) return null;
        // The effective DPI is the one the user picked in the display settings, which a
        // per-monitor aware window renders at.
        var scale = 1.0;
        if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpiX, out _).Succeeded && dpiX > 0)
        {
            scale = dpiX / 96.0;
        }
        return new DisplayInfo((nint)monitor.Value, ToRect(info.rcMonitor), ToRect(info.rcWork), scale);
    }

    private static Rect ToRect(RECT rect) => new(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top);
}
