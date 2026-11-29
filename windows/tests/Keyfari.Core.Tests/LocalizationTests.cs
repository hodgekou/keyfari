// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Text.RegularExpressions;

namespace Keyfari.Core.Tests;

public partial class LocalizationTests
{
    [Fact]
    public void ExplicitChoiceIgnoresTheSystem()
    {
        Assert.Equal(Language.Japanese, AppLanguage.Japanese.Resolved(["zh-Hans-CN"]));
        Assert.Equal(Language.English, AppLanguage.English.Resolved(["ja-JP"]));
        Assert.Equal(Language.Chinese, AppLanguage.Chinese.Resolved([]));
    }

    [Fact]
    public void SystemFollowsTheFirstSupportedPreference()
    {
        Assert.Equal(Language.Chinese, AppLanguage.System.Resolved(["zh-Hans-CN", "en-US"]));
        Assert.Equal(Language.Chinese, AppLanguage.System.Resolved(["zh-Hant-TW"]));
        Assert.Equal(Language.Chinese, AppLanguage.System.Resolved(["zh-CN"]));
        Assert.Equal(Language.Japanese, AppLanguage.System.Resolved(["ja-JP", "en-US"]));
        Assert.Equal(Language.English, AppLanguage.System.Resolved(["en-GB"]));
        // An unsupported first choice is skipped in favour of the next one.
        Assert.Equal(Language.Japanese, AppLanguage.System.Resolved(["fr-FR", "ja-JP"]));
        Assert.Equal(Language.English, AppLanguage.System.Resolved(["fr-FR"]));
        Assert.Equal(Language.English, AppLanguage.System.Resolved([]));
    }

    [Fact]
    public void EachLanguageNamesItself()
    {
        Assert.Equal("English", Language.English.NativeName());
        Assert.Equal("中文", Language.Chinese.NativeName());
        Assert.Equal("日本語", Language.Japanese.NativeName());
    }

    [Fact]
    public void EnglishIsTheKeyAndTheFallback()
    {
        Assert.Equal("Keyfari Settings", Localizer.Text("Keyfari Settings", Language.English));
        Assert.Equal("Keyfari 设置", Localizer.Text("Keyfari Settings", Language.Chinese));
        Assert.Equal("Keyfari 設定", Localizer.Text("Keyfari Settings", Language.Japanese));
        Assert.Equal("No such string", Localizer.Text("No such string", Language.Chinese));
        Assert.Equal("No such string", Localizer.Text("No such string", Language.Japanese));
    }

    [Fact]
    public void TheApplicationAndTheModesTablesAreBothUsed()
    {
        // One text from each of the two files the table is built from.
        Assert.Equal("Keyfari 设置", Localizer.Text("Keyfari Settings", Language.Chinese));
        Assert.Equal("输入以搜索", Localizer.Text("Type to search", Language.Chinese));
    }

    [Fact]
    public void AKeyInBothTablesKeepsTheApplicationsEntry()
    {
        var modes = new Dictionary<string, Localizer.Entry> { ["Shared"] = new("模式", "モード"), ["Modes only"] = new("甲", "乙") };
        var app = new Dictionary<string, Localizer.Entry> { ["Shared"] = new("应用", "アプリ") };
        var table = Localizer.Merge(modes, app);
        Assert.Equal(new Localizer.Entry("应用", "アプリ"), table["Shared"]);
        Assert.Equal(new Localizer.Entry("甲", "乙"), table["Modes only"]);
        Assert.Equal(2, table.Count);
    }

    [Fact]
    public void FormatsArguments()
    {
        // Composite format strings, as .NET writes them. Without an entry the English text is filled in.
        Assert.Equal("3 matches", Localizer.Text("{0} matches", Language.English, 3));
        Assert.Equal("Ignore code.exe", Localizer.Text("Ignore {0}", Language.Chinese, "code.exe"));
        // Every translated format string takes the arguments of its English key.
        foreach (var (english, entry) in Localizer.Table)
        {
            var count = Placeholders(english).Select(index => int.Parse(index, CultureInfo.InvariantCulture) + 1).DefaultIfEmpty(0).Max();
            var arguments = Enumerable.Range(0, count).Select(index => (object)$"<{index}>").ToArray();
            foreach (var language in new[] { Language.Chinese, Language.Japanese })
            {
                var text = Localizer.Text(english, language, arguments);
                foreach (var argument in arguments) Assert.Contains((string)argument, text);
            }
        }
    }

    [Fact]
    public void EveryEntryIsTranslatedAndKeepsItsPlaceholders()
    {
        Assert.NotEmpty(Localizer.Table);
        foreach (var (english, entry) in Localizer.Table)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Chinese), $"{english} has no Chinese text");
            Assert.False(string.IsNullOrWhiteSpace(entry.Japanese), $"{english} has no Japanese text");
            Assert.True(Placeholders(entry.Chinese).SequenceEqual(Placeholders(english)), $"{english}: Chinese placeholders differ");
            Assert.True(Placeholders(entry.Japanese).SequenceEqual(Placeholders(english)), $"{english}: Japanese placeholders differ");
        }
    }

    [Fact]
    public void LanguageSettingSurvivesSaving()
    {
        Assert.Equal(AppLanguage.System, new Settings().Language);
        var saved = SettingsJson.Write(new Settings { Language = AppLanguage.Japanese }).ToJsonString();
        Assert.Equal(AppLanguage.Japanese, SettingsJson.Read(saved).Language);
    }

    /// <summary>The argument indices of a composite format string, sorted, with escaped braces skipped.</summary>
    private static List<string> Placeholders(string text) =>
        PlaceholderPattern().Matches(text.Replace("{{", "", StringComparison.Ordinal).Replace("}}", "", StringComparison.Ordinal))
            .Select(match => match.Groups[1].Value)
            .Order(StringComparer.Ordinal)
            .ToList();

    [GeneratedRegex(@"\{(\d+)[^}]*\}")]
    private static partial Regex PlaceholderPattern();
}
