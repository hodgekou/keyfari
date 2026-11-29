// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Keyfari.Core;

public enum HintTheme
{
    /// <summary>Each label takes one of several bright colours.</summary>
    Vivid,
    Yellow,
    Dark,
    Light,
}

/// <summary>What one application does differently from the general settings. Null follows the general setting.</summary>
public sealed record AppOverride(bool? CompatibilityMode = null)
{
    /// <summary>Whether it changes nothing, in which case it need not be kept.</summary>
    public bool IsEmpty => CompatibilityMode is null;
}

/// <summary>User preferences. Stored as one JSON document with camelCase keys.</summary>
public sealed record Settings
{
    // The same keys as on macOS (⌘⇧Space, ⌘⇧/, ⌘⇧J), with Ctrl in place of Command as Windows
    // shortcuts usually have it, so people who use both systems press the same keys on each.
    public static readonly Shortcut DefaultHintShortcut = new(KeyCode.Space, Modifiers.Control | Modifiers.Shift);
    public static readonly Shortcut DefaultSearchShortcut = new(KeyCode.Slash, Modifiers.Control | Modifiers.Shift);
    public static readonly Shortcut DefaultScrollShortcut = new(KeyCode.J, Modifiers.Control | Modifiers.Shift);

    public string HintAlphabet { get; init; } = HintLabelGenerator.DefaultAlphabet;
    public double HintFontSize { get; init; } = 11;
    public HintTheme HintTheme { get; init; } = HintTheme.Vivid;
    public double HintCornerRadius { get; init; } = 5;
    public Shortcut HintShortcut { get; init; } = DefaultHintShortcut;
    public Shortcut SearchShortcut { get; init; } = DefaultSearchShortcut;
    public Shortcut ScrollShortcut { get; init; } = DefaultScrollShortcut;
    /// <summary>Shortcuts that go one virtual desktop to the left or right. Null means off.</summary>
    public Shortcut? PreviousDesktopShortcut { get; init; }
    public Shortcut? NextDesktopShortcut { get; init; }
    /// <summary>Clicks the element that was clicked last through a label once more. Null means off.</summary>
    public Shortcut? RepeatClickShortcut { get; init; }
    /// <summary>Keep the mode open after a click so several elements can be clicked in a row.</summary>
    public bool ChainClicks { get; init; }
    /// <summary>Label every visible window on every display, not only the focused one.</summary>
    public bool HintAllWindows { get; init; } = true;
    /// <summary>Label the buttons on the taskbar.</summary>
    public bool HintTaskbar { get; init; } = true;
    /// <summary>Give an element the label it had the last time it was clicked.</summary>
    public bool StableLabels { get; init; } = true;
    public AppLanguage Language { get; init; } = AppLanguage.System;
    /// <summary>
    /// Tell applications that a screen reader is running, which some need before they expose
    /// their interface. The flag is system-wide, so it is off unless asked for.
    /// </summary>
    public bool CompatibilityMode { get; init; }
    /// <summary>Settings that single applications override, by application id.</summary>
    public IReadOnlyDictionary<string, AppOverride> AppOverrides { get; init; } = new Dictionary<string, AppOverride>();
    /// <summary>Collect aggregate usage counts on this computer only.</summary>
    public bool UsageStatisticsEnabled { get; init; } = true;
    public bool SuccessSoundEnabled { get; init; }
    public bool WarningSoundEnabled { get; init; }
    /// <summary>Four letters that scroll left, down, up and right.</summary>
    public string ScrollKeys { get; init; } = Core.ScrollKeys.StandardScroll;
    /// <summary>Two letters that scroll half a page down and up.</summary>
    public string HalfPageKeys { get; init; } = Core.ScrollKeys.StandardHalfPage;
    /// <summary>Whether the arrow keys scroll, instead of going from one scroll area to the next.</summary>
    public bool ArrowKeysScroll { get; init; }
    /// <summary>Show each scroll area's number next to its outline.</summary>
    public bool ShowScrollAreaNumbers { get; init; } = true;
    /// <summary>Leave scroll mode after this many seconds without a key. Zero means never.</summary>
    public double ScrollIdleTimeout { get; init; }
    /// <summary>Pixels scrolled per frame while a scroll key is held.</summary>
    public int ScrollSpeed { get; init; } = 20;
    /// <summary>Speed factor applied while Shift is held.</summary>
    public double DashMultiplier { get; init; } = 3;
    public bool ReverseHorizontal { get; init; }
    public bool ReverseVertical { get; init; }
    /// <summary>Ids of applications in which no mode activates.</summary>
    public IReadOnlyList<string> IgnoredApps { get; init; } = [];
    public bool LaunchAtLogin { get; init; }
    /// <summary>Show the icon in the notification area. Hidden, the settings are reached by opening the app again.</summary>
    public bool ShowTrayIcon { get; init; } = true;
    /// <summary>Look for a newer version once a day.</summary>
    public bool UpdateCheckEnabled { get; init; } = true;

