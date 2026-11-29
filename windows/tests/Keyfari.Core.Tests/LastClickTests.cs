// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class LastClickTests
{
    private const string App = "example.exe";

    private static ElementSnapshot Button(string text, double x = 0) =>
        new("Button", new Rect(x, 0, 80, 20), searchText: text);

    [Fact]
    public void RemembersWhatWasClickedAndHow()
    {
        var click = LastClick.Create(Button("Next"), App, ClickAction.Right);
        Assert.Equal("Button|next", click?.Fingerprint);
        Assert.Equal(ClickAction.Right, click?.Action);
        Assert.Equal(App, click?.AppId);
    }

    [Fact]
    public void DoesNotRememberWhatCannotBeRepeated()
    {
        Assert.Null(LastClick.Create(Button(""), App, ClickAction.Left));
        Assert.Null(LastClick.Create(Button("Next"), "", ClickAction.Left));
        Assert.Null(LastClick.Create(Button("Next"), App, ClickAction.MoveOnly));
    }

    [Fact]
    public void FindsTheSameElementWhereverItMovedTo()
    {
        var click = LastClick.Create(Button("Next", 10), App, ClickAction.Left);
        Assert.NotNull(click);
        ElementSnapshot[] elements = [Button("Previous"), Button("Next", 400), Button("Next", 800)];
        Assert.Equal(1, click.IndexIn(elements, [App, App, App]));
        // The same text in another application is another element.
        Assert.Equal(2, click.IndexIn(elements, [App, "explorer.exe", App]));
        Assert.Null(click.IndexIn([Button("Previous")], [App]));
        Assert.Null(click.IndexIn([], []));
    }
}
