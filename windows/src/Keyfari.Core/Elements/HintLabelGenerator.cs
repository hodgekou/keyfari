// SPDX-License-Identifier: GPL-3.0-only
// Derived from AlphabetHints.swift in Vimac (https://github.com/nchudleigh/vimac),
// Copyright © 2019 Dexter Leng, licensed under GPL-3.0.

namespace Keyfari.Core;

/// <summary>
/// Generates the shortest set of hint labels in which no label is a prefix of another,
/// so a label can fire as soon as its last character is typed.
/// </summary>
public static class HintLabelGenerator
{
    public const string DefaultAlphabet = "sadfjklewcmpgh";
    public const int MinimumAlphabetSize = 6;

    /// <summary>An alphabet is usable when it has enough distinct characters to keep labels short.</summary>
    public static bool IsValid(string alphabet) =>
        alphabet.Length >= MinimumAlphabetSize && alphabet.Distinct().Count() == alphabet.Length;

    /// <summary>
    /// Returns <paramref name="count"/> uppercase labels built from <paramref name="alphabet"/>.
    /// Returns an empty list when the count is not positive or the alphabet has fewer than two distinct characters.
    /// </summary>
    public static IReadOnlyList<string> Labels(int count, string alphabet = DefaultAlphabet)
    {
        var characters = alphabet.Distinct().ToArray();
        if (count <= 0 || characters.Length < 2) return [];

        // Breadth-first expansion: each round replaces the oldest label with one child per character.
        var labels = new List<string> { "" };
        var offset = 0;
        while (labels.Count - offset < count || labels.Count == 1)
        {
            var label = labels[offset];
            offset++;
            foreach (var character in characters)
            {
                labels.Add(character + label);
            }
        }

        return labels.GetRange(offset, count)
            .OrderBy(label => label, StringComparer.Ordinal)
            .Select(label => new string(label.Reverse().ToArray()).ToUpperInvariant())
            .ToList();
    }
}