    public bool Equals(Settings? other) =>
        other is not null && SettingsJson.Write(this).ToJsonString() == SettingsJson.Write(other).ToJsonString();

    public override int GetHashCode() => SettingsJson.Write(this).ToJsonString().GetHashCode(StringComparison.Ordinal);

    /// <summary>
    /// The settings in force while the application <paramref name="appId"/> is in front: the general ones
    /// with that application's overrides on top.
    /// </summary>
    public Settings ResolvedFor(string? appId)
    {
        if (appId is null || !AppOverrides.TryGetValue(appId, out var appOverride)) return this;
        return appOverride.CompatibilityMode is { } compatibility ? this with { CompatibilityMode = compatibility } : this;
    }

    /// <summary>A copy in which every out-of-range value is replaced by its default.</summary>
    public Settings Validated()
    {
        var fallback = new Settings();
        var result = this;

        var alphabet = HintAlphabet.ToLowerInvariant();
        result = result with
        {
            HintAlphabet = HintLabelGenerator.IsValid(alphabet) && alphabet.All(char.IsLetter) ? alphabet : fallback.HintAlphabet,
        };
        if (HintFontSize is < 8 or > 32 || double.IsNaN(HintFontSize)) result = result with { HintFontSize = fallback.HintFontSize };
        if (HintCornerRadius is < 0 or > 10 || double.IsNaN(HintCornerRadius)) result = result with { HintCornerRadius = fallback.HintCornerRadius };

        // Shortcuts must be distinct and carry a real modifier; otherwise all three return to their defaults.
        Shortcut[] shortcuts = [HintShortcut, SearchShortcut, ScrollShortcut];
        if (shortcuts.Distinct().Count() != shortcuts.Length || !shortcuts.All(shortcut => shortcut.IsUsable))
        {
            result = result with
            {
                HintShortcut = fallback.HintShortcut,
                SearchShortcut = fallback.SearchShortcut,
                ScrollShortcut = fallback.ScrollShortcut,
            };
        }
        // An optional shortcut that is unusable or already taken is switched off; the modes come first.
        var taken = new HashSet<Shortcut> { result.HintShortcut, result.SearchShortcut, result.ScrollShortcut };
        Shortcut? Keep(Shortcut? shortcut) =>
            shortcut is { } value && value.IsUsable && taken.Add(value) ? value : null;
        result = result with { PreviousDesktopShortcut = Keep(PreviousDesktopShortcut) };
        result = result with { NextDesktopShortcut = Keep(NextDesktopShortcut) };
        result = result with { RepeatClickShortcut = Keep(RepeatClickShortcut) };

        // The two sets of scroll keys only make sense together.
        result = Core.ScrollKeys.Parse(ScrollKeys, HalfPageKeys) is null
            ? result with { ScrollKeys = fallback.ScrollKeys, HalfPageKeys = fallback.HalfPageKeys }
            : result with { ScrollKeys = ScrollKeys.ToLowerInvariant(), HalfPageKeys = HalfPageKeys.ToLowerInvariant() };
        if (ScrollIdleTimeout is < 0 or > 60 || double.IsNaN(ScrollIdleTimeout)) result = result with { ScrollIdleTimeout = fallback.ScrollIdleTimeout };
        if (ScrollSpeed is < 1 or > 100) result = result with { ScrollSpeed = fallback.ScrollSpeed };
        if (DashMultiplier is < 0.25 or > 10 || double.IsNaN(DashMultiplier)) result = result with { DashMultiplier = fallback.DashMultiplier };

        // An override that changes nothing, or belongs to no application, is not kept.
        result = result with
        {
            AppOverrides = AppOverrides
                .Where(pair => pair.Key.Any(character => !char.IsWhiteSpace(character)) && !pair.Value.IsEmpty)
                .ToDictionary(pair => pair.Key, pair => pair.Value),
        };

        var seen = new HashSet<string>();
        result = result with
        {
            IgnoredApps = IgnoredApps
                .Select(app => new string(app.Where(character => !char.IsWhiteSpace(character)).ToArray()))
                .Where(app => app.Length > 0 && seen.Add(app))
                .ToList(),
        };
        return result;
    }
}

