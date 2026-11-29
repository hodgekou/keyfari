// SPDX-License-Identifier: GPL-3.0-only

using static Keyfari.Core.Tests.Keys;

namespace Keyfari.Core.Tests;

public class SearchSessionTests
{
    /// <summary>Stands in for the system's romanization with a few known characters.</summary>
    private sealed class FakeTransliterator : ITransliterator
    {
        private static readonly Dictionary<char, string> Syllables = new()
        {
            ['保'] = "bǎo",
            ['存'] = "cún",
            ['取'] = "qǔ",
            ['消'] = "xiāo",
        };

        public int Calls { get; private set; }

        public string? ToLatin(string text)
        {
            Calls++;
            if (!text.All(character => Syllables.ContainsKey(character) || char.IsAscii(character))) return null;
            // One syllable per character, separated by spaces, with the diacritics already stripped.
            return string.Join(" ", text.Select(character => Syllables.TryGetValue(character, out var syllable)
                ? StripDiacritics(syllable)
                : character.ToString()));
        }

        private static string StripDiacritics(string text) =>
            new(text.Normalize(System.Text.NormalizationForm.FormD)
                .Where(character => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(character) != System.Globalization.UnicodeCategory.NonSpacingMark)
                .ToArray());
    }

    // With the alphabet "sad", three matches are labelled S, A, D in order.
    private static SearchSession Session() => new(["Save File", "Save As…", "Delete", "Open"], "sad");

    private static void Type(SearchSession session, string keys)
    {
        foreach (var key in keys) session.Handle(Press(key));
    }

    [Fact]
    public void NormalizesCaseAndWhitespace() => Assert.Equal("savefile", SearchSession.Normalize("  Save  File\n"));

    [Fact]
    public void EmptyQueryMatchesNothing()
    {
        var session = Session();
        Assert.Empty(session.Matches);
        Assert.Null(session.Focus);
    }

    [Fact]
    public void FiltersBySubstringAndFocusesTheFirstMatch()
    {
        var session = Session();
        Assert.Equal(new SearchEvent.Updated(), session.Handle(Press('s')));
        Type(session, "ave");
        Assert.Equal("save", session.Query);
        Assert.Equal([0, 1], session.Matches);
        Assert.Equal(2, session.Labels.Count);
        Assert.Equal(0, session.FocusedIndex);
    }

    [Fact]
    public void AsteriskAndSemicolonMatchEverything()
    {
        var first = Session();
        first.Handle(Press('8', Modifiers.Shift));
        Assert.Equal([0, 1, 2, 3], first.Matches);

        var second = Session();
        second.Handle(Press(';'));
        Assert.Equal([0, 1, 2, 3], second.Matches);
    }

    [Fact]
    public void FocusMovesAndWraps()
    {
        var session = Session();
        Type(session, "save");
        Assert.Equal(new SearchEvent.Updated(), session.Handle(Press(KeyCode.Tab)));
        Assert.Equal(1, session.FocusedIndex);
        Assert.Equal(new SearchEvent.Updated(), session.Handle(Press(KeyCode.Down)));
        Assert.Equal(0, session.FocusedIndex);
        session.Handle(Press(KeyCode.Tab, Modifiers.Shift));
        Assert.Equal(1, session.FocusedIndex);
        session.Handle(Press(KeyCode.Up));
        Assert.Equal(0, session.FocusedIndex);
        session.Handle(Press('n', Modifiers.Control));
        Assert.Equal(1, session.FocusedIndex);
        session.Handle(Press('p', Modifiers.Control));
        Assert.Equal(0, session.FocusedIndex);
    }

    [Fact]
    public void ShiftLetterJumpsFocusToALabel()
    {
        var session = Session();
        Type(session, "e");
        // "e" matches Save File, Save As…, Delete, Open; three letters cannot label four, so labels have two characters.
        Assert.Equal(4, session.Matches.Count);
        var target = session.Labels[2];
        foreach (var character in target)
        {
            Assert.Equal(new SearchEvent.Updated(), session.Handle(Press(char.ToLowerInvariant(character), Modifiers.Shift)));
        }
        Assert.Equal(2, session.Focus);
        Assert.Empty(session.LabelPrefix);
        // Shift-letters never change the query.
        Assert.Equal("e", session.Query);
    }

    [Fact]
    public void LabelKeyThatMatchesNothingIsRejected()
    {
        var session = Session();
        Type(session, "save");
        Assert.Equal(new SearchEvent.Rejected(), session.Handle(Press('e', Modifiers.Shift)));
    }

