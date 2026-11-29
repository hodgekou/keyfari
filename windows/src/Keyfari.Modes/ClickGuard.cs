// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Accessibility;
using Keyfari.Core;
using TopLevelWindows = Keyfari.Accessibility.Windows;

namespace Keyfari.Modes;

/// <summary>
/// Checks, right before a click that was decided on earlier, that it still reaches what was labelled.
/// Between showing a label and the key that picks it the user can move or close the window, or
/// another window can come up over the spot; a click sent anyway lands on whatever is there now.
/// </summary>
internal static class ClickGuard
{
    /// <summary>
    /// Whether a click at <paramref name="point"/> still reaches <paramref name="element"/>.
    /// </summary>
    /// <param name="window">The window the element was read from; null for a taskbar button.</param>
    /// <param name="element">The element the click was decided for.</param>
    /// <param name="point">Where the click goes.</param>
    public static bool MayClick(WindowInfo? window, ElementSnapshot element, Point point)
    {
        if (element.Source == ElementSource.Taskbar)
        {
            if (TopLevelWindows.IsTaskbar(TopLevelWindows.WindowAt(point))) return true;
            Log.Notice("windows", "The taskbar is no longer at the click point; nothing is clicked");
            return false;
        }
        if (window is null)
        {
            // Only taskbar buttons come without a window; anything else cannot be checked, so it is not clicked.
            Log.Notice("windows", "An element without a window was not clicked");
            return false;
        }
        return IsStillThere(window, point);
    }

    /// <summary>
    /// Whether <paramref name="window"/> still exists, has not moved or changed size since it was read,
    /// and is the window a click at <paramref name="point"/> reaches.
    /// </summary>
    public static bool IsStillThere(WindowInfo window, Point point)
    {
        if (TopLevelWindows.FrameOf(window.Handle) is not { } frame || !IsSameFrame(frame, window.Frame))
        {
            Log.Notice("windows", "The window closed or moved before the click; nothing is clicked");
            return false;
        }
        if (TopLevelWindows.WindowAt(point) != window.Handle)
        {
            Log.Notice("windows", "Another window is at the click point; nothing is clicked");
            return false;
        }
        return true;
    }

    /// <summary>Frames read at different times can differ by a pixel of rounding.</summary>
    private static bool IsSameFrame(Rect a, Rect b) =>
        Math.Abs(a.X - b.X) <= 1 && Math.Abs(a.Y - b.Y) <= 1
        && Math.Abs(a.Width - b.Width) <= 1 && Math.Abs(a.Height - b.Height) <= 1;
}
