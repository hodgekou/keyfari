// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class HintabilityTests
{
    [Fact]
    public void ElementsWithOnlyIgnoredActionsAreNotHintable()
    {
        // Scrolling an element into view is something nearly every element supports.
        Assert.False(Hintability.IsActionable([Actions.ScrollItem]));
        Assert.False(Hintability.IsActionable([]));
        Assert.True(Hintability.IsActionable([Actions.ScrollItem, Actions.Invoke]));
        Assert.True(Hintability.IsActionable([Actions.LegacyDefaultAction]));
    }

    [Fact]
    public void PicksActionableNodesAndBareRows()
    {
        // 0 window ─ 1 pane ─ 2 list item ─ 3 button
        //                   └ 4 list item ─ 5 text
        //                   └ 7 scroll bar
        //          └ 6 group (no patterns)
        string[] roles = [Roles.Window, "Pane", Roles.ListItem, "Button", Roles.ListItem, Roles.Text, "Group", Roles.ScrollBar];
        IReadOnlyList<string>[] actions =
        [
            [Actions.Invoke], [], [], [Actions.Invoke], [Actions.ScrollItem], [], [], [Actions.Invoke],
        ];
        IReadOnlyList<int>[] children = [[1, 6], [2, 4, 7], [3], [], [5], [], [], []];

        var result = Hintability.HintableIndices(roles, actions, children, 0);
        // The window and the scroll bar are excluded even though they have patterns.
        // Item 2 is skipped because its button is hintable; item 4 has no hintable descendant.
        Assert.Equal(new HashSet<int> { 3, 4 }, result.ToHashSet());
    }

    [Theory]
    [InlineData(Roles.ListItem)]
    [InlineData(Roles.DataItem)]
    [InlineData(Roles.TreeItem)]
    public void EveryKindOfRowStaysClickable(string role)
    {
        // 0 list ─ 1 row ─ 2 text
        var result = Hintability.HintableIndices(["List", role, Roles.Text], [[], [], []], [[1], [2], []], 0);
        Assert.Equal([1], result);
    }

    [Fact]
    public void ARootOutsideTheTreeGivesNothing() =>
        Assert.Empty(Hintability.HintableIndices(["Button"], [[Actions.Invoke]], [[]], 3));

    [Fact]
    public void LinkClicksNearItsFirstLine()
    {
        var link = new ElementSnapshot(Roles.Hyperlink, new Rect(100, 200, 300, 40));
        Assert.Equal(new Point(105, 235), link.ClickPoint);

        var button = new ElementSnapshot("Button", new Rect(0, 0, 100, 100), clippedFrame: new Rect(0, 0, 100, 50));
        Assert.Equal(new Point(50, 25), button.ClickPoint);
    }
}