/// <summary>
/// Reads and writes <see cref="Settings"/> as JSON. Reading goes field by field so that a document
/// written by an older version keeps its values, and a field that cannot be read falls back to its default.
/// </summary>
public static class SettingsJson
{
    public static JsonObject Write(Settings settings)
    {
        var overrides = new JsonObject();
        foreach (var (app, value) in settings.AppOverrides.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var entry = new JsonObject();
            if (value.CompatibilityMode is { } compatibility) entry["compatibilityMode"] = compatibility;
            overrides[app] = entry;
        }
        return new JsonObject
        {
            ["hintAlphabet"] = settings.HintAlphabet,
            ["hintFontSize"] = settings.HintFontSize,
            ["hintTheme"] = Name(settings.HintTheme),
            ["hintCornerRadius"] = settings.HintCornerRadius,
            ["hintShortcut"] = WriteShortcut(settings.HintShortcut),
            ["searchShortcut"] = WriteShortcut(settings.SearchShortcut),
            ["scrollShortcut"] = WriteShortcut(settings.ScrollShortcut),
            ["previousDesktopShortcut"] = WriteShortcut(settings.PreviousDesktopShortcut),
            ["nextDesktopShortcut"] = WriteShortcut(settings.NextDesktopShortcut),
            ["repeatClickShortcut"] = WriteShortcut(settings.RepeatClickShortcut),
            ["chainClicks"] = settings.ChainClicks,
            ["hintAllWindows"] = settings.HintAllWindows,
            ["hintTaskbar"] = settings.HintTaskbar,
            ["stableLabels"] = settings.StableLabels,
            ["language"] = Name(settings.Language),
            ["compatibilityMode"] = settings.CompatibilityMode,
            ["appOverrides"] = overrides,
            ["usageStatisticsEnabled"] = settings.UsageStatisticsEnabled,
            ["successSoundEnabled"] = settings.SuccessSoundEnabled,
            ["warningSoundEnabled"] = settings.WarningSoundEnabled,
            ["scrollKeys"] = settings.ScrollKeys,
            ["halfPageKeys"] = settings.HalfPageKeys,
            ["arrowKeysScroll"] = settings.ArrowKeysScroll,
            ["showScrollAreaNumbers"] = settings.ShowScrollAreaNumbers,
            ["scrollIdleTimeout"] = settings.ScrollIdleTimeout,
            ["scrollSpeed"] = settings.ScrollSpeed,
            ["dashMultiplier"] = settings.DashMultiplier,
            ["reverseHorizontal"] = settings.ReverseHorizontal,
            ["reverseVertical"] = settings.ReverseVertical,
            ["ignoredApps"] = new JsonArray(settings.IgnoredApps.Select(app => (JsonNode?)app).ToArray()),
            ["launchAtLogin"] = settings.LaunchAtLogin,
            ["showTrayIcon"] = settings.ShowTrayIcon,
            ["updateCheckEnabled"] = settings.UpdateCheckEnabled,
        };
    }

