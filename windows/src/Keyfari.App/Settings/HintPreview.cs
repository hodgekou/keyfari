// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>A few labels drawn the way the overlay draws them, so a change of theme or size shows at once.</summary>
internal static class HintPreview
{
    /// <summary>The bright colours of the vivid theme, the same as on macOS.</summary>
    private static readonly Color[] Palette =
    [
        Color.FromRgb(59, 130, 245),   // blue
        Color.FromRgb(140, 92, 245),   // violet
        Color.FromRgb(237, 71, 153),   // pink
        Color.FromRgb(245, 115, 23),   // orange
        Color.FromRgb(15, 166, 120),   // green
        Color.FromRgb(8, 153, 191),    // teal
    ];

    /// <summary>The background, text and border of one label. In the vivid theme the colour follows the first letter.</summary>
    public static (Color Background, Color Foreground, Color Border) Colors(HintTheme theme, string label) => theme switch
    {
        HintTheme.Yellow => (Color.FromRgb(255, 214, 77), System.Windows.Media.Colors.Black, Color.FromArgb(230, 51, 51, 51)),
        HintTheme.Dark => (Color.FromArgb(242, 33, 33, 33), System.Windows.Media.Colors.White, Color.FromArgb(115, 255, 255, 255)),
        HintTheme.Light => (Color.FromArgb(247, 250, 250, 250), System.Windows.Media.Colors.Black, Color.FromArgb(230, 51, 51, 51)),
        _ => (Palette[(label.Length == 0 ? 0 : label[0]) % Palette.Length], System.Windows.Media.Colors.White, Color.FromArgb(89, 255, 255, 255)),
    };

    public static string Name(HintTheme theme) => theme switch
    {
        HintTheme.Yellow => "Yellow",
        HintTheme.Dark => "Dark",
        HintTheme.Light => "Light",
        _ => "Vivid",
    };

    /// <summary>Draws the sample labels into <paramref name="panel"/>, replacing what was there.</summary>
    public static void Fill(Panel panel, Settings settings)
    {
        panel.Children.Clear();
        foreach (var text in new[] { "S", "A", "D", "FJ", "KL" })
        {
            panel.Children.Add(Label(text, settings.HintTheme, settings.HintFontSize, settings.HintCornerRadius));
        }
    }

    public static Border Label(string text, HintTheme theme, double fontSize, double cornerRadius)
    {
        var (background, foreground, border) = Colors(theme, text);
        return new Border
        {
            Background = new SolidColorBrush(background),
            BorderBrush = new SolidColorBrush(border),
            BorderThickness = new Thickness(0.5),
            CornerRadius = new CornerRadius(cornerRadius),
            Padding = new Thickness(fontSize * 0.35, fontSize * 0.1, fontSize * 0.35, fontSize * 0.15),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = text,
                FontSize = fontSize,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(foreground),
            },
        };
    }
}
