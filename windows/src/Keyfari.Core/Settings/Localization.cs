// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace Keyfari.Core;

/// <summary>The interface language chosen in the settings.</summary>
public enum AppLanguage
{
    /// <summary>Follow the language order of the system.</summary>
    System,
    English,
    Chinese,
    Japanese,
}

/// <summary>A language the interface is translated into.</summary>
public enum Language
{
    English,
    Chinese,
    Japanese,
}

public static class Languages
{
    /// <summary>The language to show, given the user's preferred languages, most preferred first.</summary>
    public static Language Resolved(this AppLanguage language, IEnumerable<string> preferredLanguages)
    {
        switch (language)
        {
            case AppLanguage.English: return Language.English;
            case AppLanguage.Chinese: return Language.Chinese;
            case AppLanguage.Japanese: return Language.Japanese;
        }
        foreach (var identifier in preferredLanguages)
        {
            var code = identifier.ToLowerInvariant();
            if (code.StartsWith("zh", StringComparison.Ordinal)) return Language.Chinese;
            if (code.StartsWith("ja", StringComparison.Ordinal)) return Language.Japanese;
            if (code.StartsWith("en", StringComparison.Ordinal)) return Language.English;
        }
        return Language.English;
    }

    /// <summary>The language's own name for itself.</summary>
    public static string NativeName(this Language language) => language switch
    {
        Language.Chinese => "中文",
        Language.Japanese => "日本語",
        _ => "English",
    };
}

/// <summary>
/// Looks up interface text. The English text is the key, so a missing entry falls back to English.
/// Every key must be used somewhere in the Windows sources; <c>windows/scripts/check.ps1</c> checks it.
/// </summary>
public static partial class Localizer
{
    public static string Text(string english, Language language)
    {
        if (language == Language.English || !Table.TryGetValue(english, out var entry)) return english;
        return language == Language.Chinese ? entry.Chinese : entry.Japanese;
    }

    /// <summary>Translates a composite format string, such as "{0} clicks", and fills in its arguments.</summary>
    public static string Text(string english, Language language, params object[] arguments) =>
        string.Format(CultureInfo.CurrentCulture, Text(english, language), arguments);

    internal readonly record struct Entry(string Chinese, string Japanese);

    /// <summary>
    /// The translations, from <c>Localization.Table.cs</c> (the application) and <c>Localization.Modes.cs</c> (the modes).
    /// A key in both keeps the application's entry.
    /// </summary>
    // Built on first use: the order in which static fields of different partial files initialize is not defined.
    internal static IReadOnlyDictionary<string, Entry> Table => LazyTable.Value;

    private static readonly Lazy<IReadOnlyDictionary<string, Entry>> LazyTable = new(() => Merge(ModeEntries(), AppEntries()));

    /// <summary>Joins the two tables. A key in both keeps the application's entry.</summary>
    internal static IReadOnlyDictionary<string, Entry> Merge(
        IEnumerable<KeyValuePair<string, Entry>> modes,
        IEnumerable<KeyValuePair<string, Entry>> app) =>
        modes.Concat(app).GroupBy(pair => pair.Key).ToDictionary(group => group.Key, group => group.Last().Value);
}