    /// <summary>The default mode shortcuts of 0.1.0, before they became the macOS keys with Ctrl for Command.</summary>
    private static readonly Shortcut[] FirstPreviewShortcuts =
    [
        new(KeyCode.Semicolon, Modifiers.Alt),
        new(KeyCode.Slash, Modifiers.Alt),
        new(KeyCode.J, Modifiers.Alt),
    ];

    public static Settings Read(JsonObject json) => WithCurrentDefaultShortcuts(ReadFields(json));

    /// <summary>
    /// Settings saved by 0.1.0 hold its default shortcuts, since every shortcut is written out.
    /// When all three are still those defaults, nobody chose them, so they move to today's defaults.
    /// Once one of them was changed, all three are kept as they are: the others may have been
    /// chosen around it.
    /// </summary>
    private static Settings WithCurrentDefaultShortcuts(Settings settings) =>
        settings.HintShortcut == FirstPreviewShortcuts[0]
        && settings.SearchShortcut == FirstPreviewShortcuts[1]
        && settings.ScrollShortcut == FirstPreviewShortcuts[2]
            ? settings with
            {
                HintShortcut = Settings.DefaultHintShortcut,
                SearchShortcut = Settings.DefaultSearchShortcut,
                ScrollShortcut = Settings.DefaultScrollShortcut,
            }
            : settings;

    private static Settings ReadFields(JsonObject json)
    {
        var fallback = new Settings();
        return new Settings
        {
            HintAlphabet = Get(json, "hintAlphabet", fallback.HintAlphabet),
            HintFontSize = Get(json, "hintFontSize", fallback.HintFontSize),
            HintTheme = GetEnum(json, "hintTheme", fallback.HintTheme),
            HintCornerRadius = Get(json, "hintCornerRadius", fallback.HintCornerRadius),
            HintShortcut = ReadShortcut(json["hintShortcut"]) ?? fallback.HintShortcut,
            SearchShortcut = ReadShortcut(json["searchShortcut"]) ?? fallback.SearchShortcut,
            ScrollShortcut = ReadShortcut(json["scrollShortcut"]) ?? fallback.ScrollShortcut,
            PreviousDesktopShortcut = ReadShortcut(json["previousDesktopShortcut"]),
            NextDesktopShortcut = ReadShortcut(json["nextDesktopShortcut"]),
            RepeatClickShortcut = ReadShortcut(json["repeatClickShortcut"]),
            ChainClicks = Get(json, "chainClicks", fallback.ChainClicks),
            HintAllWindows = Get(json, "hintAllWindows", fallback.HintAllWindows),
            HintTaskbar = Get(json, "hintTaskbar", fallback.HintTaskbar),
            StableLabels = Get(json, "stableLabels", fallback.StableLabels),
            Language = GetEnum(json, "language", fallback.Language),
            CompatibilityMode = Get(json, "compatibilityMode", fallback.CompatibilityMode),
            AppOverrides = ReadOverrides(json["appOverrides"]),
            UsageStatisticsEnabled = Get(json, "usageStatisticsEnabled", fallback.UsageStatisticsEnabled),
            SuccessSoundEnabled = Get(json, "successSoundEnabled", fallback.SuccessSoundEnabled),
            WarningSoundEnabled = Get(json, "warningSoundEnabled", fallback.WarningSoundEnabled),
            ScrollKeys = Get(json, "scrollKeys", fallback.ScrollKeys),
            HalfPageKeys = Get(json, "halfPageKeys", fallback.HalfPageKeys),
            ArrowKeysScroll = Get(json, "arrowKeysScroll", fallback.ArrowKeysScroll),
            ShowScrollAreaNumbers = Get(json, "showScrollAreaNumbers", fallback.ShowScrollAreaNumbers),
            ScrollIdleTimeout = Get(json, "scrollIdleTimeout", fallback.ScrollIdleTimeout),
            ScrollSpeed = Get(json, "scrollSpeed", fallback.ScrollSpeed),
            DashMultiplier = Get(json, "dashMultiplier", fallback.DashMultiplier),
            ReverseHorizontal = Get(json, "reverseHorizontal", fallback.ReverseHorizontal),
            ReverseVertical = Get(json, "reverseVertical", fallback.ReverseVertical),
            IgnoredApps = ReadStrings(json["ignoredApps"]) ?? fallback.IgnoredApps,
            LaunchAtLogin = Get(json, "launchAtLogin", fallback.LaunchAtLogin),
            ShowTrayIcon = Get(json, "showTrayIcon", fallback.ShowTrayIcon),
            UpdateCheckEnabled = Get(json, "updateCheckEnabled", fallback.UpdateCheckEnabled),
        };
    }

