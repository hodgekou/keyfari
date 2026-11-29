// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

// The macOS test that decodes stored entries without a use count is in SettingsArchiveTests,
// where Windows reads entries.
public class StableLabelBookTests
{
    private const string Terminal = "windowsterminal.exe";
    private const string Notepad = "notepad.exe";
    private static readonly DateTimeOffset Start = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);

    private static ElementSnapshot Button(string text) => new("Button", Rect.Empty, searchText: text);

    private static DateTimeOffset Later(double seconds) => Start.AddSeconds(seconds);

    [Fact]
    public void AFirstClickAddsAnEntryUsedOnce()
    {
        var book = new StableLabelBook();
        Assert.True(book.Remember("S", Button("Save"), Terminal, Start));
        var entry = Assert.Single(book.Entries);
        Assert.Equal("S", entry.Label);
        Assert.Equal("Save", entry.Title);
        Assert.Equal(1, entry.UseCount);
        Assert.False(entry.IsCustom);
    }

    [Fact]
    public void EveryFurtherClickCountsAndTakesTheNewLabel()
    {
        var book = new StableLabelBook();
        book.Remember("S", Button("Save"), Terminal, Start);
        book.Remember("D", Button("Save"), Terminal, Later(60));
        var entry = Assert.Single(book.Entries);
        Assert.Equal("D", entry.Label);
        Assert.Equal(2, entry.UseCount);
        Assert.Equal(Later(60), entry.LastUsed);
    }

    [Fact]
    public void TheSameTextInAnotherApplicationIsAnotherEntry()
    {
        var book = new StableLabelBook();
        book.Remember("S", Button("Save"), Terminal, Start);
        book.Remember("S", Button("Save"), Notepad, Start);
        Assert.Equal(2, book.Entries.Count);
    }

    [Fact]
    public void AnElementThatCannotBeToldApartIsNotRemembered()
    {
        var book = new StableLabelBook();
        Assert.False(book.Remember("S", Button(""), Terminal, Start));
        Assert.False(book.Remember("S", Button("Save"), "", Start));
        Assert.Empty(book.Entries);
    }

    [Fact]
    public void AnElementWithoutTextIsListedByItsRole()
    {
        var book = new StableLabelBook();
        var icon = new ElementSnapshot("Button", Rect.Empty, stableIdentity: "Window[0]/Button[2]");
        book.Remember("S", icon, Terminal, Start);
        Assert.Equal("Button", book.Entries[0].Title);
    }

    [Fact]
    public void ALongTitleIsShortened()
    {
        var book = new StableLabelBook();
        book.Remember("S", Button("  " + new string('x', 100) + "  "), Terminal, Start);
        Assert.Equal(new string('x', 80), book.Entries[0].Title);
    }

    [Fact]
    public void ListsTheMostUsedFirstAndTheLatestOfEquals()
    {
        var book = new StableLabelBook();
        book.Remember("S", Button("Once, early"), Terminal, Start);
        book.Remember("D", Button("Twice"), Terminal, Later(10));
        book.Remember("D", Button("Twice"), Terminal, Later(20));
        book.Remember("F", Button("Once, late"), Terminal, Later(30));
        Assert.Equal(["Twice", "Once, late", "Once, early"], book.ByUse.Select(entry => entry.Title));
    }

    [Fact]
    public void AChosenLabelStaysWhenTheElementIsClickedUnderAnother()
    {
        var book = new StableLabelBook();
        book.Remember("S", Button("Save"), Terminal, Start);
        var id = book.Entries[0].Id;
        Assert.Null(book.SetCustomLabel("JK", id, "sdfjk"));
        book.Remember("D", Button("Save"), Terminal, Later(5));
        Assert.Equal("JK", book.Entries[0].Label);
        Assert.True(book.Entries[0].IsCustom);
        Assert.Equal(2, book.Entries[0].UseCount);
    }

    [Fact]
    public void AChosenLabelMustNotClashWithAnotherOfTheSameApplication()
    {
        var book = new StableLabelBook();
        book.Remember("S", Button("Save"), Terminal, Start);
        book.Remember("D", Button("Open"), Terminal, Start);
        book.Remember("F", Button("Open"), Notepad, Start);
        var ids = book.Entries.Select(entry => entry.Id).ToList();
        Assert.Null(book.SetCustomLabel("JK", ids[0], "sdfjk"));
        Assert.Equal(new CustomLabelProblem(CustomLabelProblemKind.Conflicts, "JK"), book.SetCustomLabel("J", ids[1], "sdfjk"));
        Assert.Equal("D", book.Entries[1].Label);
        // Another application has labels of its own.
        Assert.Null(book.SetCustomLabel("J", ids[2], "sdfjk"));
        Assert.Null(book.SetCustomLabel("JK", "no such entry", "sdfjk"));
    }

    [Fact]
    public void AssignsChosenAndRememberedLabelsPerApplication()
    {
        var book = new StableLabelBook();
        book.Remember("F", Button("Save"), Terminal, Start);
        book.Remember("D", Button("Open"), Terminal, Start);
        var open = book.Entries.First(entry => entry.Title == "Open").Id;
        Assert.Null(book.SetCustomLabel("JJ", open, "sdfj"));

        ElementSnapshot[] elements = [Button("Save"), Button("Open"), Button("Save")];
        var labels = book.Assign(elements, [Terminal, Terminal, Notepad], "sdfj");
        Assert.Equal("F", labels[0]);
        Assert.Equal("JJ", labels[1]);
        // The same text in another application has no remembered label.
        Assert.NotEqual("F", labels[2]);
        Assert.Equal(3, labels.Distinct().Count());

        var fresh = book.Assign(elements, [Terminal, Terminal, Terminal], "sdfj", useMemory: false);
        Assert.DoesNotContain("JJ", fresh);
        Assert.Equal(7, book.Assign(elements, [Terminal, Terminal, Terminal], "sdfj", reserve: 4).Count);
    }

    [Fact]
    public void DropsTheEntriesUnusedLongestButKeepsChosenOnes()
    {
        var book = new StableLabelBook(capacity: 2);
        book.Remember("S", Button("Oldest, chosen"), Terminal, Start);
        Assert.Null(book.SetCustomLabel("J", book.Entries[0].Id, "sdfj"));
        book.Remember("D", Button("Old"), Terminal, Later(10));
        book.Remember("F", Button("New"), Terminal, Later(20));
        Assert.Equal(new HashSet<string> { "Oldest, chosen", "New" }, book.Entries.Select(entry => entry.Title).ToHashSet());
    }

    [Fact]
    public void RemovesOneOrAll()
    {
        var book = new StableLabelBook();
        book.Remember("S", Button("Save"), Terminal, Start);
        book.Remember("D", Button("Open"), Terminal, Start);
        book.Remove(book.Entries[0].Id);
        Assert.Equal(["Open"], book.Entries.Select(entry => entry.Title));
        book.RemoveAll();
        Assert.Empty(book.Entries);
    }
}
