// SPDX-License-Identifier: GPL-3.0-only
// CONTRACT: the public signatures in this file are what Keyfari.Modes and Keyfari.App code against.
// Implementations may move into other files, but these signatures stay as they are.

using Keyfari.Core;

namespace Keyfari.Overlay;

/// <summary>One label to draw. <see cref="Point"/> is in screen coordinates (physical pixels).</summary>
public sealed record HintItem(string Label, Point Point);

public sealed record HintStyle(HintTheme Theme = HintTheme.Vivid, double FontSize = 11, double CornerRadius = 5);

/// <summary>
/// Draws labels, the scroll area outline and the search bar on one transparent, click-through,
/// never-focused topmost window per display. Use it on the UI thread.
/// </summary>
public sealed partial class OverlayController : IDisposable
{
    public HintStyle Style { get; set; } = new();

    /// <summary>Shown in the empty search bar. Set from the interface language.</summary>
    public string SearchPlaceholder { get; set; } = "Type to search";

    /// <summary>Formats the number of matches for the search bar.</summary>
    public Func<int, string> MatchCountText { get; set; } = count => count == 1 ? "1 match" : $"{count} matches";

    public partial void ShowHints(IReadOnlyList<HintItem> items);

    /// <summary>Marks where a keyboard drag starts.</summary>
    public partial void MarkDragStart(Point point);

    /// <summary>Adds labels found later, dimming those that do not match what was typed so far.</summary>
    public partial void AppendHints(IReadOnlyList<HintItem> items, string typedPrefix);

    /// <summary>Shows only the labels that start with <paramref name="prefix"/> and highlights the typed part.</summary>
    public partial void Update(string prefix);

    /// <summary>Cycles the stacking order of overlapping labels.</summary>
    public partial void Rotate();

    /// <summary>Outlines the active scroll area, with its number when <paramref name="index"/> is set.</summary>
    public partial void ShowScrollArea(Rect frame, int? index);

    /// <summary>
    /// Shows the search bar and the labels of the matches; <paramref name="focused"/> is a position in <paramref name="matches"/>,
    /// and <paramref name="focusFrame"/> the frame of that element, which gets a green outline.
    /// </summary>
    public partial void ShowSearch(string query, IReadOnlyList<HintItem> matches, int? focused, string labelPrefix, Rect? focusFrame);

    /// <summary>A short message near the bottom of the screen that goes away by itself.</summary>
    public partial void ShowToast(string message);

    public partial void Hide();

    public partial void Dispose();
}
