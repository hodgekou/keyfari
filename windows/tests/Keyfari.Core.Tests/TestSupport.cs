// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

/// <summary>Builds key strokes from the characters on a US keyboard, as the macOS tests do from ANSI key codes.</summary>
internal static class Keys
{
    public static ushort Code(char character) =>
        KeyCode.Of(character) ?? throw new ArgumentException($"No key types '{character}'.", nameof(character));

    public static KeyStroke Press(char character, Modifiers modifiers = Modifiers.None, bool isRepeat = false) =>
        new(Code(character), modifiers, isRepeat);

    public static KeyStroke Press(ushort keyCode, Modifiers modifiers = Modifiers.None, bool isRepeat = false) =>
        new(keyCode, modifiers, isRepeat);
}
