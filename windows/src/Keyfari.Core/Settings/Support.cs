// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Text.Json.Nodes;

namespace Keyfari.Core;

/// <summary>How an application is named in the settings, the remembered labels and the statistics.</summary>
public static class AppIdentity
{
    /// <summary>
    /// The id of the application a process belongs to: the package family name for a packaged
    /// application, whose windows all belong to <c>ApplicationFrameHost.exe</c>, otherwise the
    /// lowercase file name of its executable. The full path is not used because installers such as
    /// Velopack and Squirrel keep the program in a folder named after its version.
    /// </summary>
    /// <returns>The id, or an empty string when there is nothing to name the process by.</returns>
    public static string Of(string? packageFamilyName, string? executablePath)
    {
        if (!string.IsNullOrWhiteSpace(packageFamilyName)) return packageFamilyName.Trim();
        if (string.IsNullOrWhiteSpace(executablePath)) return "";
        var name = executablePath.Replace('/', '\\');
        name = name[(name.LastIndexOf('\\') + 1)..];
        return name.Trim().ToLowerInvariant();
    }
}

/// <summary>Decides whether the welcome guide opens by itself.</summary>
public static class FirstLaunch
{
    /// <summary>
    /// The guide is for a first launch only. Someone who already has settings has used the
    /// app before the guide existed and does not need it sprung on them.
    /// </summary>
    public static bool ShouldWelcome(bool hasSeenWelcome, bool hasStoredSettings) => !hasSeenWelcome && !hasStoredSettings;
}

/// <summary>An estimate of the time the keyboard saved over reaching for the pointer.</summary>
public static class TimeSaved
{
    /// <summary>What one keyboard action is taken to save.</summary>
    public const int SecondsPerAction = 5;

    public readonly record struct Parts(int Hours, int Minutes, int Seconds);

    public static int SecondsFor(int actions) => Math.Max(actions, 0) * SecondsPerAction;

    /// <summary>Splits the estimate for <paramref name="actions"/> into hours, minutes and seconds.</summary>
    public static Parts PartsFor(int actions)
    {
        var total = SecondsFor(actions);
        return new Parts(total / 3600, total % 3600 / 60, total % 60);
    }
}

/// <summary>
/// What a bug report needs to know about the computer and the app, as plain text for the clipboard.
/// It names the settings that differ from their defaults but none of their contents: no
/// application names, no labels, no statistics.
/// </summary>
public sealed record Diagnostics(
    string AppVersion,
    string SystemVersion,
    string Architecture,
    IReadOnlyList<Size> Displays,
    bool HasTextRecognition,
    bool InstallsUpdates,
    Settings Settings)
{
    /// <summary>The names of the settings whose value is not the default, in alphabetical order.</summary>
    public static IReadOnlyList<string> ChangedSettings(Settings settings)
    {
        static Dictionary<string, string> Fields(Settings value) =>
            // Compared as text: the values themselves never leave this method.
            SettingsJson.Write(value).ToDictionary(pair => pair.Key, pair => pair.Value?.ToJsonString() ?? "null");
        var current = Fields(settings);
        var standard = Fields(new Settings());
        return current.Keys.Union(standard.Keys)
            .Where(key => current.GetValueOrDefault(key) != standard.GetValueOrDefault(key))
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToList();
    }

    public string Report
    {
        get
        {
            var changed = ChangedSettings(Settings);
            var screens = string.Join(", ", Displays.Select(size => $"{(int)size.Width}×{(int)size.Height}"));
            return string.Join("\n",
                $"Keyfari {AppVersion}",
                $"Windows {SystemVersion}, {Architecture}",
                $"Displays: {Displays.Count} ({screens})",
                $"Text recognition: {(HasTextRecognition ? "available" : "not available")}",
                $"Installs updates: {(InstallsUpdates ? "yes" : "no")}",
                $"Language: {SettingsJson.Name(Settings.Language)}",
                $"Settings changed from their defaults: {(changed.Count == 0 ? "none" : string.Join(", ", changed))}");
        }
    }
}

/// <summary>Aggregate counts of what the modes did: nothing about which element was clicked, or when in a day.</summary>
public sealed class UsageLedger
{
    private readonly Dictionary<string, int> clicksByDay = [];
    private readonly Dictionary<string, int> clicksByApp = [];
    /// <summary>Missing in data written before actions were counted; the clicks stand in for it then.</summary>
    private int? actions;

    /// <summary>Clicks per day, keyed <c>yyyy-MM-dd</c> in local time. A day with an entry was an active day.</summary>
    public IReadOnlyDictionary<string, int> ClicksByDay => clicksByDay;
    public IReadOnlyDictionary<string, int> ClicksByApp => clicksByApp;

    public int TotalClicks => clicksByDay.Values.Sum();

    /// <summary>How many times a mode did something for the user. A double click is one action.</summary>
    public int TotalActions => actions ?? TotalClicks;

    public int ActiveDays => clicksByDay.Count;

