// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

/// <summary>Modifier keys held during a key stroke.</summary>
[Flags]
public enum Modifiers
{
    None = 0,
    Shift = 1 << 0,
    Control = 1 << 1,
    Alt = 1 << 2,
    /// <summary>The Windows logo key.</summary>
    Win = 1 << 3,
}

/// <summary>
/// A key press identified by its physical key, independent of the keyboard layout and the active input method.
/// </summary>
/// <remarks>
/// <see cref="KeyCode"/> is the set 1 scan code, with <see cref="KeyCode.ExtendedFlag"/> added for
/// extended keys such as the arrows. Virtual-key codes would follow the layout, and an input method
/// reports <c>VK_PROCESSKEY</c> for every key it handles, while the scan code stays the same.
/// </remarks>
public readonly record struct KeyStroke(ushort KeyCode, Modifiers Modifiers = Modifiers.None, bool IsRepeat = false)
{
    /// <summary>The unshifted character printed on this key of a US keyboard, if it has one.</summary>
    public char? Character => Core.KeyCode.CharacterOf(KeyCode);
}

/// <summary>Scan codes of a US keyboard.</summary>
public static class KeyCode
{
    /// <summary>Added to the scan code of a key that sends the 0xE0 prefix.</summary>
    public const ushort ExtendedFlag = 0xE000;

    public const ushort Escape = 0x01;
    public const ushort Backspace = 0x0E;
    public const ushort Tab = 0x0F;
    public const ushort LeftBracket = 0x1A;
    public const ushort Enter = 0x1C;
    public const ushort J = 0x24;
    public const ushort Semicolon = 0x27;
    public const ushort Slash = 0x35;
    public const ushort Space = 0x39;
    public const ushort Up = ExtendedFlag | 0x48;
    public const ushort Left = ExtendedFlag | 0x4B;
    public const ushort Right = ExtendedFlag | 0x4D;
    public const ushort Down = ExtendedFlag | 0x50;

    private static readonly Dictionary<ushort, char> Characters = new()
    {
        [0x02] = '1',
        [0x03] = '2',
        [0x04] = '3',
        [0x05] = '4',
        [0x06] = '5',
        [0x07] = '6',
        [0x08] = '7',
        [0x09] = '8',
        [0x0A] = '9',
        [0x0B] = '0',
        [0x0C] = '-',
        [0x0D] = '=',
        [0x10] = 'q',
        [0x11] = 'w',
        [0x12] = 'e',
        [0x13] = 'r',
        [0x14] = 't',
        [0x15] = 'y',
        [0x16] = 'u',
        [0x17] = 'i',
        [0x18] = 'o',
        [0x19] = 'p',
        [0x1A] = '[',
        [0x1B] = ']',
        [0x1E] = 'a',
        [0x1F] = 's',
        [0x20] = 'd',
        [0x21] = 'f',
        [0x22] = 'g',
        [0x23] = 'h',
        [0x24] = 'j',
        [0x25] = 'k',
        [0x26] = 'l',
        [0x27] = ';',
        [0x28] = '\'',
        [0x29] = '`',
        [0x2B] = '\\',
        [0x2C] = 'z',
        [0x2D] = 'x',
        [0x2E] = 'c',
        [0x2F] = 'v',
        [0x30] = 'b',
        [0x31] = 'n',
        [0x32] = 'm',
        [0x33] = ',',
        [0x34] = '.',
        [0x35] = '/',
    };

    private static readonly Dictionary<ushort, string> Names = new()
    {
        [Escape] = "Esc",
        [Backspace] = "Backspace",
        [Tab] = "Tab",
        [Enter] = "Enter",
        [Space] = "Space",
        [Up] = "↑",
        [Down] = "↓",
        [Left] = "←",
        [Right] = "→",
    };

    public static char? CharacterOf(ushort keyCode) =>
        Characters.TryGetValue(keyCode, out var character) ? character : null;

    /// <summary>The scan code of the key that types <paramref name="character"/> on a US keyboard, unshifted.</summary>
    public static ushort? Of(char character)
    {
        var lower = char.ToLowerInvariant(character);
        foreach (var (code, value) in Characters)
        {
            if (value == lower) return code;
        }
        return null;
    }

    /// <summary>A short human-readable name for a key.</summary>
    public static string NameOf(ushort keyCode)
    {
        if (Names.TryGetValue(keyCode, out var name)) return name;
        if (CharacterOf(keyCode) is { } character) return char.ToUpperInvariant(character).ToString();
        return $"Key {keyCode:X}";
    }
}
