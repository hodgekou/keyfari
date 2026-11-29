// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Keyfari.Core;
using Point = Keyfari.Core.Point;
using Rect = Keyfari.Core.Rect;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace Keyfari.Overlay;

/// <summary>
/// A short message near the bottom of the display under the pointer that goes away by itself.
/// Used when an action could not be carried out and nothing else on screen would say why.
/// </summary>
internal sealed class ToastWindow : PinnedWindow
{
    /// <summary>How long the message stays, as on macOS, before it fades.</summary>
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(200);
    /// <summary>Room around the bubble for its shadow, in device-independent units.</summary>
    private const double ShadowRoom = 10;
    private const int MaxMessageLength = 500;

    private readonly ToastBubble bubble = new();
    private readonly DispatcherTimer timer;
    private int generation;

    public ToastWindow()
        : base("Keyfari message")
    {
        Content = bubble;
        timer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = Duration };
        timer.Tick += (_, _) => FadeOut();
        DpiChanged += (_, _) => bubble.InvalidateVisual();
    }

    public void Present(string message)
    {
        // A message that replaces one still on screen starts its own full duration.
        timer.Stop();
        generation++;
        bubble.BeginAnimation(OpacityProperty, null);
        bubble.Opacity = 1;

        if (message.Length > MaxMessageLength) message = message[..MaxMessageLength] + "...";
        // The display the user is looking at: the one under the pointer.
        var pointer = Displays.CursorPosition() ?? new Point(0, 0);
        if (Displays.Nearest(pointer) is not { } display) return;
        var scale = display.Scale;
        var work = display.WorkArea;

        var maxWidth = Math.Max(120, Math.Min(560, work.Width / scale - 80));
        var text = new FormattedText(
            message, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, HintPalette.ToastTypeface, 13,
            Brushes.White, null, TextFormattingMode.Display, scale)
        {
            MaxTextWidth = maxWidth - 36,
            TextAlignment = TextAlignment.Center,
        };
        var bubbleWidth = Math.Ceiling(text.Width) + 36;
        var bubbleHeight = Math.Ceiling(text.Height) + 22;
        bubble.Set(text, bubbleWidth, bubbleHeight);

        var widthPixels = Math.Round((bubbleWidth + 2 * ShadowRoom) * scale);
        var heightPixels = Math.Round((bubbleHeight + 2 * ShadowRoom) * scale);
        var bubbleBottom = work.MaxY - Math.Round(90 * scale);
        Place(new Rect(
            Math.Round(work.MidX - widthPixels / 2),
            bubbleBottom - heightPixels + Math.Round(ShadowRoom * scale),
            widthPixels,
            heightPixels));
        if (!IsVisible) Show();
        BringToFront();
        bubble.InvalidateVisual();
        timer.Start();
    }

    public void Dismiss()
    {
        timer.Stop();
        generation++;
        bubble.BeginAnimation(OpacityProperty, null);
        Hide();
    }

    private void FadeOut()
    {
        timer.Stop();
        var current = generation;
        var fade = new DoubleAnimation(0, new Duration(FadeDuration));
        fade.Completed += (_, _) =>
        {
            // A newer message may have arrived during the fade; it keeps the window.
            if (current == generation) Hide();
        };
        bubble.BeginAnimation(OpacityProperty, fade);
    }

    private sealed class ToastBubble : FrameworkElement
    {
        private FormattedText? text;
        private double width;
        private double height;

        public void Set(FormattedText text, double width, double height)
        {
            this.text = text;
            this.width = width;
            this.height = height;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (text is null) return;
            var box = new WpfRect(ShadowRoom, ShadowRoom, width, height);
            var radius = Math.Min(height / 2, 16);
            for (var layer = 4; layer >= 1; layer--)
            {
                var spread = layer * 1.5;
                var shadow = new WpfRect(box.X - spread, box.Y - spread + 2, box.Width + 2 * spread, box.Height + 2 * spread);
                drawingContext.DrawRoundedRectangle(HintPalette.Solid(Color.FromArgb(16, 0, 0, 0)), null, shadow, radius + spread, radius + spread);
            }
            drawingContext.DrawRoundedRectangle(HintPalette.BarBackground, null, box, radius, radius);
            // Centred text is laid out across its whole maximum width, so it starts left of the box's padding.
            var origin = new WpfPoint(box.X + box.Width / 2 - text.MaxTextWidth / 2, box.Y + 11);
            drawingContext.DrawText(text, origin);
        }
    }
}
