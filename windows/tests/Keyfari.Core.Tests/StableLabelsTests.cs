// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class StableLabelsTests
{
    private static ElementSnapshot Button(string text, string? path = null) =>
        new("Button", Rect.Empty, searchText: text, stableIdentity: path);

    private static Dictionary<string, string> None => [];

    private static IReadOnlyList<string?> Fingerprints(int count) =>
        Enumerable.Range(0, count).Select(index => (string?)$"e{index}").ToList();

    [Fact]
    public void AnElementWithTextIsKnownByItsTextWhereverItSits()
    {
        Assert.Equal("Button|savefile", StableLabels.Fingerprint(Button("Save File")));
        // The same button under another window title or after a banner appeared above it.
        Assert.Equal(
            StableLabels.Fingerprint(Button("Save File", "Window[0]/Group[1]/Button[0]")),
            StableLabels.Fingerprint(Button("Save File", "Window[0]/Group[2]/Button[3]")));
    }

    [Fact]
    public void AnElementWithoutTextIsKnownByItsPlace()
    {
        Assert.Equal("Button@Window[0]/ToolBar[0]/Button[2]", StableLabels.Fingerprint(Button("  ", "Window[0]/ToolBar[0]/Button[2]")));
        Assert.NotEqual(
            StableLabels.Fingerprint(Button("", "Window[0]/ToolBar[0]/Button[2]")),
            StableLabels.Fingerprint(Button("", "Window[0]/ToolBar[0]/Button[3]")));
        Assert.Null(StableLabels.Fingerprint(Button("  ")));
        Assert.Null(StableLabels.Fingerprint(Button("", "")));
    }

    [Fact]
    public void RememberedLabelIsReused()
    {
        string?[] fingerprints = ["a", "b", "c"];
        // The generator hands labels out in sorted order.
        Assert.Equal(["D", "F", "S"], StableLabels.Assign(fingerprints, "sdf", None));

        var remembered = StableLabels.Assign(fingerprints, "sdf", new Dictionary<string, string> { ["a"] = "S" });
        Assert.Equal("S", remembered[0]);
        Assert.Equal(new HashSet<string> { "S", "D", "F" }, remembered.ToHashSet());
    }

    [Fact]
    public void LabelOutsideTheGeneratedSetIsIgnored() =>
        Assert.Equal(["D", "S"], StableLabels.Assign(["a", null], "sdf", new Dictionary<string, string> { ["a"] = "ZZ" }));

    [Fact]
    public void TwoElementsCannotShareARememberedLabel()
    {
        var labels = StableLabels.Assign(["a", "a", "b"], "sdf", new Dictionary<string, string> { ["a"] = "F" });
        Assert.Equal("F", labels[0]);
        Assert.Equal(3, labels.Distinct().Count());
    }

    [Fact]
    public void AChosenLabelIsUsedEvenOutsideTheGeneratedSet()
    {
        // Three elements would get one-letter labels; the chosen one has two.
        var labels = StableLabels.Assign(["a", "b", "c"], "sdfj", None, new Dictionary<string, string> { ["b"] = "SS" });
        Assert.Equal("SS", labels[1]);
        Assert.Equal(3, labels.Distinct().Count());
    }

    [Fact]
    public void NoLabelBeginsAChosenOne()
    {
        var labels = StableLabels.Assign(
            Fingerprints(12), "sdfj",
            new Dictionary<string, string> { ["e1"] = "S" },
            new Dictionary<string, string> { ["e0"] = "S" });
        Assert.Equal("S", labels[0]);
        Assert.Equal(12, labels.Distinct().Count());
        foreach (var label in labels.Skip(1))
        {
            Assert.NotEmpty(label);
            Assert.False(label.StartsWith('S'));
        }
    }

    [Fact]
    public void AChosenLabelBeatsARememberedOneAndGoesToTheFirstOfTwins()
    {
        var labels = StableLabels.Assign(
            ["a", "a", "b"], "sdf",
            new Dictionary<string, string> { ["a"] = "F" },
            new Dictionary<string, string> { ["a"] = "D" });
        Assert.Equal("D", labels[0]);
        Assert.NotEqual("D", labels[1]);
        Assert.Equal(3, labels.Distinct().Count());
    }

    [Fact]
    public void AChosenLabelWithLettersOutsideTheAlphabetIsIgnored() =>
        Assert.Equal(["D", "S"], StableLabels.Assign(["a", "b"], "sdf", None, new Dictionary<string, string> { ["a"] = "Q" }));

    [Fact]
    public void TheFirstElementsGetTheShortLabels()
    {
        // Six elements over three letters: some labels have one letter, the rest two.
        var labels = StableLabels.Assign(new string?[6], "sdf", None);
        Assert.Equal(6, labels.Distinct().Count());
        var lengths = labels.Select(label => label.Length).ToList();
        Assert.Equal(lengths.Order(), lengths);
        Assert.Equal(1, lengths[0]);
        Assert.Equal(2, lengths[^1]);
    }

    [Fact]
    public void NoFirstLabelStartsWithTheExcludedLead()
    {
        var labels = StableLabels.Assign(Fingerprints(30), "sdfj", new Dictionary<string, string> { ["e0"] = "JS" }, excludedLead: 'j');
        Assert.Equal(30, labels.Distinct().Count());
        Assert.All(labels, label => Assert.True(label.Length > 0 && !label.StartsWith('J')));
    }

    [Fact]
    public void SecondaryLabelsStartWithTheLeadAndHaveAtLeastThreeLetters()
    {
        Assert.Equal('J', StableLabels.SecondaryLead("sdfj"));
        Assert.Null(StableLabels.SecondaryLead(""));
        var first = StableLabels.Assign(Fingerprints(10), "sdfj", None, excludedLead: 'J');
        var second = StableLabels.SecondaryLabels(20, "sdfj", 'J', first);
        Assert.Equal(20, second.Count);
        Assert.All(second, label => Assert.True(label.StartsWith('J') && label.Length >= 3));

        // Together the two sets still hold no label that begins another.
        var all = first.Concat(second).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
        foreach (var label in all)
        {
            Assert.DoesNotContain(all, other => other != label && other.StartsWith(label, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void SecondaryLabelsSteerClearOfAChosenLabelWithTheSameLead()
    {
        var second = StableLabels.SecondaryLabels(14, "sdfj", 'J', ["JSS", "D"]);
        Assert.Equal(14, second.Count);
        Assert.DoesNotContain("JSS", second);
        Assert.All(second, label => Assert.True(!label.StartsWith("JSS", StringComparison.Ordinal) && !"JSS".StartsWith(label, StringComparison.Ordinal)));
        Assert.Empty(StableLabels.SecondaryLabels(0, "sdfj", 'J', []));
    }

    [Fact]
    public void TypedTextBecomesUppercaseLetters() => Assert.Equal("SD", StableLabels.NormalizedCustomLabel(" s1d "));

    [Fact]
    public void ChecksAChosenLabel()
    {
        const string alphabet = "sdfj";
        Assert.Null(StableLabels.Problem("SD", alphabet, ["F"]));
        Assert.Equal(new CustomLabelProblem(CustomLabelProblemKind.Empty), StableLabels.Problem("", alphabet, []));
        Assert.Equal(new CustomLabelProblem(CustomLabelProblemKind.TooLong), StableLabels.Problem("SDFJ", alphabet, []));
        Assert.Equal(new CustomLabelProblem(CustomLabelProblemKind.NotInAlphabet), StableLabels.Problem("SQ", alphabet, []));
        // One label must not be the beginning of another, in either direction.
        Assert.Equal(new CustomLabelProblem(CustomLabelProblemKind.Conflicts, "SD"), StableLabels.Problem("S", alphabet, ["SD"]));
        Assert.Equal(new CustomLabelProblem(CustomLabelProblemKind.Conflicts, "S"), StableLabels.Problem("SD", alphabet, ["S"]));
    }
}
