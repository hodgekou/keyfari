// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

/// <summary>
/// Writes real files in a folder of their own. A process that ends midway is imitated with
/// <see cref="AtomicFiles.Abandoned"/>, which leaves the files as they are at that step.
/// </summary>
public sealed class AtomicFilesTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "keyfari-tests-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> errors = [];

    public AtomicFilesTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        AtomicFiles.BeforeStep = null;
        Directory.Delete(folder, recursive: true);
    }

    private string Settings => Path.Combine(folder, "settings.json");
    private string Labels => Path.Combine(folder, "labels.json");
    private string Journal => Path.Combine(folder, AtomicFiles.JournalFile);

    private void Log(string message, Exception exception) => errors.Add($"{message}: {exception.Message}");

    private bool WriteBoth(string settings, string labels) =>
        AtomicFiles.WriteAll([(Settings, settings), (Labels, labels)], Log);

    private void Recover() => AtomicFiles.Recover(folder, Log);

    private void SeedOld()
    {
        File.WriteAllText(Settings, "old settings");
        File.WriteAllText(Labels, "old labels");
    }

    private string[] Names() => Directory.GetFiles(folder).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal).ToArray();

    private void AssertNoLeftovers() => Assert.Equal(["labels.json", "settings.json"], Names());

    /// <summary>Makes the step <paramref name="name"/> of file <paramref name="index"/> throw <paramref name="exception"/>.</summary>
    private static void FailAt(string name, int index, Func<Exception> exception) =>
        AtomicFiles.BeforeStep = (step, position) =>
        {
            if (step == name && position == index) throw exception();
        };

    [Fact]
    public void ReplacesEveryFile()
    {
        SeedOld();

        Assert.True(WriteBoth("new settings", "new labels"));

        Assert.Equal("new settings", File.ReadAllText(Settings));
        Assert.Equal("new labels", File.ReadAllText(Labels));
        AssertNoLeftovers();
        Assert.Empty(errors);
    }

    [Fact]
    public void ASwapThatFailsPutsTheEarlierFilesBack()
    {
        SeedOld();
        FailAt("swap", 1, () => new IOException("locked"));

        Assert.False(WriteBoth("new settings", "new labels"));

        Assert.Equal("old settings", File.ReadAllText(Settings));
        Assert.Equal("old labels", File.ReadAllText(Labels));
        AssertNoLeftovers();
    }

    [Fact]
    public void AFileThatWasNewIsRemovedAgainWhenALaterSwapFails()
    {
        File.WriteAllText(Labels, "old labels");
        FailAt("swap", 1, () => new IOException("locked"));

        Assert.False(WriteBoth("new settings", "new labels"));

        Assert.False(File.Exists(Settings));
        Assert.Equal("old labels", File.ReadAllText(Labels));
    }

    [Fact]
    public void AnEndBetweenTheSwapsIsCompletedAtTheNextStart()
    {
        SeedOld();
        FailAt("swap", 1, () => new AtomicFiles.Abandoned());

        Assert.Throws<AtomicFiles.Abandoned>(() => WriteBoth("new settings", "new labels"));
        // What the review found: new settings next to old labels.
        Assert.Equal("new settings", File.ReadAllText(Settings));
        Assert.Equal("old labels", File.ReadAllText(Labels));

        AtomicFiles.BeforeStep = null;
        Recover();

        Assert.Equal("new settings", File.ReadAllText(Settings));
        Assert.Equal("new labels", File.ReadAllText(Labels));
        AssertNoLeftovers();
        Assert.Empty(errors);
    }

    [Fact]
    public void AnEndBeforeTheFirstSwapIsCompletedAtTheNextStart()
    {
        SeedOld();
        FailAt("swap", 0, () => new AtomicFiles.Abandoned());

        Assert.Throws<AtomicFiles.Abandoned>(() => WriteBoth("new settings", "new labels"));
        AtomicFiles.BeforeStep = null;
        Recover();

        Assert.Equal("new settings", File.ReadAllText(Settings));
        Assert.Equal("new labels", File.ReadAllText(Labels));
        AssertNoLeftovers();
    }

    [Fact]
    public void AnEndDuringARollbackIsUndoneAtTheNextStart()
    {
        var usage = Path.Combine(folder, "usage.json");
        File.WriteAllText(Settings, "old settings");
        File.WriteAllText(usage, "old usage");
        // Three files: the third swap fails, and the process ends while the second is being put back.
        AtomicFiles.BeforeStep = (step, position) =>
        {
            if (step == "swap" && position == 2) throw new IOException("locked");
            if (step == "undo" && position == 0) throw new AtomicFiles.Abandoned();
        };

        Assert.Throws<AtomicFiles.Abandoned>(() =>
            AtomicFiles.WriteAll([(Settings, "new settings"), (Labels, "new labels"), (usage, "new usage")], Log));
        AtomicFiles.BeforeStep = null;
        Recover();

        Assert.Equal("old settings", File.ReadAllText(Settings));
        Assert.False(File.Exists(Labels));
        Assert.Equal("old usage", File.ReadAllText(usage));
        Assert.False(File.Exists(Journal));
        Assert.Equal(["settings.json", "usage.json"], Names());
    }

    [Fact]
    public void ARollbackThatCannotFinishIsFinishedAtTheNextStart()
    {
        SeedOld();
        var usage = Path.Combine(folder, "usage.json");
        File.WriteAllText(usage, "old usage");
        AtomicFiles.BeforeStep = (step, position) =>
        {
            if (step == "swap" && position == 2) throw new IOException("locked");
            if (step == "undo" && position == 0) throw new IOException("still locked");
        };

        Assert.False(AtomicFiles.WriteAll([(Settings, "new settings"), (Labels, "new labels"), (usage, "new usage")], Log));
        Assert.Equal("new settings", File.ReadAllText(Settings));
        Assert.True(File.Exists(Journal));

        AtomicFiles.BeforeStep = null;
        Recover();

        Assert.Equal("old settings", File.ReadAllText(Settings));
        Assert.Equal("old labels", File.ReadAllText(Labels));
        Assert.Equal("old usage", File.ReadAllText(usage));
        Assert.False(File.Exists(Journal));
    }

    [Fact]
    public void AJournalThatOutlivedItsWriteDoesNotMoveALaterTemporary()
    {
        SeedOld();
        FailAt("swap", 0, () => new AtomicFiles.Abandoned());
        Assert.Throws<AtomicFiles.Abandoned>(() => WriteBoth("new settings", "new labels"));
        AtomicFiles.BeforeStep = null;
        var journalText = File.ReadAllText(Journal);
        Recover();
        // The journal comes back, as if it could not be deleted, and a later write of one file
        // ended while its temporary was half written.
        File.WriteAllText(Journal, journalText);
        File.WriteAllText(Settings + AtomicFiles.TemporarySuffix, "newer sett");

        Recover();

        Assert.Equal("new settings", File.ReadAllText(Settings));
        Assert.Equal("new labels", File.ReadAllText(Labels));
        AssertNoLeftovers();
    }

    [Fact]
    public void AJournalThatNamesAFileOutsideItsFolderIsIgnored()
    {
        SeedOld();
        var outside = Path.Combine(Path.GetDirectoryName(folder)!, "keyfari-outside-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(outside + AtomicFiles.TemporarySuffix, "planted");
        try
        {
            File.WriteAllText(Journal, $$"""
                {"version":1,"state":"commit","files":[{"name":"../{{Path.GetFileName(outside)}}","sha256":"{{new string('0', 64)}}"}]}
                """);

            Recover();

            Assert.False(File.Exists(outside));
            Assert.False(File.Exists(Journal));
            Assert.Single(errors);
        }
        finally
        {
            File.Delete(outside + AtomicFiles.TemporarySuffix);
        }
    }

    [Fact]
    public void AnUnreadableJournalLeavesTheFilesAsTheyAre()
    {
        SeedOld();
        File.WriteAllText(Journal, "{ not json");
        File.WriteAllText(Settings + AtomicFiles.TemporarySuffix, "half");

        Recover();

        Assert.Equal("old settings", File.ReadAllText(Settings));
        AssertNoLeftovers();
    }

    [Fact]
    public void FilesInDifferentFoldersCannotBeWrittenTogether()
    {
        var other = Path.Combine(folder, "nested", "labels.json");

        Assert.Throws<ArgumentException>(() => AtomicFiles.WriteAll([(Settings, "a"), (other, "b")], Log));
    }

    [Fact]
    public void OneFileNeedsNoJournal()
    {
        var written = new List<string>();
        AtomicFiles.BeforeStep = (_, _) => written.AddRange(Names());

        Assert.True(AtomicFiles.WriteAll([(Settings, "only")], Log));

        Assert.DoesNotContain(AtomicFiles.JournalFile, written);
        Assert.Equal("only", File.ReadAllText(Settings));
    }
}
