// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class WindowOcclusionTests
{
    private readonly Rect window = new(100, 100, 600, 400);

    [Fact]
    public void APointShowsUnlessAWindowInFrontCoversIt()
    {
        Rect[] inFront = [new(0, 0, 300, 300)];
        Assert.False(WindowOcclusion.IsVisible(new Point(200, 200), inFront));
        Assert.True(WindowOcclusion.IsVisible(new Point(500, 400), inFront));
        Assert.True(WindowOcclusion.IsVisible(new Point(200, 200), []));
    }

    [Fact]
    public void NothingInFrontMeansFullyVisible() => Assert.Equal(1, WindowOcclusion.VisibleFraction(window, []));

    [Fact]
    public void AWindowUnderAnotherIsNotVisible() =>
        Assert.Equal(0, WindowOcclusion.VisibleFraction(window, [new Rect(0, 0, 2000, 2000)]));

    [Fact]
    public void HalfCoveredIsAboutHalfVisible() =>
        Assert.Equal(0.5, WindowOcclusion.VisibleFraction(window, [new Rect(100, 100, 300, 400)]));

    [Fact]
    public void AnEmptyFrameIsNotVisible() => Assert.Equal(0, WindowOcclusion.VisibleFraction(Rect.Empty, []));
}
