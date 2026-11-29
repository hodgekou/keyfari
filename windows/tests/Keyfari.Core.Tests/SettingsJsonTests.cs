// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Nodes;

namespace Keyfari.Core.Tests;

/// <summary>Reading settings goes field by field, so one damaged field does not cost the others.</summary>
public class SettingsJsonTests
{
    [Fact]
    public void EveryFieldSurvivesWritingAndReading()
    {
        var settings = new Settings
        {
            HintAlphabet = "qwertyu",
            HintFontSize = 14.5,
            HintTheme = HintTheme.Dark,
            HintCornerRadius = 2,
            HintShortcut = new Shortcut(KeyCode.Of('h')!.Value, Modifiers.Control | Modifiers.Alt),
            SearchShortcut = new Shortcut(KeyCode.Slash, Modifiers.Win),
            ScrollShortcut = new Shortcut(KeyCode.Of('k')!.Value, Modifiers.Control | Modifiers.Shift),
            PreviousDesktopShortcut = new Shortcut(KeyCode.Left, Modifiers.Control | Modifiers.Win),
            NextDesktopShortcut = new Shortcut(KeyCode.Right, Modifiers.Control | Modifiers.Win),
            RepeatClickShortcut = new Shortcut(KeyCode.Of('r')!.Value, Modifiers.Alt),
            ChainClicks = true,
            HintAllWindows = false,
            HintTaskbar = false,
            StableLabels = false,
            Language = AppLanguage.Chinese,
            CompatibilityMode = true,
            AppOverrides = new Dictionary<string, AppOverride> { ["code.exe"] = new(CompatibilityMode: false) },
            UsageStatisticsEnabled = false,
            SuccessSoundEnabled = true,
            WarningSoundEnabled = true,
            ScrollKeys = "dhtn",
            HalfPageKeys = "eu",
            ArrowKeysScroll = true,
            ShowScrollAreaNumbers = false,
            ScrollIdleTimeout = 7,
            ScrollSpeed = 42,
            DashMultiplier = 1.5,
            ReverseHorizontal = true,
            ReverseVertical = true,
            IgnoredApps = ["keepass.exe", "Microsoft.WindowsTerminal_8wekyb3d8bbwe"],
            LaunchAtLogin = true,
            ShowTrayIcon = false,
            UpdateCheckEnabled = false,
        };
        // Every field differs from its default, so a field that is lost shows up below.
        Assert.Equal(SettingsJson.Write(new Settings()).Count, Diagnostics.ChangedSettings(settings).Count);

        Assert.Equal(settings, SettingsJson.Read(SettingsJson.Write(settings).ToJsonString()));
        // Read straight from the written object as well, without going through text.
        Assert.Equal(settings, SettingsJson.Read(SettingsJson.Write(settings)));
        Assert.Equal(settings, settings.Validated());
    }

    [Fact]
    public void KeysAreCamelCaseAndEnumsAreNames()
    {
        var json = SettingsJson.Write(new Settings { HintTheme = HintTheme.Light, Language = AppLanguage.Japanese });
        Assert.Equal("light", json["hintTheme"]?.GetValue<string>());
        Assert.Equal("japanese", json["language"]?.GetValue<string>());
        Assert.True(json.ContainsKey("showTrayIcon"));
        Assert.True(json.ContainsKey("ignoredApps"));
        // A shortcut that is off is written as null.
        Assert.Null(json["repeatClickShortcut"]);
        Assert.True(json.ContainsKey("repeatClickShortcut"));
    }

    [Fact]
    public void AFieldOfTheWrongTypeFallsBackAlone()
    {
        const string text = """
            {"hintAlphabet": 7, "hintFontSize": "big", "chainClicks": "yes", "scrollSpeed": 35.5,
             "dashMultiplier": 2, "hintAllWindows": false, "ignoredApps": "code.exe",
             "appOverrides": [1, 2], "scrollKeys": null, "hintTaskbar": {"value": false}}
            """;
        var settings = SettingsJson.Read(text);
        var fallback = new Settings();
        Assert.Equal(fallback.HintAlphabet, settings.HintAlphabet);
        Assert.Equal(fallback.HintFontSize, settings.HintFontSize);
        Assert.Equal(fallback.ChainClicks, settings.ChainClicks);
        Assert.Equal(fallback.ScrollSpeed, settings.ScrollSpeed);
        Assert.Equal(fallback.IgnoredApps, settings.IgnoredApps);
        Assert.Empty(settings.AppOverrides);
        Assert.Equal(fallback.ScrollKeys, settings.ScrollKeys);
        Assert.Equal(fallback.HintTaskbar, settings.HintTaskbar);
        // The fields that are fine keep their values; a whole number reads as a fraction.
        Assert.Equal(2, settings.DashMultiplier);
        Assert.False(settings.HintAllWindows);
    }

    [Fact]
    public void AnUnknownNameFallsBack()
    {
        // The macOS version has a liquid glass theme, which Windows does not.
        var settings = SettingsJson.Read("""{"hintTheme": "liquidGlass", "language": "klingon"}""");
        Assert.Equal(HintTheme.Vivid, settings.HintTheme);
        Assert.Equal(AppLanguage.System, settings.Language);
        // Names are matched exactly.
        Assert.Equal(HintTheme.Vivid, SettingsJson.Read("""{"hintTheme": "Dark"}""").HintTheme);
        Assert.Equal(HintTheme.Dark, SettingsJson.Read("""{"hintTheme": "dark"}""").HintTheme);
    }

