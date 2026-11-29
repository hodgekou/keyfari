// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

public enum CustomLabelProblemKind
{
    Empty,
    TooLong,
    /// <summary>It uses a character that is not among the label characters.</summary>
    NotInAlphabet,
    /// <summary>It begins another chosen label of the same application, or the other way round, so one of the two could never be typed.</summary>
    Conflicts,
}

public sealed record CustomLabelProblem(CustomLabelProblemKind Kind, string? ConflictingLabel = null);

/// <summary>Keeps the label of an element the same from one activation to the next.</summary>
public static class StableLabels
{
    /// <summary>The longest label a user may choose for an element.</summary>
    public const int MaximumCustomLength = 3;

    /// <summary>
    /// A key that identifies an element across activations, or null when nothing tells it apart.
    /// An element with text is known by its role and that text, wherever it sits: the window
    /// title, the open document or a banner above it must not make it a different element.
    /// One without text, such as a toolbar icon, is known by its place in the window instead.
    /// </summary>
    public static string? Fingerprint(ElementSnapshot element)
    {
        var text = SearchSession.Normalize(element.SearchText);
        if (text.Length > 0) return $"{element.Role}|{text}";
        if (!string.IsNullOrEmpty(element.StableIdentity)) return $"{element.Role}@{element.StableIdentity}";
        return null;
    }

    /// <summary>
    /// Generates labels for <c>fingerprints.Count</c> elements.
    /// An element with a label the user chose gets that label. Otherwise it gets its remembered
    /// label when that one is in the generated set and still free. Where several elements share
    /// a fingerprint the first one wins. Generated labels avoid every chosen label, so no label
    /// on screen is the beginning of another.
    /// Shorter labels go to the elements that come first, so list the ones that matter most first.
    /// </summary>
    /// <param name="fingerprints">One entry per element; null for an element nothing tells apart.</param>
    /// <param name="alphabet">The label characters.</param>
    /// <param name="memory">The label each fingerprint had when it was last used.</param>
    /// <param name="custom">The labels the user chose, by fingerprint. They take priority over <paramref name="memory"/>.</param>
    /// <param name="excludedLead">A letter no generated label may start with, kept free for <see cref="SecondaryLabels"/>.</param>
    public static IReadOnlyList<string> Assign(
        IReadOnlyList<string?> fingerprints,
        string alphabet,
        IReadOnlyDictionary<string, string> memory,
        IReadOnlyDictionary<string, string>? custom = null,
        char? excludedLead = null)
    {
        custom ??= new Dictionary<string, string>();
        var result = new string?[fingerprints.Count];
        var letters = alphabet.ToUpperInvariant().ToHashSet();

        var chosen = new List<string>();
        var seen = new HashSet<string>();
        for (var index = 0; index < fingerprints.Count; index++)
        {
            if (fingerprints[index] is not { } fingerprint || !custom.TryGetValue(fingerprint, out var label)) continue;
            if (!seen.Add(fingerprint)) continue;
            if (label.Length == 0 || !label.All(letters.Contains)) continue;
            if (chosen.Any(other => other.StartsWith(label, StringComparison.Ordinal) || label.StartsWith(other, StringComparison.Ordinal))) continue;
            result[index] = label;
            chosen.Add(label);
        }

        var remainingCount = result.Count(label => label is null);
        var reserved = new List<string>(chosen);
        if (excludedLead is { } lead) reserved.Add(char.ToUpperInvariant(lead).ToString());
        // The generator's labels differ in length by one at most; the short ones are handed out first.
        var generated = AvailableLabels(remainingCount, alphabet, reserved)
            .Select((label, offset) => (label, offset))
            .OrderBy(pair => pair.label.Length)
            .ThenBy(pair => pair.offset)
            .Select(pair => pair.label)
            .ToList();
        var free = generated.ToHashSet();

        for (var index = 0; index < fingerprints.Count; index++)
        {
            if (result[index] is not null) continue;
            if (fingerprints[index] is not { } fingerprint || !memory.TryGetValue(fingerprint, out var remembered)) continue;
            if (!free.Remove(remembered)) continue;
            result[index] = remembered;
        }

        using var remaining = generated.Where(free.Contains).GetEnumerator();
        return result.Select(label => label ?? (remaining.MoveNext() ? remaining.Current : "")).ToList();
    }

