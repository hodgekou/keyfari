// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Core;
using Keyfari.Vision;

namespace Keyfari.Modes;

/// <summary>
/// Finds on-screen text that UI Automation does not expose.
/// Recognition takes several hundred milliseconds, so it runs after the regular labels are
/// already on screen and its results are added to them. Icon detection, which the macOS
/// version adds here, is not part of the first Windows version.
/// </summary>
internal sealed class VisionAugmenter
{
    public const string TextRole = "VisionText";

    private VisionAugmenter()
    {
    }

    /// <summary>An augmenter, or null when no installed language supports recognition and the feature is off.</summary>
    public static VisionAugmenter? CreateIfAvailable()
    {
        try
        {
            return ScreenTextDetector.IsAvailable ? new VisionAugmenter() : null;
        }
        catch (Exception exception)
        {
            Log.Error("vision", "Could not tell whether text recognition is available", exception);
            return null;
        }
    }

    /// <summary>
    /// Extra elements for the focused window at <paramref name="windowFrame"/>, excluding anything
    /// <paramref name="existing"/> already covers. Returns nothing when recognition fails.
    /// </summary>
    public async Task<IReadOnlyList<ElementSnapshot>> AdditionalElementsAsync(
        Rect windowFrame, IReadOnlyList<ElementSnapshot> existing, CancellationToken cancellationToken)
    {
        if (!Safely.IsUsable(windowFrame) || windowFrame.IsEmpty) return [];
        var windowElements = existing.Where(element => element.Source == ElementSource.Window).ToList();

        var started = Environment.TickCount64;
        IReadOnlyList<TextRegion> found;
        try
        {
            found = await ScreenTextDetector.TextRegionsAsync(windowFrame, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return [];
        }
        catch (Exception exception)
        {
            Log.Error("vision", "Text recognition failed", exception);
            return [];
        }

        var regions = found
            .Where(region => Safely.IsUsable(region.Frame) && !region.Frame.IsEmpty && !string.IsNullOrWhiteSpace(region.Text))
            .ToList();
        var kept = VisionMerge.NewRegions(
            regions.Select(region => region.Frame).ToList(),
            windowElements.Select(element => element.ClippedFrame).ToList());
        Log.Notice("vision", $"Found {regions.Count} text regions and kept {kept.Count} after {Environment.TickCount64 - started} ms");
        return kept
            .Select(index => new ElementSnapshot(
                TextRole,
                regions[index].Frame,
                searchText: regions[index].Text,
                source: ElementSource.Vision))
            .ToList();
    }
}
