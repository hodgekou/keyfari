// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class ElementTests
{
    [Fact]
    public void AnElementIsClickedInTheMiddleOfWhatShows()
    {
        var frame = new Rect(100, 100, 200, 40);
        Assert.Equal(new Point(200, 120), new ElementSnapshot("Button", frame).ClickPoint);
        // Half of it is scrolled out of view.
        var clipped = new Rect(100, 100, 100, 40);
        Assert.Equal(new Point(150, 120), new ElementSnapshot("Button", frame, clipped).ClickPoint);
    }

    [Fact]
    public void AClippedLinkIsClickedInsideWhatShows()
    {
        var frame = new Rect(100, 100, 300, 60);
        // Only the top-right part shows, so the usual point near the bottom-left corner is hidden.
        var clipped = new Rect(250, 100, 150, 20);
        var point = new ElementSnapshot(Roles.Hyperlink, frame, clipped).ClickPoint;
        Assert.True(clipped.Contains(point));
    }

    [Fact]
    public void TextFieldsAcceptText()
    {
        // UI Automation has one control type for single and multi-line fields and search boxes.
        Assert.True(new ElementSnapshot(Roles.Edit, Rect.Empty).AcceptsText);
        Assert.True(new ElementSnapshot(Roles.ComboBox, Rect.Empty).AcceptsText);
        Assert.False(new ElementSnapshot("Button", Rect.Empty).AcceptsText);
    }

    [Fact]
    public void ReadingOrderGoesRowByRowThenLeftToRight()
    {
        static ElementSnapshot Button(string name, double x, double y) =>
            new("Button", new Rect(x, y, 20, 10), searchText: name);
        ElementSnapshot[] elements = [Button("lower", 0, 100), Button("right", 300, 12), Button("left", 10, 14)];
        Assert.Equal(["left", "right", "lower"], ReadingOrder.Sorted(elements).Select(element => element.SearchText));
    }

    [Fact]
    public void AShortcutNeedsARealModifier()
    {
        Assert.False(new Shortcut(KeyCode.Space, Modifiers.None).IsUsable);
        Assert.False(new Shortcut(KeyCode.Space, Modifiers.Shift).IsUsable);
        Assert.True(new Shortcut(KeyCode.Space, Modifiers.Shift | Modifiers.Alt).IsUsable);
        Assert.True(new Shortcut(KeyCode.Space, Modifiers.Win).IsUsable);
        Assert.Equal(["Ctrl", "←"], new Shortcut(KeyCode.Left, Modifiers.Control).DisplayParts);
        Assert.Equal("Key C8", KeyCode.NameOf(200));
    }

    [Fact]
    public void ClickActionsFollowTheModifiers()
    {
        Assert.Equal(ClickAction.Left, ClickActions.FromModifiers(Modifiers.None));
        Assert.Equal(ClickAction.Right, ClickActions.FromModifiers(Modifiers.Shift));
        Assert.Equal(ClickAction.Double, ClickActions.FromModifiers(Modifiers.Alt));
        Assert.Equal(ClickAction.ControlLeft, ClickActions.FromModifiers(Modifiers.Control));
        Assert.Equal(ClickAction.MoveOnly, ClickActions.FromModifiers(Modifiers.Win));
        Assert.Equal(2, ClickAction.Double.ClickCount());
        Assert.Equal(0, ClickAction.MoveOnly.ClickCount());
    }

    [Fact]
    public void SnapshotsWithTheSameContentAreEqual()
    {
        // The actions are a list, which is compared by content, as on macOS.
        var one = new ElementSnapshot("Button", new Rect(0, 0, 10, 10), actions: [Actions.Invoke]);
        var other = new ElementSnapshot("Button", new Rect(0, 0, 10, 10), actions: [Actions.Invoke]);
        Assert.Equal(one, other);
        Assert.Equal(one.GetHashCode(), other.GetHashCode());
        Assert.NotEqual(one, new ElementSnapshot("Button", new Rect(0, 0, 10, 10), actions: [Actions.Toggle]));
    }

    [Fact]
    public void ARectangleIncludesItsTopLeftEdgesButNotItsBottomRightOnes()
    {
        // The rules of CoreGraphics, which the macOS geometry relies on.
        var rect = new Rect(0, 0, 10, 10);
        Assert.True(rect.Contains(new Point(0, 0)));
        Assert.False(rect.Contains(new Point(10, 5)));
        Assert.False(rect.Intersects(new Rect(10, 0, 10, 10)));
        Assert.Equal(new Rect(0, 0, 10, 10), new Rect(10, 10, -10, -10));
    }
}
