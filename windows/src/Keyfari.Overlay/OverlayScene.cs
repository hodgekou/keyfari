// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Keyfari.Core;
using Point = Keyfari.Core.Point;
using Rect = Keyfari.Core.Rect;
using Size = Keyfari.Core.Size;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace Keyfari.Overlay;

/// <summary>One label. Its box is worked out once, in screen coordinates, when it is added or the displays change.</summary>
internal sealed class LabelEntry(string label, Point anchor, bool focused, int typedCount)
{
    public string Label { get; } = label;
    /// <summary>Where the label belongs, before it steps aside for the pointer.</summary>
    public Point Anchor { get; } = anchor;
    public bool Focused { get; } = focused;
    public int TypedCount { get; set; } = typedCount;
    public bool Hidden { get; set; }
    /// <summary>Index of the display that draws the label, or -1 when it is on none.</summary>
    public int Display { get; set; } = -1;
    /// <summary>The label's box in whole physical pixels, so its edges stay sharp at every scale.</summary>
    public Rect Box { get; set; }
}

internal sealed record SearchBarState(string Text, bool IsPlaceholder, string? CountText, bool HasMatches, nint Monitor);

/// <summary>
/// Everything the overlay shows, in screen coordinates, and how to draw the part of it on one display.
/// All labels of a display are drawn by one element in one pass, since there can be hundreds.
/// </summary>
internal sealed class OverlayScene
{
    private const double SearchBarWidth = 460;
    private const double SearchBarHeight = 48;

    private readonly record struct TextKey(string Label, int TypedCount, bool Focused, HintTheme Theme, double FontSize, double PixelsPerDip);

    private static readonly Pen ScrollOutlinePen = HintPalette.FrozenPen(HintPalette.AccentDiagonal, 3);
    private static readonly Pen FocusOutlinePen = HintPalette.FrozenPen(HintPalette.FocusDiagonal, 2.5);
    private static readonly Pen SearchOutlinePen = HintPalette.FrozenPen(HintPalette.AccentDiagonal, 1.5);
    private static readonly Pen GlassPen = HintPalette.FrozenPen(Brushes.White, 2.2);
    private static readonly Pen DragRingPen = HintPalette.FrozenPen(HintPalette.GreenBrush, 3);

    private readonly Dictionary<TextKey, FormattedText> labelTexts = [];
    private List<Rect> frames = [];

    public List<LabelEntry> Labels { get; } = [];
    public List<Point> DragMarks { get; } = [];
    public (Rect Frame, int? Number)? ScrollArea { get; set; }
    public SearchBarState? SearchBar { get; set; }

    /// <summary>The element that Enter would act on in search mode, outlined in green.</summary>
    public Rect? FocusFrame { get; set; }
    /// <summary>Flips the stacking order so labels hidden under others come to the front.</summary>
    public bool Reversed { get; set; }
    /// <summary>Where the pointer's tip was when the overlay appeared.</summary>
    public Point? PointerTip { get; set; }
    public HintTheme Theme { get; private set; } = HintTheme.Vivid;
    public double FontSize { get; private set; } = 11;
    public double CornerRadius { get; private set; } = 5;

    public IReadOnlyList<DisplayInfo> Displays { get; private set; } = [];

    public void SetDisplays(IReadOnlyList<DisplayInfo> displays)
    {
        Displays = displays;
        frames = displays.Select(display => display.Bounds).ToList();
        foreach (var entry in Labels) Layout(entry);
    }

    public void SetStyle(HintStyle style)
    {
        Theme = style.Theme;
        // Out-of-range values from a hand-edited settings file must not break text layout.
        FontSize = double.IsFinite(style.FontSize) ? Math.Clamp(style.FontSize, 6, 72) : 11;
        CornerRadius = double.IsFinite(style.CornerRadius) ? Math.Clamp(style.CornerRadius, 0, 100) : 5;
    }

    public void Clear()
    {
        Labels.Clear();
        DragMarks.Clear();
        ScrollArea = null;
        SearchBar = null;
        FocusFrame = null;
        Reversed = false;
    }

