// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class KeyCodeTests
{
    [Theory]
    [InlineData((ushort)0x1E, 'a')]
    [InlineData((ushort)0x10, 'q')]
    [InlineData((ushort)0x2C, 'z')]
    [InlineData((ushort)0x02, '1')]
    [InlineData((ushort)0x0B, '0')]
    [InlineData((ushort)0x27, ';')]
    [InlineData((ushort)0x35, '/')]
    [InlineData((ushort)0x1A, '[')]
    public void ScanCodesTypeTheCharactersOfAUsKeyboard(ushort keyCode, char character)
    {
        Assert.Equal(character, KeyCode.CharacterOf(keyCode));
        Assert.Equal(keyCode, KeyCode.Of(character));
        Assert.Equal(character, new KeyStroke(keyCode).Character);
    }

    [Fact]
    public void AnUppercaseLetterIsTheSameKey()
    {
        Assert.Equal(KeyCode.Of('a'), KeyCode.Of('A'));
        Assert.Equal(KeyCode.J, KeyCode.Of('J'));
    }

    [Fact]
    public void KeysWithoutACharacterHaveNone()
    {
        Assert.Null(KeyCode.CharacterOf(KeyCode.Escape));
        Assert.Null(KeyCode.CharacterOf(KeyCode.Space));
        Assert.Null(KeyCode.CharacterOf(KeyCode.Enter));
        Assert.Null(KeyCode.Of('é'));
        Assert.Null(KeyCode.Of('!'));
    }

    [Fact]
    public void TheArrowsAreExtendedKeys()
    {
        // The arrows share their scan codes with the number pad's 8, 4, 6 and 2; only the 0xE0 prefix tells them apart.
        Assert.Equal(0xE048, KeyCode.Up);
        Assert.Equal(0xE04B, KeyCode.Left);
        Assert.Equal(0xE04D, KeyCode.Right);
        Assert.Equal(0xE050, KeyCode.Down);
        Assert.Null(KeyCode.CharacterOf(KeyCode.Up));
        Assert.NotEqual("↑", KeyCode.NameOf(0x48));
    }

    [Fact]
    public void KeysHaveShortNames()
    {
        Assert.Equal("Space", KeyCode.NameOf(KeyCode.Space));
        Assert.Equal("Esc", KeyCode.NameOf(KeyCode.Escape));
        Assert.Equal("Enter", KeyCode.NameOf(KeyCode.Enter));
        Assert.Equal("Backspace", KeyCode.NameOf(KeyCode.Backspace));
        Assert.Equal("Tab", KeyCode.NameOf(KeyCode.Tab));
        Assert.Equal("←", KeyCode.NameOf(KeyCode.Left));
        Assert.Equal("→", KeyCode.NameOf(KeyCode.Right));
        Assert.Equal("↑", KeyCode.NameOf(KeyCode.Up));
        Assert.Equal("↓", KeyCode.NameOf(KeyCode.Down));
        Assert.Equal("J", KeyCode.NameOf(KeyCode.J));
        Assert.Equal(";", KeyCode.NameOf(KeyCode.Semicolon));
        // A key without a name is shown by its scan code.
        Assert.Equal("Key E05B", KeyCode.NameOf(0xE05B));
    }
}
