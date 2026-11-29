// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

// The macOS tests of Mission Control labels and of the liquid glass theme are not ported:
// Windows has neither. Its virtual desktop shortcuts take the place of the Space shortcuts.
public class SettingsTests
{
    /// <summary>Writes the settings to JSON text and reads them back, as saving and loading them does.</summary>
    private static Settings RoundTrip(Settings settings) => SettingsJson.Read(SettingsJson.Write(settings).ToJsonString());

    [Fact]
    public void DefaultsAreValid() => Assert.Equal(new Settings(), new Settings().Validated());

    [Fact]
    public void OutOfRangeValuesFallBack()
    {
        var settings = new Settings { HintAlphabet = "abc", HintFontSize = 200, ScrollSpeed = 0, DashMultiplier = 50 };
        Assert.Equal(new Settings(), settings.Validated());
    }

    [Fact]
    public void NotANumberFallsBack()
    {
        var settings = new Settings { HintFontSize = double.NaN, HintCornerRadius = double.NaN, ScrollIdleTimeout = double.NaN, DashMultiplier = double.NaN };
        Assert.Equal(new Settings(), settings.Validated());
    }

    [Fact]
    public void AlphabetIsLowercasedAndMustBeLetters()
    {
        var settings = new Settings { HintAlphabet = "ASDFGHJ" };
        Assert.Equal("asdfghj", settings.Validated().HintAlphabet);
        settings = settings with { HintAlphabet = "asdf123" };
        Assert.Equal(HintLabelGenerator.DefaultAlphabet, settings.Validated().HintAlphabet);
    }

    [Fact]
    public void IgnoredAppsAreTrimmedAndDeduplicated()
    {
        var settings = new Settings { IgnoredApps = [" code.exe ", "", "code.exe", "explorer.exe"] };
        Assert.Equal(["code.exe", "explorer.exe"], settings.Validated().IgnoredApps);
    }

    [Fact]
    public void ShortcutsMustBeDistinctAndModified()
    {
        var settings = new Settings();
        settings = settings with { ScrollShortcut = settings.HintShortcut };
        Assert.Equal(new Settings().ScrollShortcut, settings.Validated().ScrollShortcut);

        settings = new Settings { HintShortcut = new Shortcut(KeyCode.Space, Modifiers.Shift) };
        Assert.Equal(new Settings().HintShortcut, settings.Validated().HintShortcut);

        var custom = new Shortcut(KeyCode.Of('f')!.Value, Modifiers.Control);
        settings = new Settings { HintShortcut = custom };
        Assert.Equal(custom, settings.Validated().HintShortcut);
    }

    [Fact]
    public void DesktopShortcutsAreOffByDefaultAndSurviveSaving()
    {
        var settings = new Settings();
        Assert.Null(settings.PreviousDesktopShortcut);
        Assert.Null(settings.NextDesktopShortcut);

        var shortcut = new Shortcut(KeyCode.Right, Modifiers.Control | Modifiers.Win);
        settings = settings with { NextDesktopShortcut = shortcut };
        var decoded = RoundTrip(settings);
        Assert.Equal(shortcut, decoded.NextDesktopShortcut);
        Assert.Null(decoded.PreviousDesktopShortcut);
        Assert.Equal(decoded, decoded.Validated());
    }

    [Fact]
    public void ADesktopShortcutThatIsUnusableOrTakenIsSwitchedOff()
    {
        var settings = new Settings();
        settings = settings with
        {
            PreviousDesktopShortcut = new Shortcut(KeyCode.Left, Modifiers.Shift),
            NextDesktopShortcut = settings.HintShortcut,
        };
        Assert.Null(settings.Validated().PreviousDesktopShortcut);
        Assert.Null(settings.Validated().NextDesktopShortcut);
        Assert.Equal(new Settings().HintShortcut, settings.Validated().HintShortcut);

        // The first of two equal shortcuts keeps it.
        var shared = new Shortcut(KeyCode.Left, Modifiers.Control | Modifiers.Win);
        settings = settings with { PreviousDesktopShortcut = shared, NextDesktopShortcut = shared };
        Assert.Equal(shared, settings.Validated().PreviousDesktopShortcut);
        Assert.Null(settings.Validated().NextDesktopShortcut);
    }