    /// <summary>Lets go of cached text once the overlay is hidden, so it does not grow across sessions.</summary>
    public void Trim() => labelTexts.Clear();

    public LabelEntry Add(string label, Point anchor, bool focused, int typedCount)
    {
        var entry = new LabelEntry(label, anchor, focused, typedCount);
        Layout(entry);
        Labels.Add(entry);
        return entry;
    }

    public int? DisplayIndex(Rect rect)
    {
        // A point has no area, so it is probed with a small square.
        var probe = rect.IsEmpty ? new Rect(rect.X - 0.5, rect.Y - 0.5, Math.Max(rect.Width, 1), Math.Max(rect.Height, 1)) : rect;
        return ScreenGeometry.IndexOfScreen(probe, frames);
    }

    private int? DisplayIndex(Point point) => DisplayIndex(new Rect(point.X, point.Y, 0, 0));

    private void Layout(LabelEntry entry)
    {
        entry.Display = -1;
        if (DisplayIndex(entry.Anchor) is not { } anchorDisplay) return;
        var scale = Displays[anchorDisplay].Scale;
        var (width, height) = LabelSize(entry, scale);
        var pointerScale = PointerTip is { } tip && DisplayIndex(tip) is { } pointerDisplay ? Displays[pointerDisplay].Scale : scale;
        // The pointer cannot be hidden from a background application, so a label it would cover steps aside instead.
        var center = ScreenGeometry.LabelCenter(entry.Anchor, new Size(width * scale, height * scale), PointerTip, pointerScale);
        if (DisplayIndex(center) is not { } display) return;
        if (display != anchorDisplay)
        {
            scale = Displays[display].Scale;
            (width, height) = LabelSize(entry, scale);
        }
        var widthPixels = Math.Round(width * scale);
        var heightPixels = Math.Round(height * scale);
        entry.Display = display;
        entry.Box = new Rect(Math.Round(center.X - widthPixels / 2), Math.Round(center.Y - heightPixels / 2), widthPixels, heightPixels);
    }

    /// <summary>The label's size in device-independent units: the text with a little room around it.</summary>
    private (double Width, double Height) LabelSize(LabelEntry entry, double scale)
    {
        var text = LabelText(entry.Label, 0, entry.Focused, scale);
        return (Math.Ceiling(text.WidthIncludingTrailingWhitespace) + 8, Math.Ceiling(text.Height) + 3);
    }

    private FormattedText LabelText(string label, int typedCount, bool focused, double pixelsPerDip)
    {
        var key = new TextKey(label, typedCount, focused, Theme, FontSize, pixelsPerDip);
        if (labelTexts.TryGetValue(key, out var cached)) return cached;
        // The focus colour is light, so its text stays dark in every theme.
        var color = focused ? Colors.Black : HintPalette.For(Theme, label).Foreground;
        var text = Text(label, HintPalette.LabelTypeface, FontSize, color, pixelsPerDip);
        var dimmed = Math.Min(typedCount, label.Length);
        if (dimmed > 0)
        {
            text.SetForegroundBrush(HintPalette.Solid(HintPalette.WithAlpha(color, 0.4)), 0, dimmed);
        }
        labelTexts[key] = text;
        return text;
    }

