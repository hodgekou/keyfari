// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

// The macOS report names the Accessibility and Screen Recording permissions. Windows asks for
// neither, so the report says whether text recognition is available instead.
public class DiagnosticsTests
{
    private static Diagnostics Make(Settings? settings = null, bool hasTextRecognition = true) =>
        new("0.1.0", "10.0.26100", "x64", [new Size(2560, 1440), new Size(1920, 1080)],
            hasTextRecognition, InstallsUpdates: true, settings ?? new Settings());

    [Fact]
    public void UnchangedSettingsAreReportedAsNone()
    {
        Assert.Empty(Diagnostics.ChangedSettings(new Settings()));
        Assert.Contains("Settings changed from their defaults: none", Make().Report);
    }

    [Fact]
    public void NamesTheChangedSettings()
    {
        var settings = new Settings
        {
            ChainClicks = true,
            ScrollSpeed = 40,
            NextDesktopShortcut = new Shortcut(KeyCode.Right, Modifiers.Control | Modifiers.Win),
        };
        Assert.Equal(["chainClicks", "nextDesktopShortcut", "scrollSpeed"], Diagnostics.ChangedSettings(settings));
    }

    [Fact]
    public void SaysWhatABugReportNeeds()
    {
        var report = Make().Report;
        Assert.Contains("Keyfari 0.1.0", report);
        Assert.Contains("Windows 10.0.26100, x64", report);
        Assert.Contains("Displays: 2 (2560×1440, 1920×1080)", report);
        Assert.Contains("Text recognition: available", report);
        Assert.Contains("Installs updates: yes", report);
        Assert.Contains("Language: system", report);
        Assert.Contains("Text recognition: not available", Make(hasTextRecognition: false).Report);
    }

    [Fact]
    public void LeavesOutWhatTheSettingsHold()
    {
        var settings = new Settings { IgnoredApps = ["private-app.exe"], HintAlphabet = "qwertyu" };
        var report = Make(settings).Report;
        Assert.Contains("hintAlphabet", report);
        Assert.Contains("ignoredApps", report);
        Assert.DoesNotContain("private-app.exe", report);
        Assert.DoesNotContain("qwertyu", report);
    }
}