    [Fact]
    public void TheRepeatClickShortcutIsOffByDefaultAndGivesWayToTheDesktopShortcuts()
    {
        Assert.Null(new Settings().RepeatClickShortcut);
        var shortcut = new Shortcut(KeyCode.Of('r')!.Value, Modifiers.Alt);
        var settings = new Settings { RepeatClickShortcut = shortcut };
        Assert.Equal(shortcut, RoundTrip(settings).RepeatClickShortcut);
        Assert.Equal(shortcut, settings.Validated().RepeatClickShortcut);
        settings = settings with { NextDesktopShortcut = shortcut };
        Assert.Null(settings.Validated().RepeatClickShortcut);
    }

    [Fact]
    public void UsageStatisticsAreOnUnlessSwitchedOff()
    {
        Assert.True(new Settings().UsageStatisticsEnabled);
        // The key the opt-in setting used before is not read, so an earlier build's "off" does not carry over.
        Assert.True(SettingsJson.Read("""{"statisticsEnabled": false}""").UsageStatisticsEnabled);
        Assert.False(RoundTrip(new Settings { UsageStatisticsEnabled = false }).UsageStatisticsEnabled);
    }

    [Fact]
    public void AllVisibleWindowsAreLabelledUnlessSwitchedOff()
    {
        Assert.True(new Settings().HintAllWindows);
        Assert.False(RoundTrip(new Settings { HintAllWindows = false }).HintAllWindows);
    }

    [Fact]
    public void UpdatesAreCheckedUnlessSwitchedOff()
    {
        Assert.True(new Settings().UpdateCheckEnabled);
        Assert.False(RoundTrip(new Settings { UpdateCheckEnabled = false }).UpdateCheckEnabled);
    }

    [Fact]
    public void TheWelcomeGuideIsForAFirstLaunchOnly()
    {
        Assert.True(FirstLaunch.ShouldWelcome(hasSeenWelcome: false, hasStoredSettings: false));
        Assert.False(FirstLaunch.ShouldWelcome(hasSeenWelcome: true, hasStoredSettings: false));
        // Someone who used the app before the guide existed.
        Assert.False(FirstLaunch.ShouldWelcome(hasSeenWelcome: false, hasStoredSettings: true));
    }

    [Fact]
    public void ScrollModeOptionsKeepTheirDefaultsAndBounds()
    {
        var settings = new Settings();
        Assert.False(settings.ArrowKeysScroll);
        Assert.True(settings.ShowScrollAreaNumbers);
        Assert.Equal(0, settings.ScrollIdleTimeout);

        settings = settings with { ArrowKeysScroll = true, ShowScrollAreaNumbers = false, ScrollIdleTimeout = 5 };
        var decoded = RoundTrip(settings).Validated();
        Assert.True(decoded.ArrowKeysScroll);
        Assert.False(decoded.ShowScrollAreaNumbers);
        Assert.Equal(5, decoded.ScrollIdleTimeout);

        settings = settings with { ScrollIdleTimeout = -3 };
        Assert.Equal(0, settings.Validated().ScrollIdleTimeout);
    }

    [Fact]
    public void ScrollKeysAreLowercasedOrBothFallBack()
    {
        var settings = new Settings { ScrollKeys = "DHTN", HalfPageKeys = "EU" };
        Assert.Equal("dhtn", settings.Validated().ScrollKeys);
        Assert.Equal("eu", settings.Validated().HalfPageKeys);
        settings = settings with { HalfPageKeys = "eg" };
        Assert.Equal(ScrollKeys.StandardScroll, settings.Validated().ScrollKeys);
        Assert.Equal(ScrollKeys.StandardHalfPage, settings.Validated().HalfPageKeys);
    }