    private static FormattedText Text(string text, Typeface typeface, double size, Color color, double pixelsPerDip) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, HintPalette.Solid(color), null,
            // Display mode snaps glyphs to pixels, which keeps small bold labels crisp.
            TextFormattingMode.Display, pixelsPerDip);

    // MARK: Drawing

    /// <summary>
    /// Draws what belongs on display <paramref name="index"/>. <paramref name="scale"/> is the DPI scale WPF
    /// renders that window at, which turns screen pixels into the window's device-independent units.
    /// </summary>
    public void Render(DrawingContext context, int index, double scale)
    {
        if (index < 0 || index >= Displays.Count || scale <= 0) return;
        var display = Displays[index];
        WpfRect Local(Rect rect) => new(
            (rect.X - display.Bounds.X) / scale,
            (rect.Y - display.Bounds.Y) / scale,
            rect.Width / scale,
            rect.Height / scale);

        if (ScrollArea is { } area && DisplayIndex(area.Frame) == index)
        {
            DrawScrollArea(context, Inset(Local(area.Frame), 2), area.Number, scale);
        }

        if (FocusFrame is { } focus && DisplayIndex(focus) == index)
        {
            // Drawn just outside the element, as on macOS, so the outline does not hide its edge.
            DrawGradientBorder(context, Inset(Local(focus), -2), FocusOutlinePen, 6);
        }

        for (var position = 0; position < Labels.Count; position++)
        {
            var entry = Labels[Reversed ? Labels.Count - 1 - position : position];
            if (entry.Hidden || entry.Display != index) continue;
            DrawLabel(context, entry, Local(entry.Box), scale);
        }

        if (SearchBar is { } bar && SearchBarDisplay(bar) == index)
        {
            DrawSearchBar(context, bar, display.Bounds.Width / scale, display.Bounds.Height / scale, scale);
        }

        foreach (var mark in DragMarks)
        {
            if (DisplayIndex(mark) != index) continue;
            var center = new WpfPoint((mark.X - display.Bounds.X) / scale, (mark.Y - display.Bounds.Y) / scale);
            DrawDragMark(context, center);
        }
    }

    /// <summary>The display of the window the user works in; without one, the primary display.</summary>
    private int SearchBarDisplay(SearchBarState bar)
    {
        for (var index = 0; index < Displays.Count; index++)
        {
            if (Displays[index].Monitor == bar.Monitor) return index;
        }
        return 0;
    }

    private void DrawLabel(DrawingContext context, LabelEntry entry, WpfRect box, double scale)
    {
        var colors = HintPalette.For(Theme, entry.Label);
        // Never rounder than a pill.
        var radius = Math.Min(CornerRadius, box.Height / 2);
        DrawShadow(context, box, radius);
        var background = entry.Focused ? HintPalette.GreenBrush : colors.Background;
        // The border lies inside the box, as a layer border does on macOS.
        context.DrawRoundedRectangle(background, colors.Border, Inset(box, 0.25), radius, radius);

        var text = LabelText(entry.Label, entry.TypedCount, entry.Focused, scale);
        var x = box.X + (box.Width - text.WidthIncludingTrailingWhitespace) / 2;
        var y = Snap(box.Y + (box.Height - text.Height) / 2, scale);
        context.DrawText(text, new WpfPoint(x, y));
    }

    private static void DrawShadow(DrawingContext context, WpfRect box, double radius)
    {
        var outer = new WpfRect(box.X - 1, box.Y, box.Width + 2, box.Height + 2);
        context.DrawRoundedRectangle(HintPalette.ShadowOuter, null, outer, radius + 1, radius + 1);
        var inner = new WpfRect(box.X - 0.5, box.Y + 0.5, box.Width + 1, box.Height + 1);
        context.DrawRoundedRectangle(HintPalette.ShadowInner, null, inner, radius + 0.5, radius + 0.5);
    }

    private static void DrawScrollArea(DrawingContext context, WpfRect rect, int? number, double scale)
    {
        DrawGradientBorder(context, rect, ScrollOutlinePen, 8);
        if (number is not { } value) return;
        // A pill in the top-left corner that names the scroll area.
        var pill = new WpfRect(rect.X + 10, rect.Y + 10, 30, 22);
        DrawShadow(context, pill, 11);
        context.DrawRoundedRectangle(HintPalette.AccentHorizontal, null, pill, 11, 11);
        var text = Text(value.ToString(CultureInfo.InvariantCulture), HintPalette.LabelTypeface, 13, Colors.White, scale);
        context.DrawText(text, new WpfPoint(
            pill.X + (pill.Width - text.WidthIncludingTrailingWhitespace) / 2,
            Snap(pill.Y + (pill.Height - text.Height) / 2, scale)));
    }

    private static void DrawSearchBar(DrawingContext context, SearchBarState bar, double screenWidth, double screenHeight, double scale)
    {
        // Centred near the bottom of the display, where it covers the least of the window.
        var frame = new WpfRect(
            Math.Round((screenWidth - SearchBarWidth) / 2),
            Math.Round(screenHeight - 96 - SearchBarHeight),
            SearchBarWidth,
            SearchBarHeight);
        var radius = SearchBarHeight / 2;

        // A wide soft shadow, built from a few translucent layers.
        for (var layer = 6; layer >= 1; layer--)
        {
            var spread = layer * 2.0;
            var shadow = new WpfRect(frame.X - spread, frame.Y - spread + 4, frame.Width + 2 * spread, frame.Height + 2 * spread);
            context.DrawRoundedRectangle(HintPalette.Solid(Color.FromArgb(14, 0, 0, 0)), null, shadow, radius + spread, radius + spread);
        }
        context.DrawRoundedRectangle(HintPalette.BarBackground, null, frame, radius, radius);

        // A round gradient badge with a magnifying glass.
        var badgeCenter = new WpfPoint(frame.X + 24, frame.Y + 24);
        context.DrawEllipse(HintPalette.AccentDiagonal, null, badgeCenter, 16, 16);
        var lens = new WpfPoint(badgeCenter.X - 1.5, badgeCenter.Y - 1.5);
        context.DrawEllipse(null, GlassPen, lens, 5, 5);
        context.DrawLine(GlassPen, new WpfPoint(lens.X + 3.6, lens.Y + 3.6), new WpfPoint(lens.X + 7, lens.Y + 7));

        var color = bar.IsPlaceholder ? HintPalette.WithAlpha(Colors.White, 0.4) : Colors.White;
        var text = Text(bar.Text, HintPalette.LabelTypeface, 17, color, scale);
        text.MaxTextWidth = SearchBarWidth - 180;
        text.MaxLineCount = 1;
        text.Trimming = TextTrimming.CharacterEllipsis;
        context.DrawText(text, new WpfPoint(frame.X + 52, Snap(frame.Y + (frame.Height - text.Height) / 2, scale)));

        if (bar.CountText is { } countText)
        {
            // The match count sits in its own tinted capsule.
            var tint = bar.HasMatches ? HintPalette.Green : HintPalette.Vivid[2];
            var capsule = new WpfRect(frame.X + SearchBarWidth - 116, frame.Y + 12, 100, 24);
            context.DrawRoundedRectangle(HintPalette.Solid(HintPalette.WithAlpha(tint, 0.22)), null, capsule, 12, 12);
            var count = Text(countText, HintPalette.LabelTypeface, 12, tint, scale);
            count.MaxTextWidth = capsule.Width - 8;
            count.MaxLineCount = 1;
            count.Trimming = TextTrimming.CharacterEllipsis;
            count.TextAlignment = TextAlignment.Center;
            context.DrawText(count, new WpfPoint(capsule.X + 4, Snap(capsule.Y + (capsule.Height - count.Height) / 2, scale)));
        }

        var outline = new WpfRect(frame.X - 1, frame.Y - 1, frame.Width + 2, frame.Height + 2);
        DrawGradientBorder(context, outline, SearchOutlinePen, radius + 1);
    }

    private static void DrawDragMark(DrawingContext context, WpfPoint center)
    {
        // A ring of radius 13 whose stroke sits 2 units inside it, as on macOS.
        context.DrawEllipse(HintPalette.Solid(HintPalette.WithAlpha(HintPalette.Green, 0.25)), DragRingPen, center, 11, 11);
    }

    /// <summary>A rounded outline drawn with a gradient, its stroke inside <paramref name="rect"/>.</summary>
    private static void DrawGradientBorder(DrawingContext context, WpfRect rect, Pen pen, double cornerRadius)
    {
        context.DrawRoundedRectangle(null, pen, Inset(rect, pen.Thickness / 2), cornerRadius, cornerRadius);
    }

    private static WpfRect Inset(WpfRect rect, double amount)
    {
        var width = Math.Max(0, rect.Width - 2 * amount);
        var height = Math.Max(0, rect.Height - 2 * amount);
        return new WpfRect(rect.X + amount, rect.Y + amount, width, height);
    }

    /// <summary>Rounds a coordinate to a whole device pixel.</summary>
    private static double Snap(double value, double scale) => Math.Round(value * scale) / scale;
}
