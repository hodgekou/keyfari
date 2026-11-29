// SPDX-License-Identifier: GPL-3.0-only

using System.Text;
using System.Windows;
using System.Windows.Media;
using Keyfari.Core;
using Point = System.Windows.Point;

namespace Keyfari.Overlay;

/// <summary>Colours of one label.</summary>
internal sealed record LabelColors(Brush Background, Color Foreground, Pen Border);

/// <summary>The colours, brushes and fonts of the overlay, all frozen so drawing never allocates them.</summary>
internal static class HintPalette
{
    // Declared first: the brushes below are made through it while the class initializes.
    private static readonly Dictionary<Color, Brush> solids = [];

    /// <summary>The bright colours of the vivid theme, chosen to stay readable under white text.</summary>
    public static readonly Color[] Vivid =
    [
        Srgb(0.23, 0.51, 0.96), // blue
        Srgb(0.55, 0.36, 0.96), // violet
        Srgb(0.93, 0.28, 0.60), // pink
        Srgb(0.96, 0.45, 0.09), // orange
        Srgb(0.06, 0.65, 0.47), // green
        Srgb(0.03, 0.60, 0.75), // teal
    ];

    public static readonly Color Green = Srgb(0.35, 0.85, 0.45);
    public static readonly Brush GreenBrush = Solid(Green);
    public static readonly Brush BarBackground = Solid(Srgb(0.09, 0.10, 0.14, 0.94));

    /// <summary>The accent gradient of the search bar and the scroll outline, from the top-left corner to the bottom-right one.</summary>
    public static readonly Brush AccentDiagonal = Gradient(new Point(0, 0), new Point(1, 1), Vivid[0], Vivid[1], Vivid[2]);
    /// <summary>The outline of the focused element in search mode: green into teal, as on macOS.</summary>
    public static readonly Brush FocusDiagonal = Gradient(new Point(0, 0), new Point(1, 1), Green, Vivid[5]);
    public static readonly Brush AccentHorizontal = Gradient(new Point(0, 0.5), new Point(1, 0.5), Vivid[0], Vivid[1], Vivid[2]);

    /// <summary>Two soft layers under a label stand in for the blurred drop shadow of the macOS version.</summary>
    public static readonly Brush ShadowOuter = Solid(Color.FromArgb(28, 0, 0, 0));
    public static readonly Brush ShadowInner = Solid(Color.FromArgb(40, 0, 0, 0));

    public static readonly Typeface LabelTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    public static readonly Typeface ToastTypeface = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);

    private static readonly LabelColors[] VividColors = Vivid
        .Select(color => new LabelColors(Solid(color), Colors.White, Border(Color.FromArgb(89, 255, 255, 255))))
        .ToArray();
    private static readonly LabelColors YellowColors = new(Solid(Srgb(1.0, 0.84, 0.30)), Colors.Black, Border(Gray(0.2, 0.9)));
    private static readonly LabelColors DarkColors = new(Solid(Gray(0.13, 0.95)), Colors.White, Border(Gray(1, 0.45)));
    private static readonly LabelColors LightColors = new(Solid(Gray(0.98, 0.97)), Colors.Black, Border(Gray(0.2, 0.9)));

    /// <summary>
    /// In the vivid theme the colour follows the label's first letter, so labels that start alike,
    /// and are narrowed down together, look alike.
    /// </summary>
    public static LabelColors For(HintTheme theme, string label) => theme switch
    {
        HintTheme.Yellow => YellowColors,
        HintTheme.Dark => DarkColors,
        HintTheme.Light => LightColors,
        _ => VividColors[FirstScalar(label) % VividColors.Length],
    };

    /// <summary>A frozen brush of <paramref name="color"/>, made once. Only use it on the UI thread.</summary>
    public static Brush Solid(Color color)
    {
        if (solids.TryGetValue(color, out var brush)) return brush;
        var solid = new SolidColorBrush(color);
        solid.Freeze();
        solids[color] = solid;
        return solid;
    }

    public static Color WithAlpha(Color color, double alpha) =>
        Color.FromArgb((byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255), color.R, color.G, color.B);

    public static Pen FrozenPen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    private static int FirstScalar(string label)
    {
        if (label.Length == 0) return 0;
        Rune.DecodeFromUtf16(label, out var rune, out _);
        return rune.Value;
    }

    private static Pen Border(Color color) => FrozenPen(Solid(color), 0.5);

    private static Brush Gradient(Point start, Point end, params Color[] colors)
    {
        var stops = new GradientStopCollection();
        for (var index = 0; index < colors.Length; index++)
        {
            stops.Add(new GradientStop(colors[index], colors.Length == 1 ? 0 : (double)index / (colors.Length - 1)));
        }
        var brush = new LinearGradientBrush(stops, start, end);
        brush.Freeze();
        return brush;
    }

    private static Color Srgb(double red, double green, double blue, double alpha = 1) =>
        Color.FromArgb(Byte(alpha), Byte(red), Byte(green), Byte(blue));

    private static Color Gray(double white, double alpha) => Srgb(white, white, white, alpha);

    private static byte Byte(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
}
