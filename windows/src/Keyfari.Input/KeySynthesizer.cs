// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Core;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Keyfari.Input;

public static partial class KeySynthesizer
{
    private static readonly Modifiers[] PressOrder = [Modifiers.Control, Modifiers.Alt, Modifiers.Shift, Modifiers.Win];

    public static partial void Press(ushort keyCode, Modifiers modifiers)
    {
        var prefix = keyCode & 0xFF00;
        if ((prefix != 0 && prefix != KeyCode.ExtendedFlag) || (keyCode & 0xFF) == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(keyCode), keyCode, "Not a scan code.");
        }

        var held = PressOrder.Where(modifier => modifiers.HasFlag(modifier)).ToList();
        var inputs = new List<INPUT>(4 + held.Count * 2);
        // Exactly these modifiers: the user may still hold others from the shortcut that led here.
        SyntheticEvent.AddReleaseOfHeldModifiers(inputs, keep: modifiers);
        foreach (var modifier in held) inputs.Add(SyntheticEvent.Key(ModifierKeys.KeyOf(modifier), isDown: true));
        inputs.Add(SyntheticEvent.Key(keyCode, isDown: true));
        inputs.Add(SyntheticEvent.Key(keyCode, isDown: false));
        for (var index = held.Count - 1; index >= 0; index--)
        {
            inputs.Add(SyntheticEvent.Key(ModifierKeys.KeyOf(held[index]), isDown: false));
        }
        // One call, so no key the user types lands between the modifiers and the key.
        SyntheticEvent.Send(inputs);
    }
}
