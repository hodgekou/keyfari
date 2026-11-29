// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>
/// Reads and writes the remembered labels. Reading is tolerant: an entry that cannot be read, or
/// that this app could not have written, is skipped, and a broken file gives an empty list.
/// </summary>
internal static class LabelsJson
{
    /// <summary>As many as <see cref="StableLabelBook"/> keeps.</summary>
    public const int MaximumEntries = 2000;
    private const int MaximumIdLength = 1000;
    private const int MaximumTitleLength = 200;
    /// <summary>Generated labels for thousands of elements stay far below this.</summary>
    private const int MaximumLabelLength = 6;

    public static string Write(IEnumerable<StableLabelEntry> entries)
    {
        var array = new JsonArray(entries.Select(entry => (JsonNode)new JsonObject
        {
            ["appId"] = entry.AppId,
            ["fingerprint"] = entry.Fingerprint,
            ["label"] = entry.Label,
            ["title"] = entry.Title,
            ["isCustom"] = entry.IsCustom,
            ["lastUsed"] = entry.LastUsed.ToString("O", CultureInfo.InvariantCulture),
            ["useCount"] = entry.UseCount,
        }).ToArray());
        return new JsonObject { ["labels"] = array }.ToJsonString(Json.Indented);
    }

    public static IReadOnlyList<StableLabelEntry> Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(text, documentOptions: Json.Strict);
        }
        catch (JsonException)
        {
            return [];
        }
        if (root is not JsonObject json || json["labels"] is not JsonArray array) return [];

        var seen = new HashSet<string>();
        return array.OfType<JsonObject>()
            .Select(ReadEntry)
            .OfType<StableLabelEntry>()
            .Where(entry => seen.Add(entry.Id))
            .Take(MaximumEntries)
            .ToList();
    }

    private static StableLabelEntry? ReadEntry(JsonObject json)
    {
        var appId = Text(json, "appId");
        var fingerprint = Text(json, "fingerprint");
        var label = Text(json, "label");
        var title = Text(json, "title");
        var lastUsedText = Text(json, "lastUsed");
        if (appId is not { Length: > 0 and <= MaximumIdLength }
            || fingerprint is not { Length: > 0 and <= MaximumIdLength }
            || label is not { Length: > 0 and <= MaximumLabelLength }
            || !label.All(character => char.IsLetter(character) && char.IsUpper(character))
            || title is null
            || lastUsedText is null
            || !DateTimeOffset.TryParse(lastUsedText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var lastUsed))
        {
            return null;
        }
        var isCustom = json["isCustom"] is JsonValue custom && custom.TryGetValue<bool>(out var flag) && flag;
        var useCount = json["useCount"] is JsonValue count && count.TryGetValue<int>(out var number) && number >= 0 ? number : 1;
        return new StableLabelEntry(
            appId,
            fingerprint,
            label,
            title.Length > MaximumTitleLength ? title[..MaximumTitleLength] : title,
            isCustom,
            lastUsed,
            useCount);
    }

    private static string? Text(JsonObject json, string key) =>
        json[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
