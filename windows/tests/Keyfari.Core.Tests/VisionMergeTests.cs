// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class VisionMergeTests
{
    [Fact]
    public void IntersectionOverUnion()
    {
        var a = new Rect(0, 0, 10, 10);
        Assert.Equal(1, VisionMerge.IntersectionOverUnion(a, a));
        Assert.Equal(0, VisionMerge.IntersectionOverUnion(a, new Rect(20, 20, 5, 5)));
        var half = VisionMerge.IntersectionOverUnion(a, new Rect(5, 0, 10, 10));
        Assert.True(Math.Abs(half - 1.0 / 3.0) < 0.0001);
    }

    [Fact]
    public void KeepsOnlyRegionsThatAddSomething()
    {
        Rect[] existing = [new(0, 0, 100, 30)];
        Rect[] regions =
        [
            new(20, 8, 60, 14), // the title of the existing button
            new(0, 100, 80, 16), // text nothing covers
            new(300, 300, 4, 4), // noise
        ];
        Assert.Equal([1], VisionMerge.NewRegions(regions, existing));
    }
}
