// SPDX-License-Identifier: GPL-3.0-only

using static Keyfari.Core.Tests.Keys;

namespace Keyfari.Core.Tests;

public class ScrollSessionTests
{
    private static ScrollEvent.Start Start(ScrollDirection direction, bool dash = false) => new(direction, dash);

    [Fact]
    public void DirectionKeysStartAndKeyUpStops()
    {
        var session = new ScrollSession(1);
        Assert.Equal(Start(ScrollDirection.Left), session.KeyDown(Press('h'), 0));
        Assert.Equal(Start(ScrollDirection.Right), session.KeyDown(Press('l'), 0));
        Assert.Equal(Start(ScrollDirection.Up), session.KeyDown(Press('k'), 0));
        Assert.Equal(Start(ScrollDirection.Down), session.KeyDown(Press('j'), 0));
        // Only the key that scrolls now stops the scroll.
        Assert.Equal(new ScrollEvent.Ignored(), session.KeyUp(Code('k')));
        Assert.Equal(new ScrollEvent.Stop(), session.KeyUp(Code('j')));
        Assert.Equal(new ScrollEvent.Ignored(), session.KeyUp(Code('j')));
    }

    [Fact]
    public void ShiftDashes() =>
        Assert.Equal(Start(ScrollDirection.Down, dash: true), new ScrollSession(1).KeyDown(Press('j', Modifiers.Shift), 0));

    [Fact]
    public void RepeatsAreIgnored() =>
        Assert.Equal(new ScrollEvent.Ignored(), new ScrollSession(1).KeyDown(Press('j', isRepeat: true), 0));

    [Fact]
    public void HalfPagesAndEdges()
    {
        var session = new ScrollSession(1);
        Assert.Equal(new ScrollEvent.HalfPage(ScrollDirection.Down), session.KeyDown(Press('d'), 0));
        Assert.Equal(new ScrollEvent.HalfPage(ScrollDirection.Up), session.KeyDown(Press('u'), 0));
        Assert.Equal(new ScrollEvent.Bottom(), session.KeyDown(Press('g', Modifiers.Shift), 0));
    }

    [Fact]
    public void DoubleGGoesToTopOnlyWithinTheTimeout()
    {
        var session = new ScrollSession(1);
        Assert.Equal(new ScrollEvent.Ignored(), session.KeyDown(Press('g'), 1.0));
        Assert.Equal(new ScrollEvent.Top(), session.KeyDown(Press('g'), 1.3));

        Assert.Equal(new ScrollEvent.Ignored(), session.KeyDown(Press('g'), 5.0));
        Assert.Equal(new ScrollEvent.Ignored(), session.KeyDown(Press('g'), 5.9));

        // Another key in between breaks the sequence.
        session.KeyDown(Press('g'), 10.0);
        session.KeyDown(Press('d'), 10.1);
        Assert.Equal(new ScrollEvent.Ignored(), session.KeyDown(Press('g'), 10.2));
    }

    [Fact]
    public void CyclesThroughAreasAndWraps()
    {
        var session = new ScrollSession(3);
        Assert.Equal(new ScrollEvent.SelectArea(1), session.KeyDown(Press(KeyCode.Tab), 0));
        Assert.Equal(new ScrollEvent.SelectArea(2), session.KeyDown(Press(KeyCode.Down), 0));
        Assert.Equal(new ScrollEvent.SelectArea(0), session.KeyDown(Press('n', Modifiers.Control), 0));
        Assert.Equal(new ScrollEvent.SelectArea(2), session.KeyDown(Press(KeyCode.Tab, Modifiers.Shift), 0));
        Assert.Equal(new ScrollEvent.SelectArea(1), session.KeyDown(Press(KeyCode.Up), 0));
        Assert.Equal(new ScrollEvent.SelectArea(0), session.KeyDown(Press('p', Modifiers.Control), 0));
    }

    [Fact]
    public void DigitsJumpToExistingAreasOnly()
    {
        var session = new ScrollSession(3);
        Assert.Equal(new ScrollEvent.SelectArea(2), session.KeyDown(Press('2'), 0));
        Assert.Equal(2, session.AreaIndex);
        Assert.Equal(new ScrollEvent.Ignored(), session.KeyDown(Press('9'), 0));
        Assert.Equal(2, session.AreaIndex);
    }

