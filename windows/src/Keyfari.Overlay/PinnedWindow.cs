// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using Rect = Keyfari.Core.Rect;

namespace Keyfari.Overlay;

/// <summary>
/// A transparent, borderless window that never takes focus or mouse input, stays out of Alt+Tab and the
/// taskbar, and keeps exactly the rectangle in physical pixels it was given, whatever its DPI.
/// </summary>
internal class PinnedWindow : Window
{
    /// <summary>
    /// Layered and transparent let clicks fall through to the window below; no-activate keeps the keyboard
    /// focus in the target application, whose keys reach Keyfari through its hook; tool window keeps it out of Alt+Tab.
    /// </summary>
    private const WINDOW_EX_STYLE OverlayStyles =
        WINDOW_EX_STYLE.WS_EX_LAYERED
        | WINDOW_EX_STYLE.WS_EX_TRANSPARENT
        | WINDOW_EX_STYLE.WS_EX_TOPMOST
        | WINDOW_EX_STYLE.WS_EX_NOACTIVATE
        | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW;

    private readonly HWND hwnd;
    private Rect? pinned;

    protected PinnedWindow(string title)
    {
        Title = title;
        // Transparency has to be chosen before the native window exists.
        AllowsTransparency = true;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = 0;
        Top = 0;
        Width = 1;
        Height = 1;

        // The native window is created now, while hidden, so its styles and position are in place
        // before it first appears.
        var handle = new WindowInteropHelper(this).EnsureHandle();
        hwnd = (HWND)handle;
        HwndSource.FromHwnd(handle)?.AddHook(WndProc);
        var style = (WINDOW_EX_STYLE)PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        _ = PInvoke.SetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, (int)(style | OverlayStyles));
        PInvoke.SetWindowPos(
            hwnd,
            HWND.HWND_TOPMOST,
            0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
            | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
    }

    /// <summary>The rectangle in screen coordinates the window covers, or null before it is placed.</summary>
    public Rect? PixelBounds => pinned;

    /// <summary>Moves the window over <paramref name="bounds"/>, in physical pixels.</summary>
    public void Place(Rect bounds)
    {
        pinned = bounds;
        var (x, y, width, height) = Whole(bounds);
        PInvoke.SetWindowPos(hwnd, HWND.HWND_TOPMOST, x, y, width, height, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    /// <summary>Raises the window above other topmost windows that appeared since, without activating it.</summary>
    public void BringToFront() =>
        PInvoke.SetWindowPos(
            hwnd,
            HWND.HWND_TOPMOST,
            0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

    private static (int X, int Y, int Width, int Height) Whole(Rect bounds) =>
        ((int)Math.Round(bounds.X), (int)Math.Round(bounds.Y), (int)Math.Round(bounds.Width), (int)Math.Round(bounds.Height));

    private unsafe nint WndProc(nint handle, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch ((uint)message)
        {
            case PInvoke.WM_WINDOWPOSCHANGING when pinned is { } bounds && lParam != 0:
                {
                    // When the window lands on a display of another DPI, WPF resizes it by the ratio of the
                    // two scales. The window must cover its display pixel for pixel, so every move and resize
                    // is held to the pinned rectangle.
                    var position = (WINDOWPOS*)lParam;
                    var (x, y, width, height) = Whole(bounds);
                    if ((position->flags & SET_WINDOW_POS_FLAGS.SWP_NOMOVE) == 0)
                    {
                        position->x = x;
                        position->y = y;
                    }
                    if ((position->flags & SET_WINDOW_POS_FLAGS.SWP_NOSIZE) == 0)
                    {
                        position->cx = width;
                        position->cy = height;
                    }
                    break;
                }
            case PInvoke.WM_STYLECHANGING when (int)wParam == (int)WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE && lParam != 0:
                {
                    // WPF rewrites the extended style from its own copy when some properties change;
                    // the bits that keep the window out of the way must survive that.
                    var style = (STYLESTRUCT*)lParam;
                    style->styleNew |= (uint)OverlayStyles;
                    break;
                }
        }
        return 0;
    }
}
