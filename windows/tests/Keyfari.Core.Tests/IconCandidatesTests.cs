// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class IconCandidatesTests
{
    /// <summary>A toolbar: icons of 20 pixels, 36 pixels apart, at height <paramref name="y"/>.</summary>
    private static List<Rect> Row(int count, double y = 10, double startX = 20) =>
        Enumerable.Range(0, count).Select(index => new Rect(startX + index * 36, y, 20, 20)).ToList();

    private static List<Rect> Tabs() =>
        Enumerable.Range(0, 4).Select(index => new Rect(20, 110 + index * 48, 20, 20)).ToList();

    [Fact]
    public void ARowOfIconsIsFoundInReadingOrder()
    {
        var icons = Row(5);
        var shuffled = new[] { icons[3], icons[0], icons[4], icons[2], icons[1] };
        Assert.Equal(icons, IconCandidates.Find(shuffled, []));
    }

    [Fact]
    public void AColumnCountsToo()
    {
        var column = Enumerable.Range(0, 4).Select(index => new Rect(10, 40 + index * 34, 22, 22)).ToList();
        Assert.Equal(column, IconCandidates.Find(column, []));
    }

    [Fact]
    public void ALoneShapeOrAPairIsNotEnough()
    {
        Assert.Empty(IconCandidates.Find(Row(1), []));
        Assert.Empty(IconCandidates.Find(Row(2), []));
    }

    [Fact]
    public void APairAtTheFarEndOfASidebarContinuesItsColumn()
    {
        // Four tabs at the top of a sidebar, and a phone and a menu icon far below them.
        Rect[] pair = [new(22, 547, 14, 20), new(21, 600, 17, 11)];
        Assert.Equal(Tabs().Concat(pair), IconCandidates.Find(Tabs().Concat(pair).ToList(), []));
    }

    [Fact]
    public void APairOutOfLineWithARunIsNotEnough()
    {
        Rect[] pair = [new(300, 547, 20, 20), new(300, 600, 20, 20)];
        Assert.Equal(Tabs(), IconCandidates.Find(Tabs().Concat(pair).ToList(), []));
    }

    [Fact]
    public void ALoneShapeInLineWithARunIsNotEnough()
    {
        var lone = new Rect(20, 600, 20, 20);
        Assert.Equal(Tabs(), IconCandidates.Find([.. Tabs(), lone], []));
    }

    [Fact]
    public void ShapesFarApartDoNotMakeARow()
    {
        var scattered = new[] { 0, 300, 600 }.Select(x => new Rect(x, 10, 20, 20)).ToList();
        Assert.Empty(IconCandidates.Find(scattered, []));
    }

    [Fact]
    public void ThePartsOfOneIconAreJoined()
    {
        // The third icon is drawn as two pieces, like a speaker and its waves.
        var outlines = Row(2);
        outlines.Add(new Rect(92, 12, 8, 16));
        outlines.Add(new Rect(102, 10, 10, 20));
        var found = IconCandidates.Find(outlines, []);
        Assert.Equal(3, found.Count);
        Assert.Equal(new Rect(92, 10, 20, 20), found[^1]);
    }

    [Fact]
    public void LettersJoinIntoAWordThatIsTooWideToBeAnIcon()
    {
        // Twelve letters, 7 pixels wide and 2 pixels apart.
        var letters = Enumerable.Range(0, 12).Select(index => new Rect(20 + index * 9, 10, 7, 12)).ToList();
        Assert.Empty(IconCandidates.Find(letters, []));
    }

    [Fact]
    public void WhatAlreadyHasALabelOrIsTextIsLeftAlone()
    {
        var icons = Row(5);
        // The first two are a real button and a recognised word.
        Rect[] occupied = [icons[0].Inset(-4, -4), icons[1]];
        Assert.Equal(icons.Skip(2), IconCandidates.Find(icons, occupied));
    }

    [Fact]
    public void BigAndThinShapesAreNotIcons()
    {
        var outlines = Row(4);
        outlines.Add(new Rect(0, 0, 400, 40)); // the toolbar itself
        outlines.Add(new Rect(170, 10, 30, 4)); // a divider in line with the icons
        Assert.Equal(Row(4), IconCandidates.Find(outlines, []));
    }

    [Fact]
    public void NeverReturnsMoreThanTheLimit()
    {
        var limits = new IconCandidates.Limits { MaximumCount = 3 };
        Assert.Equal(3, IconCandidates.Find(Row(8), [], limits).Count);
    }
}
