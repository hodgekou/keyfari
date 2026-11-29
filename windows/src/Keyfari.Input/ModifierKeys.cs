// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Core;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Keyfari.Input;

/// <summary>The scan codes of the modifier keys, left and right.</summary>
internal static class ModifierKeys
{
    internal const ushort LeftShift = 0x2A;
    internal const ushort RightShift = 0x36;
    internal const ushort LeftControl = 0x1D;
    internal const ushort RightControl = KeyCode.ExtendedFlag | 0x1D;
    internal const ushort LeftAlt = 0x38;
    internal const ushort RightAlt = KeyCode.ExtendedFlag | 0x38;
    internal const ushort LeftWin = KeyCode.ExtendedFlag | 0x5B;
    internal const ushort RightWin = KeyCode.ExtendedFlag | 0x5C;

    /// <summary>
    /// With Num Lock on, the keyboard wraps the navigation keys in these extended Shift codes
    /// to cancel a held Shift. They are not keys the user pressed.
    /// </summary>
    internal const ushort FakeLeftShift = KeyCode.ExtendedFlag | LeftShift;
    internal const ushort FakeRightShift = KeyCode.ExtendedFlag | RightShift;

    private static readonly (VIRTUAL_KEY VirtualKey, ushort KeyCode)[] VirtualKeys =
    [
        (VIRTUAL_KEY.VK_LSHIFT, LeftShift), (VIRTUAL_KEY.VK_RSHIFT, RightShift),
        (VIRTUAL_KEY.VK_LCONTROL, LeftControl), (VIRTUAL_KEY.VK_RCONTROL, RightControl),
        (VIRTUAL_KEY.VK_LMENU, LeftAlt), (VIRTUAL_KEY.VK_RMENU, RightAlt),
        (VIRTUAL_KEY.VK_LWIN, LeftWin), (VIRTUAL_KEY.VK_RWIN, RightWin),
    ];

    /// <summary>The modifier a key is, or <see cref="Modifiers.None"/> for any other key.</summary>
    internal static Modifiers Of(ushort keyCode) => keyCode switch
    {
        LeftShift or RightShift => Modifiers.Shift,
        LeftControl or RightControl => Modifiers.Control,
        LeftAlt or RightAlt => Modifiers.Alt,
        LeftWin or RightWin => Modifiers.Win,
        _ => Modifiers.None,
    };

    /// <summary>The left-hand key of one modifier, which is what synthesized shortcuts press.</summary>
    internal static ushort KeyOf(Modifiers modifier) => modifier switch
    {
        Modifiers.Shift => LeftShift,
        Modifiers.Control => LeftControl,
        Modifiers.Alt => LeftAlt,
        Modifiers.Win => LeftWin,
        _ => throw new ArgumentOutOfRangeException(nameof(modifier)),
    };

    /// <summary>
    /// The modifier keys Windows considers down. Keys swallowed by a keyboard hook are not among
    /// them: Windows records a key as down only after every hook let it through.
    /// </summary>
    internal static IEnumerable<ushort> HeldKeysBySystem()
    {
        foreach (var (virtualKey, keyCode) in VirtualKeys)
        {
            if (PInvoke.GetAsyncKeyState((int)virtualKey) < 0) yield return keyCode;
        }
    }

    internal static Modifiers HeldBySystem()
    {
        var modifiers = Modifiers.None;
        foreach (var key in HeldKeysBySystem()) modifiers |= Of(key);
        return modifiers;
    }
}