    [Fact]
    public void Exits()
    {
        var session = new ScrollSession(1);
        Assert.Equal(new ScrollEvent.Exit(), session.KeyDown(Press(KeyCode.Escape), 0));
        Assert.Equal(new ScrollEvent.Exit(), session.KeyDown(Press(KeyCode.LeftBracket, Modifiers.Control), 0));
    }

    [Fact]
    public void ReadsCustomKeysAndRefusesUnusableOnes()
    {
        var keys = ScrollKeys.Parse("DHTN", "eu");
        Assert.Equal('d', keys?.Left);
        Assert.Equal('n', keys?.Right);
        Assert.Equal('e', keys?.HalfPageDown);
        Assert.Equal(ScrollKeys.Standard, ScrollKeys.Parse("hjkl", "du"));
        // Too few, a repeated letter, a letter shared between the two, G, a digit.
        foreach (var (scroll, halfPage) in new[] { ("hjk", "du"), ("hjkk", "du"), ("hjkl", "dl"), ("hjgl", "du"), ("hjkl", "d1"), ("hjkl", "d") })
        {
            Assert.True(ScrollKeys.Parse(scroll, halfPage) is null, $"{scroll} {halfPage} should be refused");
        }
    }

    [Fact]
    public void CustomKeysScrollAndTheStandardOnesNoLonger()
    {
        var keys = ScrollKeys.Parse("dhtn", "eu");
        Assert.NotNull(keys);
        var session = new ScrollSession(1, keys);
        Assert.Equal(Start(ScrollDirection.Left), session.KeyDown(Press('d'), 0));
        Assert.Equal(Start(ScrollDirection.Down), session.KeyDown(Press('h'), 0));
        Assert.Equal(Start(ScrollDirection.Up, dash: true), session.KeyDown(Press('t', Modifiers.Shift), 0));
        Assert.Equal(Start(ScrollDirection.Right), session.KeyDown(Press('n'), 0));
        Assert.Equal(new ScrollEvent.HalfPage(ScrollDirection.Down), session.KeyDown(Press('e'), 0));
        Assert.Equal(new ScrollEvent.HalfPage(ScrollDirection.Up), session.KeyDown(Press('u'), 0));
        Assert.Equal(new ScrollEvent.Ignored(), session.KeyDown(Press('j'), 0));
        // The fixed keys stay.
        Assert.Equal(new ScrollEvent.Bottom(), session.KeyDown(Press('g', Modifiers.Shift), 0));
        Assert.Equal(new ScrollEvent.SelectArea(0), session.KeyDown(Press('n', Modifiers.Control), 0));
    }

    [Fact]
    public void ArrowKeysSelectAreasUnlessToldToScroll()
    {
        var selecting = new ScrollSession(3);
        Assert.Equal(new ScrollEvent.SelectArea(1), selecting.KeyDown(Press(KeyCode.Down), 0));
        Assert.Equal(new ScrollEvent.Ignored(), selecting.KeyDown(Press(KeyCode.Left), 0));

        var scrolling = new ScrollSession(3, arrowsScroll: true);
        Assert.Equal(Start(ScrollDirection.Down), scrolling.KeyDown(Press(KeyCode.Down), 0));
        Assert.Equal(new ScrollEvent.Stop(), scrolling.KeyUp(KeyCode.Down));
        Assert.Equal(Start(ScrollDirection.Up, dash: true), scrolling.KeyDown(Press(KeyCode.Up, Modifiers.Shift), 0));
        Assert.Equal(Start(ScrollDirection.Left), scrolling.KeyDown(Press(KeyCode.Left), 0));
        Assert.Equal(Start(ScrollDirection.Right), scrolling.KeyDown(Press(KeyCode.Right), 0));
        // The areas are still reached with Tab.
        Assert.Equal(new ScrollEvent.SelectArea(1), scrolling.KeyDown(Press(KeyCode.Tab), 0));
    }
}
