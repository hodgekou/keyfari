// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Keyfari.Core;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Keyfari.Input;

/// <summary>
/// Builds and posts the input this app synthesizes. Every event carries <see cref="Marker"/> in
/// <c>dwExtraInfo</c>, so this app's own keyboard hook lets it through.
/// </summary>
internal static class SyntheticEvent
{
    /// <summary>"KFRI", the same value the macOS version puts in its events.</summary>
    internal const nuint Marker = 0x4B46_5249;

    /// <summary>
    /// A virtual key no keyboard layout assigns, which applications and Windows ignore.
    /// It is AutoHotkey's default mask key for the same purpose; see <see cref="AddMask"/>.
    /// </summary>
    private const VIRTUAL_KEY MaskKey = (VIRTUAL_KEY)0xE8;

    internal static bool IsOurs(in KBDLLHOOKSTRUCT key) =>
        (key.flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_INJECTED) != 0 && key.dwExtraInfo == Marker;

    /// <summary>A key event by scan code, so the key means the same under every keyboard layout.</summary>
    internal static INPUT Key(ushort keyCode, bool isDown)
    {
        var flags = KEYBD_EVENT_FLAGS.KEYEVENTF_SCANCODE;
        if ((keyCode & KeyCode.ExtendedFlag) == KeyCode.ExtendedFlag) flags |= KEYBD_EVENT_FLAGS.KEYEVENTF_EXTENDEDKEY;
        if (!isDown) flags |= KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP;
        var input = new INPUT { type = INPUT_TYPE.INPUT_KEYBOARD };
        input.ki.wScan = (ushort)(keyCode & 0xFF);
        input.ki.dwFlags = flags;
        input.ki.dwExtraInfo = Marker;
        return input;
    }

    internal static INPUT Mouse(MOUSE_EVENT_FLAGS flags, int x = 0, int y = 0, int data = 0)
    {
        var input = new INPUT { type = INPUT_TYPE.INPUT_MOUSE };
        input.mi.dx = x;
        input.mi.dy = y;
        // Wheel deltas are signed; the field is declared unsigned.
        input.mi.mouseData = unchecked((uint)data);
        input.mi.dwFlags = flags;
        input.mi.dwExtraInfo = Marker;
        return input;
    }

    /// <summary>
    /// Adds a press and release of the mask key.
    /// </summary>
    /// <remarks>
    /// A shortcut with Alt or the Windows key consumes its main key: the application under it sees
    /// Alt go down and, once the user lets go, Alt come up with nothing in between. Windows treats that
    /// as a bare tap of Alt, which moves the focus to the menu bar, and a bare tap of the Windows key
    /// opens Start. Any key event between the two turns the tap into a combination; the mask key is one
    /// that does nothing else. AutoHotkey solves the same problem the same way.
    /// </remarks>
    internal static void AddMask(List<INPUT> inputs)
    {
        foreach (var isDown in (ReadOnlySpan<bool>)[true, false])
        {
            var input = new INPUT { type = INPUT_TYPE.INPUT_KEYBOARD };
            input.ki.wVk = MaskKey;
            input.ki.dwFlags = isDown ? 0 : KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP;
            input.ki.dwExtraInfo = Marker;
            inputs.Add(input);
        }
    }

    /// <summary>Posts the mask key if Alt or the Windows key is down; see <see cref="AddMask"/>.</summary>
    internal static void MaskHeldAltOrWin()
    {
        if ((ModifierKeys.HeldBySystem() & (Modifiers.Alt | Modifiers.Win)) == 0) return;
        var inputs = new List<INPUT>(2);
        AddMask(inputs);
        Send(inputs);
    }

    /// <summary>
    /// Adds key-ups for the modifiers Windows considers down, except <paramref name="keep"/>.
    /// </summary>
    /// <remarks>
    /// The user may still hold the modifiers of the shortcut that started the mode. Windows applies
    /// them to synthesized input too, turning a click into an Alt-click or a wheel turn into Ctrl+wheel,
    /// which zooms. The macOS version sets the flags of each event explicitly; Windows has no such field,
    /// so the modifiers are released instead. Modifiers pressed during a mode never reach Windows,
    /// because the keyboard hook swallows them, so only the ones held from before matter here.
    /// They are not pressed again afterwards: that would end in a bare tap when the user lets go.
    /// </remarks>
    internal static void AddReleaseOfHeldModifiers(List<INPUT> inputs, Modifiers keep)
    {
        var release = ModifierKeys.HeldKeysBySystem().Where(key => (ModifierKeys.Of(key) & keep) == 0).ToList();
        if (release.Count == 0) return;
        if (release.Any(key => (ModifierKeys.Of(key) & (Modifiers.Alt | Modifiers.Win)) != 0)) AddMask(inputs);
        foreach (var key in release) inputs.Add(Key(key, isDown: false));
    }

    internal static void Send(List<INPUT> inputs)
    {
        if (inputs.Count == 0) return;
        // The result says nothing useful: Windows reports success even when UIPI drops input meant
        // for an elevated window, which the modes check for before they start.
        _ = PInvoke.SendInput(CollectionsMarshal.AsSpan(inputs), Unsafe.SizeOf<INPUT>());
    }
}
