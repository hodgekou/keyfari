// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

public static class ReadingOrder
{
    /// <summary>Sorts elements top to bottom, and left to right within a row.</summary>
    public static IReadOnlyList<ElementSnapshot> Sorted(IEnumerable<ElementSnapshot> elements) =>
        // Elements whose click points fall in the same 12-pixel band count as one row.
        elements
            .OrderBy(element => (int)Math.Floor(element.ClickPoint.Y / 12))
            .ThenBy(element => element.ClickPoint.X)
            .ToList();
}

/// <summary>Works out where things go on the displays. All coordinates are screen coordinates.</summary>
public static class ScreenGeometry
{
    /// <summary>Index of the display that contains the largest part of <paramref name="rect"/>, or null when none intersects it.</summary>
    public static int? IndexOfScreen(Rect rect, IReadOnlyList<Rect> screenFrames)
    {
        int? best = null;
        var bestArea = 0.0;
        for (var index = 0; index < screenFrames.Count; index++)
        {
            if (screenFrames[index].Intersection(rect) is not { IsEmpty: false } overlap) continue;
            // The overlap is never empty here, so any first match beats the zero default.
            if (overlap.Area > bestArea)
            {
                best = index;
                bestArea = overlap.Area;
            }
        }
        return best;
    }

    /// <summary>
    /// Whether <paramref name="frame"/> shows on one of the displays: its middle is on a display and most of it is too.
    /// Things that slide off the edge when hidden, like an auto-hiding taskbar, keep reporting a frame;
    /// this tells the shown from the hidden.
    /// </summary>
    public static bool IsOnScreen(Rect frame, IReadOnlyList<Rect> displays)
    {
        if (frame.Width <= 0 || frame.Height <= 0) return false;
        var middle = frame.Center;
        return displays.Any(display =>
            display.Contains(middle)
            && (display.Intersection(frame)?.Area ?? 0) >= 0.8 * frame.Area);
    }

    /// <summary>The area the pointer's arrow covers at 100% scale, given where its tip is.</summary>
    public static Rect PointerShadow(Point tip, double scale = 1) =>
        new(tip.X - scale, tip.Y - scale, 15 * scale, 21 * scale);

    /// <summary>
    /// Where to centre a label of <paramref name="size"/> that belongs at <paramref name="center"/>, so the pointer does not cover it.
    /// A label under the arrow moves to the left of the arrow's tip, level with where it was:
    /// the arrow extends right and down from its tip, so that side is always clear.
    /// </summary>
    public static Point LabelCenter(Point center, Size size, Point? tip, double scale = 1)
    {
        if (tip is not { } pointer) return center;
        var label = new Rect(center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height);
        if (!label.Intersects(PointerShadow(pointer, scale))) return center;
        return new Point(pointer.X - 3 * scale - size.Width / 2, center.Y);
    }
}

/// <summary>Combines text found on screen with the elements the accessibility tree already provides.</summary>
public static class VisionMerge
{
    public static double IntersectionOverUnion(Rect a, Rect b)
    {
        if (a.Intersection(b) is not { IsEmpty: false } intersection) return 0;
        var overlap = intersection.Area;
        var union = a.Area + b.Area - overlap;
        return union > 0 ? overlap / union : 0;
    }

    /// <summary>
    /// Returns the indices of the regions worth a label of their own.
    /// A region is dropped when it is tiny, when it overlaps an existing element heavily, or when
    /// its centre lies inside one: that is the title of a button which already has a label.
    /// </summary>
    public static IReadOnlyList<int> NewRegions(
        IReadOnlyList<Rect> regions,
        IReadOnlyList<Rect> existing,
        double minimumSide = 8,
        double overlapThreshold = 0.5) =>
        Enumerable.Range(0, regions.Count)
            .Where(index =>
            {
                var region = regions[index];
                if (region.Width < minimumSide || region.Height < minimumSide) return false;
                var center = region.Center;
                return !existing.Any(frame => frame.Contains(center) || IntersectionOverUnion(frame, region) > overlapThreshold);
            })
            .ToList();
}

/// <summary>Works out which parts of a window other windows leave visible.</summary>
public static class WindowOcclusion
{
    /// <summary>Whether <paramref name="point"/> shows through, given the frames of the windows in front of it.</summary>
    public static bool IsVisible(Point point, IReadOnlyList<Rect> occluders) => !occluders.Any(frame => frame.Contains(point));

    /// <summary>Roughly how much of <paramref name="frame"/> shows through, from 0 to 1, sampled on a grid.</summary>
    public static double VisibleFraction(Rect frame, IReadOnlyList<Rect> occluders, int samplesPerSide = 6)
    {
        if (frame.Width <= 0 || frame.Height <= 0 || samplesPerSide <= 0) return 0;
        if (occluders.Count == 0) return 1;
        var visible = 0;
        for (var row = 0; row < samplesPerSide; row++)
        {
            for (var column = 0; column < samplesPerSide; column++)
            {
                // Sample the middle of each cell, so the very edges do not decide.
                var point = new Point(
                    frame.MinX + frame.Width * (column + 0.5) / samplesPerSide,
                    frame.MinY + frame.Height * (row + 0.5) / samplesPerSide);
                if (IsVisible(point, occluders)) visible++;
            }
        }
        return (double)visible / (samplesPerSide * samplesPerSide);
    }
}
