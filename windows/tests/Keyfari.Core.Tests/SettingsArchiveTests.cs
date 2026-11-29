// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Nodes;

namespace Keyfari.Core.Tests;

public class SettingsArchiveTests
{
    private static readonly DateTimeOffset Moment = new(2026, 11, 29, 10, 30, 0, TimeSpan.FromHours(8));

    private static StableLabelEntry Entry(string label, string title = "Save", string appId = "example.exe") =>
        new(appId, $"Button|{title.ToLowerInvariant()}", label, title, IsCustom: true, Moment, UseCount: 3);

    private static SettingsArchiveError ErrorOf(string text) =>
        Assert.Throws<SettingsArchiveException>(() => SettingsArchive.Read(text)).Error;

    [Fact]
    public void WhatIsWrittenIsReadBackTheSame()
    {
        var settings = new Settings
        {
            ChainClicks = true,
            ScrollKeys = "dhtn",
            HalfPageKeys = "eu",
            NextDesktopShortcut = new Shortcut(KeyCode.Right, Modifiers.Control | Modifiers.Win),
        };
        var archive = new SettingsArchive(settings, [Entry("JK"), Entry("S", title: "Open")]);

        var text = archive.Encoded();
        var read = SettingsArchive.Read(text);
        Assert.Equal(archive, read);
        Assert.Equal(archive.StableLabels, read.StableLabels);
        // Readable by a person.
        Assert.Contains("\"chainClicks\": true", text);
        Assert.Contains("\n", text);
    }

    [Fact]
    public void OutOfRangeSettingsComeBackAsDefaults()
    {
        var settings = new Settings { ScrollSpeed = 9000, HintAlphabet = "ab" };
        var read = SettingsArchive.Read(new SettingsArchive(settings, []).Encoded());
        Assert.Equal(new Settings(), read.Settings);
    }

    [Fact]
    public void LabelsThisAppCouldNotHaveWrittenAreDropped()
    {
        StableLabelEntry[] labels =
        [
            Entry("JK"),
            Entry("jk", title: "Lowercase"),
            Entry("J1", title: "Digit"),
            Entry("", title: "Empty"),
            Entry("TOOLONGG", title: "Long"),
            Entry("S", title: "No application", appId: ""),
            Entry("D"), // The same element as the first.
            Entry("F", title: new string('x', 201)),
        ];
        var read = SettingsArchive.Read(new SettingsArchive(new Settings(), labels).Encoded());
        Assert.Equal(["JK"], read.StableLabels.Select(entry => entry.Label));
    }

    [Fact]
    public void RefusesWhatIsNotASettingsFile()
    {
        Assert.Equal(SettingsArchiveError.Unreadable, ErrorOf("hello"));
        Assert.Equal(SettingsArchiveError.Unreadable, ErrorOf("[]"));
        Assert.Equal(SettingsArchiveError.Unreadable, ErrorOf("""{"settings":{}}"""));
        Assert.Equal(SettingsArchiveError.Unreadable, ErrorOf("""{"windowsFormat":0,"settings":{},"stableLabels":[]}"""));
        Assert.Equal(SettingsArchiveError.Unreadable, ErrorOf("""{"windowsFormat":"1","settings":{},"stableLabels":[]}"""));
        Assert.Equal(SettingsArchiveError.Unreadable, ErrorOf("""{"windowsFormat":1,"settings":[],"stableLabels":[]}"""));
        Assert.Equal(SettingsArchiveError.Unreadable, ErrorOf("""{"windowsFormat":1,"settings":{}}"""));
        var newer = Assert.Throws<SettingsArchiveException>(() =>
            SettingsArchive.Read("""{"windowsFormat":7,"settings":{},"stableLabels":[]}"""));
        Assert.Equal(SettingsArchiveError.NewerFormat, newer.Error);
        Assert.Equal(7, newer.Format);
        Assert.Equal(SettingsArchiveError.TooLarge, ErrorOf(new string(' ', SettingsArchive.MaximumSize + 1)));
    }

