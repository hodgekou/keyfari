// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

// The macOS flip between accessibility and AppKit coordinates has no counterpart: Windows uses one
// top-left coordinate space, so that test is not ported.
public class ScreenGeometryTests
{
    [Fact]
    public void PicksTheScreenHoldingMostOfTheRect()
    {
        Rect[] screens = [new(0, 0, 1000, 800), new(1000, 0, 1000, 800)];
        Assert.Equal(1, ScreenGeometry.IndexOfScreen(new Rect(900, 100, 400, 100), screens));
    }

    [Fact]
    public void ReturnsNullWhenNoScreenIntersects()
    {
        Rect[] screens = [new(0, 0, 1000, 800)];
        Assert.Null(ScreenGeometry.IndexOfScreen(new Rect(5000, 5000, 10, 10), screens));
    }

    [Fact]
    public void TellsWhatShowsFromWhatIsParkedBeyondTheEdge()
    {
        Rect[] displays = [new(0, 0, 1920, 1080), new(-1470, 124, 1470, 956)];
        // A taskbar button at the bottom of the first display.
        Assert.True(ScreenGeometry.IsOnScreen(new Rect(91, 1000, 59, 75), displays));
        // The same button while an auto-hiding taskbar is below the edge.
        Assert.False(ScreenGeometry.IsOnScreen(new Rect(91, 1076, 59, 75), displays));
        // Half way out.
        Assert.False(ScreenGeometry.IsOnScreen(new Rect(91, 1040, 59, 75), displays));
        Assert.True(ScreenGeometry.IsOnScreen(new Rect(-1400, 1000, 59, 75), displays));
        Assert.False(ScreenGeometry.IsOnScreen(Rect.Empty, displays));
        Assert.False(ScreenGeometry.IsOnScreen(new Rect(0, 0, 10, 10), []));
    }

    [Fact]
    public void ALabelUnderThePointerStepsToItsLeft()
    {
        var size = new Size(24, 16);
        var tip = new Point(500, 300);
        // Right under the arrow.
        var moved = ScreenGeometry.LabelCenter(new Point(505, 308), size, tip);
        Assert.Equal(new Point(485, 308), moved);
        var label = new Rect(moved.X - 12, moved.Y - 8, 24, 16);
        Assert.False(label.Intersects(ScreenGeometry.PointerShadow(tip)));
    }

    [Fact]
    public void ALabelClearOfThePointerStaysPut()
    {
        var size = new Size(24, 16);
        var center = new Point(600, 300);
        Assert.Equal(center, ScreenGeometry.LabelCenter(center, size, new Point(500, 300)));
        // To the left of the tip is clear already.
        Assert.Equal(new Point(480, 305), ScreenGeometry.LabelCenter(new Point(480, 305), size, new Point(500, 300)));
        Assert.Equal(center, ScreenGeometry.LabelCenter(center, size, null));
    }

    [Fact]
    public void ThePointerAndItsStepScaleWithTheDisplay()
    {
        // At 200% the arrow covers twice the pixels, and the label steps twice as far from it.
        var tip = new Point(500, 300);
        Assert.Equal(new Rect(498, 298, 30, 42), ScreenGeometry.PointerShadow(tip, 2));
        Assert.Equal(new Point(482, 320), ScreenGeometry.LabelCenter(new Point(505, 320), new Size(24, 16), tip, 2));
    }
}