    /// <summary>The letter that starts every secondary label: the last label character, which is the least convenient one to reach.</summary>
    public static char? SecondaryLead(string alphabet) =>
        alphabet.Length == 0 ? null : char.ToUpperInvariant(alphabet[^1]);

    /// <summary>
    /// Labels for elements that are found after the first labels are on screen and matter less,
    /// such as those on another display. Each starts with <paramref name="lead"/>, which the first labels leave
    /// free, so they can be added at any time without one label beginning another.
    /// </summary>
    /// <param name="count">How many labels are needed.</param>
    /// <param name="alphabet">The label characters.</param>
    /// <param name="lead">The first letter of every secondary label.</param>
    /// <param name="existing">The labels already on screen or set aside. A label the user chose may start with the lead too and is steered clear of.</param>
    public static IReadOnlyList<string> SecondaryLabels(int count, string alphabet, char lead, IReadOnlyList<string> existing)
    {
        if (count <= 0) return [];
        var prefix = char.ToUpperInvariant(lead).ToString();
        var taken = existing.Where(label => label.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        // The generator keeps single letters until it needs this many labels. Asking for at
        // least that many makes the lead plus two letters the shortest secondary label, so
        // these never look like the first labels.
        var letters = alphabet.Distinct().Count();
        var candidateCount = Math.Max(count + taken.Count, letters * (letters - 1) + 2);
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var candidates = HintLabelGenerator.Labels(candidateCount, alphabet)
                .Select(label => prefix + label)
                .Where(candidate => !taken.Any(other =>
                    other.StartsWith(candidate, StringComparison.Ordinal) || candidate.StartsWith(other, StringComparison.Ordinal)))
                .ToList();
            if (candidates.Count >= count) return candidates.Take(count).ToList();
            candidateCount *= 2;
        }
        return [];
    }

    /// <summary>Brings typed text into the form of a label: uppercase letters only.</summary>
    public static string NormalizedCustomLabel(string text) =>
        new(text.ToUpperInvariant().Where(char.IsLetter).ToArray());

    /// <summary>Why <paramref name="label"/> cannot be chosen for an element, or null when it can.</summary>
    /// <param name="label">The label the user typed, already normalized.</param>
    /// <param name="alphabet">The label characters.</param>
    /// <param name="otherCustomLabels">The labels chosen for the other elements of the same application.</param>
    public static CustomLabelProblem? Problem(string label, string alphabet, IReadOnlyList<string> otherCustomLabels)
    {
        if (label.Length == 0) return new(CustomLabelProblemKind.Empty);
        if (label.Length > MaximumCustomLength) return new(CustomLabelProblemKind.TooLong);
        var letters = alphabet.ToUpperInvariant().ToHashSet();
        if (!label.All(letters.Contains)) return new(CustomLabelProblemKind.NotInAlphabet);
        var other = otherCustomLabels.FirstOrDefault(other =>
            other.StartsWith(label, StringComparison.Ordinal) || label.StartsWith(other, StringComparison.Ordinal));
        return other is null ? null : new(CustomLabelProblemKind.Conflicts, other);
    }

    private static IReadOnlyList<string> AvailableLabels(int count, string alphabet, IReadOnlyList<string> reserved)
    {
        if (count <= 0) return [];
        if (reserved.Count == 0) return HintLabelGenerator.Labels(count, alphabet);
        var candidateCount = count + reserved.Count + 1;
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var candidates = HintLabelGenerator.Labels(candidateCount, alphabet)
                .Where(candidate => !reserved.Any(other =>
                    other.StartsWith(candidate, StringComparison.Ordinal) || candidate.StartsWith(other, StringComparison.Ordinal)))
                .ToList();
            if (candidates.Count >= count) return candidates.Take(count).ToList();
            candidateCount = Math.Max(candidateCount * 2, count + reserved.Count + 1);
        }
        return [];
    }
}