    [Fact]
    public void AFileFromTheMacVersionIsRecognised()
    {
        // What the macOS version exports: its key codes and bundle identifiers mean nothing here.
        const string mac = """
            {"format": 1,
             "settings": {"hintShortcut": {"keyCode": 49, "modifiers": 1179648}, "scrollSpeed": 35},
             "stableLabels": [{"bundleID": "com.apple.Safari", "fingerprint": "AXButton|save", "label": "S",
                               "title": "Save", "isCustom": false, "lastUsed": "2026-11-01T00:00:00Z", "useCount": 2}]}
            """;
        Assert.Equal(SettingsArchiveError.FromMac, ErrorOf(mac));
        // Whatever its format number.
        Assert.Equal(SettingsArchiveError.FromMac, ErrorOf("""{"format":7,"settings":{},"stableLabels":[]}"""));
    }

    [Fact]
    public void TheFileHasNoKeyTheMacVersionReads()
    {
        // The macOS version imports any file with a "format" key, so the Windows file must not have one.
        var root = JsonNode.Parse(new SettingsArchive(new Settings(), [Entry("S")]).Encoded())!.AsObject();
        Assert.False(root.ContainsKey("format"));
        Assert.Equal(SettingsArchive.CurrentFormat, root["windowsFormat"]?.GetValue<int>());
        Assert.Equal(["windowsFormat", "settings", "stableLabels"], root.Select(pair => pair.Key));
    }

    [Fact]
    public void AFileWithOnlySomeSettingsKeepsDefaultsForTheRest()
    {
        var read = SettingsArchive.Read("""{"windowsFormat":1,"settings":{"scrollSpeed":35},"stableLabels":[]}""");
        Assert.Equal(35, read.Settings.ScrollSpeed);
        Assert.Equal(new Settings().HintShortcut, read.Settings.HintShortcut);
    }

    [Fact]
    public void AnEntryStoredBeforeUsesWereCountedWasUsedOnce()
    {
        const string text = """
            {"windowsFormat": 1, "settings": {},
             "stableLabels": [{"appId": "a.exe", "fingerprint": "Button|save", "label": "S", "title": "Save",
                               "isCustom": false, "lastUsed": "2026-11-01T08:00:00+08:00"}]}
            """;
        var read = SettingsArchive.Read(text);
        var entry = Assert.Single(read.StableLabels);
        Assert.Equal(1, entry.UseCount);
        Assert.Equal(new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), entry.LastUsed);
        Assert.Equal(read.StableLabels, SettingsArchive.Read(read.Encoded()).StableLabels);
    }

    [Fact]
    public void AnEntryMissingAFieldOrOfTheWrongTypeIsDropped()
    {
        const string text = """
            {"windowsFormat": 1, "settings": {},
             "stableLabels": [
               {"appId": "a.exe", "fingerprint": "Button|save", "label": "S", "title": "Save", "isCustom": false, "lastUsed": "2026-11-01T00:00:00Z"},
               {"appId": "a.exe", "fingerprint": "Button|open", "label": "D", "title": "Open", "isCustom": false},
               {"appId": "a.exe", "fingerprint": "Button|copy", "label": "F", "title": "Copy", "isCustom": "no", "lastUsed": "2026-11-01T00:00:00Z"},
               {"appId": "a.exe", "fingerprint": "Button|cut", "label": "J", "title": "Cut", "isCustom": false, "lastUsed": "yesterday"},
               {"appId": 5, "fingerprint": "Button|paste", "label": "K", "title": "Paste", "isCustom": false, "lastUsed": "2026-11-01T00:00:00Z"},
               {"appId": "a.exe", "fingerprint": "Button|undo", "label": "L", "title": "Undo", "isCustom": false, "lastUsed": "2026-11-01T00:00:00Z", "useCount": "many"},
               {"appId": "a.exe", "fingerprint": "Button|redo", "label": "E", "title": "Redo", "isCustom": false, "lastUsed": "2026-11-01T00:00:00Z", "useCount": -1},
               "not an entry"]}
            """;
        Assert.Equal(["S"], SettingsArchive.Read(text).StableLabels.Select(entry => entry.Label));
    }
}