    [Fact]
    public void ABrokenShortcutFallsBack()
    {
        const string text = """
            {"hintShortcut": {"keyCode": 0, "modifiers": 4},
             "searchShortcut": {"keyCode": 53, "modifiers": 99},
             "scrollShortcut": {"keyCode": "J", "modifiers": 4},
             "nextDesktopShortcut": {"keyCode": 57421},
             "repeatClickShortcut": {"keyCode": 70000, "modifiers": 4},
             "previousDesktopShortcut": {"keyCode": 57419, "modifiers": 10}}
            """;
        var settings = SettingsJson.Read(text);
        Assert.Equal(Settings.DefaultHintShortcut, settings.HintShortcut);
        Assert.Equal(Settings.DefaultSearchShortcut, settings.SearchShortcut);
        Assert.Equal(Settings.DefaultScrollShortcut, settings.ScrollShortcut);
        Assert.Null(settings.NextDesktopShortcut);
        Assert.Null(settings.RepeatClickShortcut);
        // Ctrl and Win on the left arrow is fine.
        Assert.Equal(new Shortcut(KeyCode.Left, Modifiers.Control | Modifiers.Win), settings.PreviousDesktopShortcut);
    }

    [Fact]
    public void IgnoredAppsSkipWhatIsNotText()
    {
        var settings = SettingsJson.Read("""{"ignoredApps": ["code.exe", 3, null, {"a": 1}, "explorer.exe"]}""");
        Assert.Equal(["code.exe", "explorer.exe"], settings.IgnoredApps);
    }

    [Fact]
    public void AnOverrideThatIsNotAnObjectIsSkipped()
    {
        var settings = SettingsJson.Read("""{"appOverrides": {"a.exe": true, "b.exe": {"compatibilityMode": "on"}, "c.exe": {"compatibilityMode": true}}}""");
        Assert.Equal(["b.exe", "c.exe"], settings.AppOverrides.Keys.Order(StringComparer.Ordinal));
        Assert.Null(settings.AppOverrides["b.exe"].CompatibilityMode);
        Assert.True(settings.AppOverrides["c.exe"].CompatibilityMode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    [InlineData("\"settings\"")]
    [InlineData("null")]
    [InlineData("{\"scrollSpeed\": ")]
    public void TextThatIsNotAnObjectGivesTheDefaults(string text) => Assert.Equal(new Settings(), SettingsJson.Read(text));

    [Fact]
    public void EqualSettingsHaveEqualHashCodes()
    {
        var one = new Settings { IgnoredApps = ["a.exe"] };
        var other = new Settings { IgnoredApps = new List<string> { "a.exe" } };
        Assert.Equal(one, other);
        Assert.Equal(one.GetHashCode(), other.GetHashCode());
        Assert.NotEqual(one, new Settings { IgnoredApps = ["b.exe"] });
    }

    [Fact]
    public void TheWrittenObjectIsNotShared()
    {
        // Each call builds a new tree, so one caller cannot change what another reads.
        var first = SettingsJson.Write(new Settings());
        first["scrollSpeed"] = JsonValue.Create(99);
        Assert.Equal(20, SettingsJson.Write(new Settings())["scrollSpeed"]?.GetValue<int>());
    }

    private static JsonObject WithModeShortcuts(Shortcut hint, Shortcut search, Shortcut scroll)
    {
        var json = SettingsJson.Write(new Settings());
        json["hintShortcut"] = SettingsJson.Write(new Settings { HintShortcut = hint })["hintShortcut"]!.DeepClone();
        json["searchShortcut"] = SettingsJson.Write(new Settings { SearchShortcut = search })["searchShortcut"]!.DeepClone();
        json["scrollShortcut"] = SettingsJson.Write(new Settings { ScrollShortcut = scroll })["scrollShortcut"]!.DeepClone();
        return json;
    }

    [Fact]
    public void TheDefaultsOfTheFirstPreviewMoveToTodaysDefaults()
    {
        var json = WithModeShortcuts(
            new Shortcut(KeyCode.Semicolon, Modifiers.Alt), new Shortcut(KeyCode.Slash, Modifiers.Alt), new Shortcut(KeyCode.J, Modifiers.Alt));

        var settings = SettingsJson.Read(json);

        Assert.Equal(Settings.DefaultHintShortcut, settings.HintShortcut);
        Assert.Equal(Settings.DefaultSearchShortcut, settings.SearchShortcut);
        Assert.Equal(Settings.DefaultScrollShortcut, settings.ScrollShortcut);
    }

    [Fact]
    public void ShortcutsOfTheFirstPreviewAreKeptOnceOneWasChanged()
    {
        var hint = new Shortcut(KeyCode.Semicolon, Modifiers.Alt);
        var search = new Shortcut(KeyCode.Slash, Modifiers.Alt);
        var scroll = new Shortcut(KeyCode.J, Modifiers.Alt | Modifiers.Shift);

        var settings = SettingsJson.Read(WithModeShortcuts(hint, search, scroll));

        Assert.Equal(hint, settings.HintShortcut);
        Assert.Equal(search, settings.SearchShortcut);
        Assert.Equal(scroll, settings.ScrollShortcut);
    }
}
