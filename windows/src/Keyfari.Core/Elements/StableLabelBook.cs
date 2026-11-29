// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

/// <summary>The label one element of one application keeps.</summary>
/// <param name="AppId">The application, as <see cref="AppIdentity"/> names it.</param>
/// <param name="Fingerprint">What identifies the element; see <see cref="StableLabels.Fingerprint"/>.</param>
/// <param name="Label">The label.</param>
/// <param name="Title">What the element is, for the list in the settings.</param>
/// <param name="IsCustom">Whether the user chose the label, rather than it being the one the element happened to have.</param>
/// <param name="LastUsed">When the element was last clicked by its label.</param>
/// <param name="UseCount">How many times the element was clicked by its label.</param>
public sealed record StableLabelEntry(
    string AppId,
    string Fingerprint,
    string Label,
    string Title,
    bool IsCustom,
    DateTimeOffset LastUsed,
    int UseCount)
{
    public string Id => $"{AppId}|{Fingerprint}";
}

/// <summary>The remembered labels of every application, and the rules for changing them.</summary>
public sealed class StableLabelBook
{
    private readonly List<StableLabelEntry> entries;

    public StableLabelBook(IEnumerable<StableLabelEntry>? entries = null, int capacity = 2000)
    {
        this.entries = entries?.ToList() ?? [];
        Capacity = capacity;
    }

    public IReadOnlyList<StableLabelEntry> Entries => entries;

    /// <summary>The most entries kept. Beyond it, the ones unused longest go first.</summary>
    public int Capacity { get; }

    /// <summary>The entries with the most used first; of two used equally often, the one used last comes first.</summary>
    public IReadOnlyList<StableLabelEntry> ByUse =>
        entries.OrderByDescending(entry => entry.UseCount).ThenByDescending(entry => entry.LastUsed).ToList();

    /// <summary>
    /// Labels for <paramref name="elements"/>, reusing chosen and remembered ones where possible.
    /// <paramref name="reserve"/> extra labels follow, for elements that are not known yet.
    /// </summary>
    /// <param name="elements">The elements, most important first.</param>
    /// <param name="appIds">The application each element belongs to, one per element.</param>
    /// <param name="alphabet">The label characters.</param>
    /// <param name="reserve">How many labels to add for elements found later.</param>
    /// <param name="useMemory">False hands out fresh labels, as when stable labels are switched off.</param>
    /// <param name="excludedLead">A letter no label may start with; see <see cref="StableLabels.Assign"/>.</param>
    public IReadOnlyList<string> Assign(
        IReadOnlyList<ElementSnapshot> elements,
        IReadOnlyList<string> appIds,
        string alphabet,
        int reserve = 0,
        bool useMemory = true,
        char? excludedLead = null)
    {
        var memory = new Dictionary<string, string>();
        var custom = new Dictionary<string, string>();
        if (useMemory)
        {
            var involved = appIds.ToHashSet();
            foreach (var entry in entries.Where(entry => involved.Contains(entry.AppId)))
            {
                (entry.IsCustom ? custom : memory)[entry.Id] = entry.Label;
            }
        }
        // The same text in two applications is two different elements, so the application is part of the key.
        var fingerprints = elements.Zip(appIds)
            .Select(pair => StableLabels.Fingerprint(pair.First) is { } fingerprint ? $"{pair.Second}|{fingerprint}" : null)
            .Concat(Enumerable.Repeat<string?>(null, reserve))
            .ToList();
        return StableLabels.Assign(fingerprints, alphabet, memory, custom, excludedLead);
    }

    /// <summary>
    /// Notes that <paramref name="element"/> was just clicked under <paramref name="label"/>. Returns false when the element
    /// cannot be told apart and nothing was noted.
    /// </summary>
    public bool Remember(string label, ElementSnapshot element, string appId, DateTimeOffset now)
    {
        if (appId.Length == 0 || StableLabels.Fingerprint(element) is not { } fingerprint) return false;
        var index = entries.FindIndex(entry => entry.AppId == appId && entry.Fingerprint == fingerprint);
        if (index >= 0)
        {
            var entry = entries[index];
            // A chosen label stays, even if the element showed another one this time.
            entries[index] = entry with
            {
                Label = entry.IsCustom ? entry.Label : label,
                LastUsed = now,
                UseCount = entry.UseCount + 1,
            };
            return true;
        }

        var text = element.SearchText.Trim();
        entries.Add(new StableLabelEntry(
            appId,
            fingerprint,
            label,
            text.Length == 0 ? element.Role : text[..Math.Min(text.Length, 80)],
            IsCustom: false,
            now,
            UseCount: 1));
        Trim();
        return true;
    }

    /// <summary>Gives an element the label the user typed. Returns what is wrong with it, or null when it was saved.</summary>
    public CustomLabelProblem? SetCustomLabel(string label, string id, string alphabet)
    {
        var index = entries.FindIndex(entry => entry.Id == id);
        if (index < 0) return null;
        var others = entries
            .Where(entry => entry.IsCustom && entry.AppId == entries[index].AppId && entry.Id != id)
            .Select(entry => entry.Label)
            .ToList();
        if (StableLabels.Problem(label, alphabet, others) is { } problem) return problem;
        entries[index] = entries[index] with { Label = label, IsCustom = true };
        return null;
    }

    public void Remove(string id) => entries.RemoveAll(entry => entry.Id == id);

    public void RemoveAll() => entries.Clear();

    /// <summary>Drops the labels that went unused longest once there are too many. Chosen labels stay.</summary>
    private void Trim()
    {
        var excess = entries.Count - Capacity;
        if (excess <= 0) return;
        var dropped = entries.Where(entry => !entry.IsCustom)
            .OrderBy(entry => entry.LastUsed)
            .Take(excess)
            .Select(entry => entry.Id)
            .ToHashSet();
        entries.RemoveAll(entry => dropped.Contains(entry.Id));
    }
}