    /// <summary>Reads settings from text. Text that is not a JSON object gives the defaults.</summary>
    public static Settings Read(string text)
    {
        try
        {
            return JsonNode.Parse(text) is JsonObject json ? Read(json) : new Settings();
        }
        catch (JsonException)
        {
            return new Settings();
        }
    }

    public static string Name<T>(T value) where T : struct, Enum
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static T Get<T>(JsonObject json, string key, T fallback)
    {
        if (json[key] is not JsonValue value) return fallback;
        try
        {
            if (value.TryGetValue<T>(out var result)) return result;
            // A value built in memory rather than parsed converts only to its own type, so a key code
            // written as a ushort would not read as an int. Parsed from its text, it reads as from a file.
            return JsonNode.Parse(value.ToJsonString()) is JsonValue parsed && parsed.TryGetValue<T>(out var reparsed) ? reparsed : fallback;
        }
        catch (Exception exception) when (exception is FormatException or InvalidOperationException)
        {
            return fallback;
        }
    }

    private static T GetEnum<T>(JsonObject json, string key, T fallback) where T : struct, Enum
    {
        var text = Get<string?>(json, key, null);
        return text is not null && Enum.GetValues<T>().FirstOrDefault(value => Name(value) == text) is var match && Name(match) == text
            ? match
            : fallback;
    }

    private static JsonNode? WriteShortcut(Shortcut? shortcut) => shortcut is { } value
        ? new JsonObject { ["keyCode"] = value.KeyCode, ["modifiers"] = (int)value.Modifiers }
        : null;

    private static Shortcut? ReadShortcut(JsonNode? node)
    {
        if (node is not JsonObject json) return null;
        var keyCode = Get<int?>(json, "keyCode", null);
        var modifiers = Get<int?>(json, "modifiers", null);
        if (keyCode is not { } key || modifiers is not { } flags || key is < 1 or > ushort.MaxValue || flags is < 0 or > 15) return null;
        return new Shortcut((ushort)key, (Modifiers)flags);
    }

    private static Dictionary<string, AppOverride> ReadOverrides(JsonNode? node)
    {
        var result = new Dictionary<string, AppOverride>();
        if (node is not JsonObject json) return result;
        foreach (var (app, value) in json)
        {
            if (value is JsonObject entry) result[app] = new AppOverride(Get<bool?>(entry, "compatibilityMode", null));
        }
        return result;
    }

    private static List<string>? ReadStrings(JsonNode? node) =>
        node is JsonArray array ? array.OfType<JsonValue>().Select(value => value.TryGetValue<string>(out var text) ? text : null).OfType<string>().ToList() : null;
}
