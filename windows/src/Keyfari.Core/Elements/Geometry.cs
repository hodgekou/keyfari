// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

/// <summary>A point in screen coordinates: physical pixels, origin at the top-left of the primary display, y growing downward.</summary>
public readonly record struct Point(double X, double Y);

public readonly record struct Size(double Width, double Height);

/// <summary>
/// A rectangle in screen coordinates. Width and height are never negative.
/// It follows the rules of CoreGraphics' <c>CGRect</c> that the macOS version relies on:
/// <see cref="Contains(Point)"/> includes the top and left edges but not the bottom and right ones,
/// and two rectangles that only touch do not intersect.
/// </summary>
public readonly record struct Rect
{
    public double X { get; }
    public double Y { get; }
    public double Width { get; }
    public double Height { get; }

    public Rect(double x, double y, double width, double height)
    {
        // A negative size is turned around, as CoreGraphics standardizes it.
        if (width < 0) { x += width; width = -width; }
        if (height < 0) { y += height; height = -height; }
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public static Rect Empty => default;

    public double MinX => X;
    public double MinY => Y;
    public double MaxX => X + Width;
    public double MaxY => Y + Height;
    public double MidX => X + Width / 2;
    public double MidY => Y + Height / 2;
    public double Area => Width * Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public Point Center => new(MidX, MidY);

    public bool Contains(Point point) =>
        point.X >= MinX && point.X < MaxX && point.Y >= MinY && point.Y < MaxY;

    /// <summary>The overlap of two rectangles, or null when they do not overlap.</summary>
    public Rect? Intersection(Rect other)
    {
        var minX = Math.Max(MinX, other.MinX);
        var minY = Math.Max(MinY, other.MinY);
        var maxX = Math.Min(MaxX, other.MaxX);
        var maxY = Math.Min(MaxY, other.MaxY);
        if (maxX < minX || maxY < minY) return null;
        return new Rect(minX, minY, maxX - minX, maxY - minY);
    }

    public bool Intersects(Rect other) => Intersection(other) is { IsEmpty: false };

    public Rect Union(Rect other)
    {
        var minX = Math.Min(MinX, other.MinX);
        var minY = Math.Min(MinY, other.MinY);
        return new Rect(minX, minY, Math.Max(MaxX, other.MaxX) - minX, Math.Max(MaxY, other.MaxY) - minY);
    }

    /// <summary>Shrinks the rectangle by <paramref name="dx"/> on the left and right and <paramref name="dy"/> on the top and bottom. Negative values grow it.</summary>
    public Rect Inset(double dx, double dy) => new(X + dx, Y + dy, Width - 2 * dx, Height - 2 * dy);
}