    [Fact]
    public void EnterActsOnTheFocusedMatch()
    {
        var session = Session();
        Assert.Equal(new SearchEvent.Ignored(), session.Handle(Press(KeyCode.Enter)));
        Type(session, "de");
        Assert.Equal([2], session.Matches);
        Assert.Equal(new SearchEvent.Act(2, ClickAction.Left), session.Handle(Press(KeyCode.Enter)));
        Assert.Equal(new SearchEvent.Act(2, ClickAction.Right), session.Handle(Press(KeyCode.Enter, Modifiers.Shift)));
        Assert.Equal(new SearchEvent.Act(2, ClickAction.ControlLeft), session.Handle(Press(KeyCode.Enter, Modifiers.Control)));
        Assert.Equal(new SearchEvent.Act(2, ClickAction.MoveOnly), session.Handle(Press(KeyCode.Enter, Modifiers.Alt)));
        Assert.Equal(new SearchEvent.Ignored(), session.Handle(Press(KeyCode.Enter, isRepeat: true)));
    }

    [Fact]
    public void AltAndWinLettersDoNotType()
    {
        var session = Session();
        Assert.Equal(new SearchEvent.Ignored(), session.Handle(Press('s', Modifiers.Alt)));
        Assert.Equal(new SearchEvent.Ignored(), session.Handle(Press('s', Modifiers.Win)));
        Assert.Empty(session.Query);
    }

    [Fact]
    public void BackspaceShortensTheLabelPrefixBeforeTheQuery()
    {
        var session = Session();
        Type(session, "e");
        session.Handle(Press('s', Modifiers.Shift));
        Assert.Equal("S", session.LabelPrefix);
        Assert.Equal(new SearchEvent.Updated(), session.Handle(Press(KeyCode.Backspace)));
        Assert.Empty(session.LabelPrefix);
        Assert.Equal("e", session.Query);
        Assert.Equal(new SearchEvent.Updated(), session.Handle(Press(KeyCode.Backspace)));
        Assert.Empty(session.Query);
        Assert.Equal(new SearchEvent.Ignored(), session.Handle(Press(KeyCode.Backspace)));
    }

    [Fact]
    public void Exits()
    {
        var session = Session();
        Assert.Equal(new SearchEvent.Exit(), session.Handle(Press(KeyCode.Escape)));
        Assert.Equal(new SearchEvent.Exit(), session.Handle(Press(KeyCode.LeftBracket, Modifiers.Control)));
    }

    [Fact]
    public void ReadingOrderGoesRowByRow()
    {
        static ElementSnapshot Button(double x, double y) => new("Button", new Rect(x, y, 10, 10));
        var sorted = ReadingOrder.Sorted([Button(300, 100), Button(10, 200), Button(20, 102), Button(5, 20)]);
        Assert.Equal([5.0, 20, 300, 10], sorted.Select(element => element.Frame.X));
    }

    [Fact]
    public void ChineseTextIsFoundByPinyin()
    {
        var transliterator = new FakeTransliterator();
        Assert.Equal(["save"], SearchSession.SearchForms("Save", transliterator));
        var forms = SearchSession.SearchForms("保存", transliterator);
        Assert.Contains("保存", forms);
        Assert.Contains("baocun", forms);
        Assert.Contains("bc", forms);

        var session = new SearchSession(["保存", "取消", "Open"], "sad", transliterator);
        Type(session, "bc");
        Assert.Equal([0], session.Matches);
        session.Handle(Press(KeyCode.Backspace));
        session.Handle(Press(KeyCode.Backspace));
        Type(session, "quxiao");
        Assert.Equal([1], session.Matches);
    }

    [Fact]
    public void LatinTextIsNotTransliterated()
    {
        // Only text with characters beyond ASCII is worth the call.
        var transliterator = new FakeTransliterator();
        SearchSession.SearchForms("Save File", transliterator);
        SearchSession.SearchForms("   ", transliterator);
        Assert.Equal(0, transliterator.Calls);
    }

    [Fact]
    public void WithoutATransliteratorOrARomanizationTheTextAloneIsSearched()
    {
        Assert.Equal(["保存"], SearchSession.SearchForms("保存", null));
        // The fake knows no romanization for these characters.
        Assert.Equal(["你好"], SearchSession.SearchForms("你好", new FakeTransliterator()));
        Assert.Equal([""], SearchSession.SearchForms(" ", null));
    }

    [Fact]
    public void TextRolesAcceptText()
    {
        Assert.True(new ElementSnapshot(Roles.Edit, Rect.Empty).AcceptsText);
        Assert.False(new ElementSnapshot("Button", Rect.Empty).AcceptsText);
    }
}
