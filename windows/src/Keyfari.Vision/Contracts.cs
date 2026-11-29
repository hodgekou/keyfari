// SPDX-License-Identifier: GPL-3.0-only
// CONTRACT: the public signatures in this file are what Keyfari.Modes and Keyfari.App code against.
// Implementations may move into other files, but these signatures stay as they are.

using Keyfari.Core;

namespace Keyfari.Vision;

/// <summary>A piece of text found in a screenshot. <see cref="Frame"/> is in screen coordinates.</summary>
public sealed record TextRegion(string Text, Rect Frame);

/// <summary>
/// Finds text in a part of the screen by looking at its pixels, with <c>Windows.Media.Ocr</c>.
/// Everything runs on the device and the screenshot only ever exists in memory.
/// </summary>
public static partial class ScreenTextDetector
{
    /// <summary>Whether an installed language supports text recognition. Without one the feature switches itself off.</summary>
    public static partial bool IsAvailable { get; }

    /// <summary>Creates the recognizer ahead of the first real request.</summary>
    public static partial Task WarmUpAsync();

    /// <summary>The text in <paramref name="region"/>, in screen coordinates. Empty when recognition is unavailable.</summary>
    public static partial Task<IReadOnlyList<TextRegion>> TextRegionsAsync(Rect region, CancellationToken cancellationToken);
}

/// <summary>
/// Romanizes text with the ICU transliterator that Windows ships in <c>icu.dll</c> (Windows 10 1903 and later),
/// so search finds Chinese text through its pinyin. Returns null when ICU is not there.
/// </summary>
public sealed partial class IcuTransliterator : ITransliterator
{
    public partial string? ToLatin(string text);
}