    /// <summary>Application ids with their clicks, most clicked first.</summary>
    public IReadOnlyList<(string AppId, int Clicks)> AppsByClicks =>
        clicksByApp.Select(pair => (pair.Key, pair.Value))
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Records the clicks an action sent, which are none when it only moved the pointer or opened
    /// something without a click.
    /// </summary>
    /// <param name="appId">The application clicked in.</param>
    /// <param name="clicks">How many click events were sent.</param>
    /// <param name="isNewAction">False for the second click of a double click that is sent later, which belongs to the action already counted.</param>
    /// <param name="day">The local date it happened on.</param>
    public void Record(string appId, int clicks, bool isNewAction, DateOnly day)
    {
        if (isNewAction)
        {
            actions = TotalActions + 1;
        }
        else if (actions is null)
        {
            // Pin the count down before the clicks grow, or they would stand in for one action more.
            actions = TotalClicks;
        }
        var key = DayKey(day);
        clicksByDay[key] = clicksByDay.GetValueOrDefault(key) + Math.Max(clicks, 0);
        if (appId.Length > 0 && clicks > 0) clicksByApp[appId] = clicksByApp.GetValueOrDefault(appId) + clicks;
    }

    /// <summary>
    /// The run of active days that ends today, or yesterday when today has nothing yet:
    /// a streak is not lost before the day is over.
    /// </summary>
    public int CurrentStreak(DateOnly today)
    {
        var day = clicksByDay.ContainsKey(DayKey(today)) ? today : today.AddDays(-1);
        var count = 0;
        while (clicksByDay.ContainsKey(DayKey(day)))
        {
            count++;
            day = day.AddDays(-1);
        }
        return count;
    }

    /// <summary>The longest run of consecutive active days.</summary>
    public int LongestStreak()
    {
        var days = clicksByDay.Keys.Select(ParseDayKey).OfType<DateOnly>().Order().ToList();
        var longest = 0;
        var current = 0;
        DateOnly? previous = null;
        foreach (var day in days)
        {
            current = previous is { } last && last.AddDays(1) == day ? current + 1 : 1;
            longest = Math.Max(longest, current);
            previous = day;
        }
        return longest;
    }

    /// <summary>
    /// The clicks of each day of the last <paramref name="weeks"/> weeks, for a calendar-style chart.
    /// One inner list per week, oldest first, each with seven entries that start on <paramref name="firstDayOfWeek"/>.
    /// A day that has not come yet is null; a day without activity is 0.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<int?>> Activity(int weeks, DateOnly today, DayOfWeek firstDayOfWeek)
    {
        if (weeks <= 0) return [];
        // How many days into its week today is, counted from the first day of the week.
        var offset = ((int)today.DayOfWeek - (int)firstDayOfWeek + 7) % 7;
        var firstDay = today.AddDays(-(offset + (weeks - 1) * 7));
        return Enumerable.Range(0, weeks)
            .Select(week => (IReadOnlyList<int?>)Enumerable.Range(0, 7)
                .Select(day =>
                {
                    var date = firstDay.AddDays(week * 7 + day);
                    return date > today ? (int?)null : clicksByDay.GetValueOrDefault(DayKey(date));
                })
                .ToList())
            .ToList();
    }

    /// <summary>How strongly to colour a day with <paramref name="clicks"/>, from 0 (nothing) to 4, relative to the busiest day shown.</summary>
    public static int ActivityLevel(int clicks, int busiest)
    {
        if (clicks <= 0 || busiest <= 0) return 0;
        // Quarters of the busiest day shown.
        return Math.Max(1, Math.Min(4, (int)Math.Ceiling((double)clicks / busiest * 4)));
    }

    public JsonObject ToJson()
    {
        var days = new JsonObject();
        foreach (var (key, value) in clicksByDay.OrderBy(pair => pair.Key, StringComparer.Ordinal)) days[key] = value;
        var apps = new JsonObject();
        foreach (var (key, value) in clicksByApp.OrderBy(pair => pair.Key, StringComparer.Ordinal)) apps[key] = value;
        var json = new JsonObject { ["clicksByDay"] = days, ["clicksByApp"] = apps };
        if (actions is { } count) json["actions"] = count;
        return json;
    }

    /// <summary>Reads what <see cref="ToJson"/> wrote. Entries that cannot be read are skipped.</summary>
    public static UsageLedger FromJson(JsonNode? node)
    {
        var ledger = new UsageLedger();
        if (node is not JsonObject json) return ledger;
        Fill(json["clicksByDay"], ledger.clicksByDay, key => ParseDayKey(key) is not null);
        Fill(json["clicksByApp"], ledger.clicksByApp, key => key.Length > 0);
        if (json["actions"] is JsonValue value && value.TryGetValue<int>(out var actions) && actions >= 0) ledger.actions = actions;
        return ledger;
    }

    internal static string DayKey(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The day a key names, or null when the key is malformed.</summary>
    internal static DateOnly? ParseDayKey(string key) =>
        DateOnly.TryParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    private static void Fill(JsonNode? node, Dictionary<string, int> target, Func<string, bool> isValidKey)
    {
        if (node is not JsonObject json) return;
        foreach (var (key, value) in json)
        {
            if (isValidKey(key) && value is JsonValue number && number.TryGetValue<int>(out var count) && count >= 0) target[key] = count;
        }
    }
}