    [Fact]
    public void AnApplicationOverridesOnlyWhatItNames()
    {
        var settings = new Settings
        {
            AppOverrides = new Dictionary<string, AppOverride> { ["firefox.exe"] = new(CompatibilityMode: true) },
        };

        var firefox = settings.ResolvedFor("firefox.exe");
        Assert.True(firefox.CompatibilityMode);
        // Everything else is the general setting.
        Assert.Equal(settings.HintAlphabet, firefox.HintAlphabet);

        Assert.Equal(settings, settings.ResolvedFor("msedge.exe"));
        Assert.Equal(settings, settings.ResolvedFor(null));
    }

    [Fact]
    public void OverridesThatChangeNothingAreNotKept()
    {
        var settings = new Settings
        {
            AppOverrides = new Dictionary<string, AppOverride>
            {
                ["a"] = new(),
                ["  "] = new(CompatibilityMode: true),
                ["b"] = new(CompatibilityMode: false),
            },
        };
        Assert.False(settings.CompatibilityMode);
        var expected = new Dictionary<string, AppOverride> { ["b"] = new(CompatibilityMode: false) };
        Assert.Equal(expected, settings.Validated().AppOverrides);
        Assert.Equal(expected, RoundTrip(settings.Validated()).AppOverrides);
    }

    [Fact]
    public void DetectionChoicesSavedByEarlierVersionsAreIgnored()
    {
        // The macOS version had text and icon detection settings up to 0.5.0, globally and per
        // application. A document that still carries them reads without them.
        const string json = """
            {"visionMode": "off", "iconDetection": false, "hintTaskbar": false,
             "appOverrides": {"wechat.exe": {"visionMode": "always", "iconDetection": true},
                              "firefox.exe": {"visionMode": "off", "compatibilityMode": true}}}
            """;
        var decoded = SettingsJson.Read(json).Validated();
        Assert.False(decoded.HintTaskbar);
        Assert.Equal(new Dictionary<string, AppOverride> { ["firefox.exe"] = new(CompatibilityMode: true) }, decoded.AppOverrides);
    }

    [Fact]
    public void ShortcutDisplayAndMatching()
    {
        var shortcut = new Shortcut(KeyCode.Space, Modifiers.Control | Modifiers.Shift);
        Assert.Equal("Ctrl+Shift+Space", shortcut.DisplayString);
        Assert.Equal("Ctrl+Alt+F", new Shortcut(KeyCode.Of('f')!.Value, Modifiers.Control | Modifiers.Alt).DisplayString);
        Assert.True(shortcut.Matches(new KeyStroke(KeyCode.Space, Modifiers.Control | Modifiers.Shift)));
        Assert.False(shortcut.Matches(new KeyStroke(KeyCode.Space, Modifiers.Control)));
    }

    [Fact]
    public void ShortcutsAreWrittenTheWindowsWay()
    {
        // The defaults are the macOS ones with Ctrl in place of Command.
        Assert.Equal("Ctrl+Shift+Space", Settings.DefaultHintShortcut.DisplayString);
        Assert.Equal("Ctrl+Shift+/", Settings.DefaultSearchShortcut.DisplayString);
        Assert.Equal("Ctrl+Shift+J", Settings.DefaultScrollShortcut.DisplayString);
        // Modifiers come in the order Windows writes them, whatever order they were pressed in.
        var all = new Shortcut(KeyCode.Up, Modifiers.Shift | Modifiers.Alt | Modifiers.Control | Modifiers.Win);
        Assert.Equal("Win+Ctrl+Alt+Shift+↑", all.DisplayString);
    }

    [Fact]
    public void DecodingAnOlderDocumentKeepsDefaultsForMissingFields()
    {
        var settings = SettingsJson.Read("""{"scrollSpeed": 35}""");
        Assert.Equal(35, settings.ScrollSpeed);
        Assert.Equal(HintLabelGenerator.DefaultAlphabet, settings.HintAlphabet);
    }
}
