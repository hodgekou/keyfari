// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Core;
using Keyfari.Input;

namespace Keyfari.Modes;

/// <summary>
/// Goes one virtual desktop to the left or right by pressing the system's own shortcut, as the
/// macOS version presses the system's shortcut for Spaces. Windows has no public interface for
/// switching desktops. Its desktops span every display, so unlike on macOS the pointer need not
/// be moved to the display that should change.
/// </summary>
internal static class DesktopSwitcher
{
    /// <summary>The shortcut Windows uses to go one desktop to the left.</summary>
    public static readonly Shortcut Previous = new(KeyCode.Left, Modifiers.Win | Modifiers.Control);

    /// <summary>The shortcut Windows uses to go one desktop to the right.</summary>
    public static readonly Shortcut Next = new(KeyCode.Right, Modifiers.Win | Modifiers.Control);

    public static void Switch(bool next)
    {
        var shortcut = next ? Next : Previous;
        Log.Notice("desktops", $"Pressing {shortcut.DisplayString}");
        KeySynthesizer.Press(shortcut.KeyCode, shortcut.Modifiers);
    }
}
