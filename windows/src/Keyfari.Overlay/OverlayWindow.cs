// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using System.Windows.Media;

namespace Keyfari.Overlay;

/// <summary>The overlay window of one display.</summary>
internal sealed class OverlayWindow : PinnedWindow
{
    private readonly OverlayCanvas canvas;

    public OverlayWindow(OverlayScene scene, int displayIndex, Action dpiChanged)
        : base("Keyfari overlay")
    {
        canvas = new OverlayCanvas(scene) { DisplayIndex = displayIndex };
        Content = canvas;
        // The window keeps its pixel rectangle across a DPI change (see PinnedWindow), but everything
        // in it is laid out in device-independent units, which now map to pixels differently.
        DpiChanged += (_, _) =>
        {
            canvas.InvalidateVisual();
            dpiChanged();
        };
    }

    public void Redraw() => canvas.InvalidateVisual();

    /// <summary>Draws the scene's part on one display in a single pass.</summary>
    private sealed class OverlayCanvas(OverlayScene scene) : FrameworkElement
    {
        public int DisplayIndex { get; init; }

        protected override void OnRender(DrawingContext drawingContext)
        {
            // WPF's own idea of the window's DPI, so screen pixels convert exactly as WPF converts back.
            var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            scene.Render(drawingContext, DisplayIndex, scale);
        }
    }
}
