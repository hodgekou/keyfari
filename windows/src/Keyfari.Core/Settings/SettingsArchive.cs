// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Keyfari.Core;

public enum SettingsArchiveError
{
    TooLarge,
    /// <summary>Not a settings file at all.</summary>
    Unreadable,
    /// <summary>A file exported by the macOS version, whose shortcuts and application ids mean nothing here.</summary>
    FromMac,
    /// <summary>Written by a newer version, in a layout this one does not know.</summary>
    NewerFormat,
}

public sealed class SettingsArchiveException(SettingsArchiveError error, int? format = null)
    : Exception($"The settings file cannot be read: {error}")
{
    public SettingsArchiveError Error { get; } = error;
    /// <summary>The layout version of a newer file.</summary>
    public int? Format { get; } = format;
}

/// <summary>The settings and the remembered labels as one file, for taking them to another computer. The usage statistics are not part of it.</summary>
/// <remarks>
/// The layout version is stored under <c>windowsFormat</c> and the file has no <c>format</c> key.
/// The macOS version accepts any JSON with a <c>format</c> key and falls back to defaults for what it
/// cannot read, so a shared key would let it import Windows scan codes as macOS key codes.
/// Without one, it rejects the file as unreadable.
/// </remarks>
public sealed record SettingsArchive(Settings Settings, IReadOnlyList<StableLabelEntry> StableLabels)
{
    /// <summary>The newest layout this version writes and reads.</summary>
    public const int CurrentFormat = 1;
    /// <summary>A file larger than this is not one of ours.</summary>
    public const int MaximumSize = 5_000_000;
    private const int MaximumLabels = 2000;

    // Equality compares the labels by content, as Swift's synthesized Equatable does.
    public bool Equals(SettingsArchive? other) =>
        other is not null && Settings.Equals(other.Settings) && StableLabels.SequenceEqual(other.StableLabels);

    public override int GetHashCode() => HashCode.Combine(Settings, StableLabels.Count);

    /// <summary>The file's contents: JSON that a person can read and compare.</summary>
    public string Encoded()
    {
        var labels = new JsonArray(StableLabels.Select(entry => (JsonNode)new JsonObject
        {
            ["appId"] = entry.AppId,
            ["fingerprint"] = entry.Fingerprint,
            ["label"] = entry.Label,
            ["title"] = entry.Title,
            ["isCustom"] = entry.IsCustom,
            ["lastUsed"] = entry.LastUsed.ToString("O", CultureInfo.InvariantCulture),
            ["useCount"] = entry.UseCount,
        }).ToArray());
        var root = new JsonObject
        {
            ["windowsFormat"] = CurrentFormat,
            ["settings"] = SettingsJson.Write(Settings),
            ["stableLabels"] = labels,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Reads a file written by <see cref="Encoded"/>. What comes back is safe to use: out-of-range
    /// settings are back at their defaults, and labels that could not have been written by this app are dropped.
    /// </summary>
    /// <exception cref="SettingsArchiveException">The file is not a settings file this version can read.</exception>
    public static SettingsArchive Read(string text)
    {
        if (text.Length > MaximumSize) throw new SettingsArchiveException(SettingsArchiveError.TooLarge);
        JsonObject root;
        try
        {
            root = JsonNode.Parse(text) as JsonObject ?? throw new SettingsArchiveException(SettingsArchiveError.Unreadable);
        }
        catch (JsonException)
        {
            throw new SettingsArchiveException(SettingsArchiveError.Unreadable);
        }

        // The format is read on its own first, so a newer file is recognised as such rather than as broken.
        if (!root.ContainsKey("windowsFormat"))
        {
            throw new SettingsArchiveException(root.ContainsKey("format") ? SettingsArchiveError.FromMac : SettingsArchiveError.Unreadable);
        }
        if (root["windowsFormat"] is not JsonValue formatValue || !formatValue.TryGetValue<int>(out var format) || format < 1)
        {
            throw new SettingsArchiveException(SettingsArchiveError.Unreadable);
        }
        if (format > CurrentFormat) throw new SettingsArchiveException(SettingsArchiveError.NewerFormat, format);
        if (root["settings"] is not JsonObject settings || root["stableLabels"] is not JsonArray labels)
        {
            throw new SettingsArchiveException(SettingsArchiveError.Unreadable);
        }

        var seen = new HashSet<string>();
        var entries = labels.OfType<JsonObject>()
            .Select(ReadEntry)
            .OfType<StableLabelEntry>()
            .Where(entry =>
                entry.AppId.Length > 0 && entry.Fingerprint.Length > 0 && entry.UseCount >= 0
                && entry.Label.Length is >= 1 and <= 6 && entry.Label.All(character => char.IsLetter(character) && char.IsUpper(character))
                && entry.Title.Length <= 200 && seen.Add(entry.Id))
            .Take(MaximumLabels)
            .ToList();
        return new SettingsArchive(SettingsJson.Read(settings).Validated(), entries);
    }

    private static StableLabelEntry? ReadEntry(JsonObject json)
    {
        try
        {
            var lastUsed = DateTimeOffset.Parse(json["lastUsed"]!.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            return new StableLabelEntry(
                json["appId"]!.GetValue<string>(),
                json["fingerprint"]!.GetValue<string>(),
                json["label"]!.GetValue<string>(),
                json["title"]!.GetValue<string>(),
                json["isCustom"]!.GetValue<bool>(),
                lastUsed,
                json["useCount"]?.GetValue<int>() ?? 1);
        }
        catch (Exception exception) when (exception is NullReferenceException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}
