// SPDX-License-Identifier: GPL-3.0-only

using static Keyfari.Core.Tests.Keys;

namespace Keyfari.Core.Tests;

public class HintSessionTests
{
    private static HintSession Session() => new(["AA", "AS", "S", "D"]);

    [Fact]
    public void SingleCharacterLabelMatchesAtOnce() =>
        Assert.Equal(new HintEvent.Matched(2, ClickAction.Left), Session().Handle(Press('s')));

    [Fact]
    public void NarrowsThenMatches()
    {
        var session = Session();
        Assert.Equal(new HintEvent.Updated("A", [0, 1]), session.Handle(Press('a')));
        Assert.Equal(new HintEvent.Matched(1, ClickAction.Left), session.Handle(Press('s')));
    }

    [Fact]
    public void RejectsKeysThatMatchNothingAndKeepsPrefix()
    {
        var session = Session();
        session.Handle(Press('a'));
        Assert.Equal(new HintEvent.Rejected(), session.Handle(Press('d')));
        Assert.Equal("A", session.Prefix);
    }

    [Fact]
    public void BackspaceRemovesLastCharacter()
    {
        var session = Session();
        Assert.Equal(new HintEvent.Ignored(), session.Handle(Press(KeyCode.Backspace)));
        session.Handle(Press('a'));
        Assert.Equal(new HintEvent.Updated("", [0, 1, 2, 3]), session.Handle(Press(KeyCode.Backspace)));
    }

    [Fact]
    public void ExitsOnEscapeAndControlBracket()
    {
        var session = Session();
        Assert.Equal(new HintEvent.Exit(), session.Handle(Press(KeyCode.Escape)));
        Assert.Equal(new HintEvent.Exit(), session.Handle(Press(KeyCode.LeftBracket, Modifiers.Control)));
        Assert.Equal(new HintEvent.Ignored(), session.Handle(Press(KeyCode.LeftBracket)));
    }

    [Fact]
    public void SpaceRotatesAndOtherKeysAreIgnored()
    {
        var session = Session();
        Assert.Equal(new HintEvent.Rotate(), session.Handle(Press(KeyCode.Space)));
        Assert.Equal(new HintEvent.Ignored(), session.Handle(Press('1')));
        Assert.Equal(new HintEvent.Ignored(), session.Handle(Press(KeyCode.Tab)));
    }

    [Fact]
    public void IgnoresAutoRepeat()
    {
        var session = Session();
        Assert.Equal(new HintEvent.Ignored(), session.Handle(Press('a', isRepeat: true)));
        Assert.Empty(session.Prefix);
    }

    [Theory]
    [InlineData(Modifiers.None, ClickAction.Left)]
    [InlineData(Modifiers.Shift, ClickAction.Right)]
    [InlineData(Modifiers.Alt, ClickAction.Double)]
    [InlineData(Modifiers.Control, ClickAction.ControlLeft)]
    [InlineData(Modifiers.Win, ClickAction.MoveOnly)]
    public void ModifiersOnTheFinalKeySelectTheAction(Modifiers modifiers, ClickAction action) =>
        Assert.Equal(new HintEvent.Matched(3, action), Session().Handle(Press('d', modifiers)));

    [Fact]
    public void ControlShiftOnTheLastLetterPicksTheElementUp()
    {
        var session = Session();
        Assert.Equal(new HintEvent.PickedUp(2), session.Handle(Press('s', Modifiers.Control | Modifiers.Shift)));
        // On a letter that only narrows, the modifiers mean nothing yet.
        Assert.Equal(new HintEvent.Updated("A", [0, 1]), session.Handle(Press('a', Modifiers.Control | Modifiers.Shift)));
        Assert.Equal(new HintEvent.PickedUp(1), session.Handle(Press('s', Modifiers.Control | Modifiers.Shift)));
        // Shift alone is still a right click.
        Assert.Equal(new HintEvent.Matched(2, ClickAction.Right), Session().Handle(Press('s', Modifiers.Shift)));
    }

    [Fact]
    public void AfterPickingUpAnotherLabelCanBeTyped()
    {
        var session = Session();
        session.Handle(Press('a'));
        session.Handle(Press('s', Modifiers.Control | Modifiers.Shift));
        Assert.Equal("A", session.Prefix);
        session.ClearPrefix();
        Assert.Empty(session.Prefix);
        Assert.Equal(new HintEvent.Matched(3, ClickAction.Left), session.Handle(Press('d')));
    }
}
