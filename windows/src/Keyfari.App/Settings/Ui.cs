// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Keyfari.App;

internal enum NoticeKind
{
    Info,
    Warning,
    Error,
}

/// <summary>
/// The building blocks of the settings and the welcome guide: cards of rows, as in the macOS
/// version. The panes are built in code and rebuilt as a whole when the language changes, which
/// is how the macOS version gets every text into the new language at once.
/// </summary>
/// <remarks>
/// Colours come from the Fluent theme by resource key. A key the theme does not define leaves
/// the default colour, so nothing breaks on a system where the theme is not available.
/// </remarks>
internal static class Ui
{
    public const double ContentWidth = 560;

    public static TextBlock Text(string text, double size = 13, bool secondary = false, FontWeight? weight = null)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
        };
        block.SetResourceReference(TextBlock.ForegroundProperty, secondary ? "TextFillColorSecondaryBrush" : "TextFillColorPrimaryBrush");
        return block;
    }

    /// <summary>A titled group of rows with a thin line between them. Null rows are left out.</summary>
    public static FrameworkElement Card(string title, params UIElement?[] rows)
    {
        var header = Text(title.ToUpper(System.Globalization.CultureInfo.CurrentCulture), 11, secondary: true, FontWeights.SemiBold);
        header.Margin = new Thickness(4, 0, 0, 6);

        var stack = new StackPanel();
        var first = true;
        foreach (var row in rows.OfType<UIElement>())
        {
            if (!first) stack.Children.Add(Divider());
            stack.Children.Add(row);
            first = false;
        }
        var body = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Child = stack,
        };
        body.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        body.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");

        var card = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
        card.Children.Add(header);
        card.Children.Add(body);
        return card;
    }

    public static UIElement Divider()
    {
        var line = new Border { Height = 1, Margin = new Thickness(12, 0, 12, 0) };
        line.SetResourceReference(Border.BackgroundProperty, "CardStrokeColorDefaultBrush");
        return line;
    }

    /// <summary>A title, an optional explanation under it, and a control on the right.</summary>
    public static FrameworkElement Row(string title, string? detail, UIElement? control)
    {
        var grid = new Grid { Margin = new Thickness(12, 9, 12, 9) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        texts.Children.Add(Text(title));
        if (!string.IsNullOrEmpty(detail))
        {
            var secondary = Text(detail, 11, secondary: true);
            secondary.Margin = new Thickness(0, 2, 0, 0);
            texts.Children.Add(secondary);
        }
        grid.Children.Add(texts);

        if (control is not null)
        {
            if (control is FrameworkElement element)
            {
                element.VerticalAlignment = VerticalAlignment.Center;
                // Screen readers announce the control by the row's title.
                if (string.IsNullOrEmpty(AutomationProperties.GetName(element))) AutomationProperties.SetName(element, title);
            }
            Grid.SetColumn(control, 1);
            grid.Children.Add(control);
        }
        return grid;
    }

    public static FrameworkElement ToggleRow(string title, string? detail, bool isOn, Action<bool> changed)
    {
        var box = new CheckBox { IsChecked = isOn, MinWidth = 0 };
        box.Click += (_, _) => changed(box.IsChecked == true);
        return Row(title, detail, box);
    }

    public static FrameworkElement SliderRow(
        string title, double value, double minimum, double maximum, double step, Func<double, string> format, Action<double> changed)
    {
        var label = Text(format(value), 12, secondary: true);
        label.Width = 64;
        label.TextAlignment = TextAlignment.Right;
        label.VerticalAlignment = VerticalAlignment.Center;
        var slider = new Slider
        {
            Minimum = minimum,
            Maximum = maximum,
            Value = Math.Clamp(value, minimum, maximum),
            TickFrequency = step,
            SmallChange = step,
            LargeChange = step * 4,
            IsSnapToTickEnabled = true,
            Width = 200,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(slider, title);
        slider.ValueChanged += (_, e) =>
        {
            label.Text = format(e.NewValue);
            changed(e.NewValue);
        };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(slider);
        panel.Children.Add(label);
        return Row(title, null, panel);
    }

    /// <summary>A sentence that explains or warns, inside a card or under a field.</summary>
    public static TextBlock Notice(string text, NoticeKind kind = NoticeKind.Info)
    {
        var block = Text(text, 12, secondary: kind == NoticeKind.Info);
        block.Margin = new Thickness(12, 8, 12, 8);
        if (kind != NoticeKind.Info)
        {
            block.SetResourceReference(TextBlock.ForegroundProperty, kind == NoticeKind.Warning ? "SystemFillColorCautionBrush" : "SystemFillColorCriticalBrush");
            block.Text = "⚠ " + text;
        }
        return block;
    }

    public static Button Button(string text, Action click, bool isAccent = false)
    {
        var button = new Button { Content = text, Padding = new Thickness(12, 4, 12, 4), MinWidth = 72 };
        if (isAccent) button.SetResourceReference(FrameworkElement.StyleProperty, "AccentButtonStyle");
        button.Click += (_, _) => click();
        return button;
    }

    public static StackPanel Horizontal(params UIElement[] children)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var child in children)
        {
            if (child is FrameworkElement element && panel.Children.Count > 0) element.Margin = new Thickness(8, 0, 0, 0);
            panel.Children.Add(child);
        }
        return panel;
    }

    /// <summary>One key of a shortcut, drawn like a key cap.</summary>
    public static Border Keycap(string text)
    {
        var cap = new Border
        {
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(7, 2, 7, 3),
            Margin = new Thickness(0, 0, 4, 0),
            MinWidth = 26,
            Child = new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
            },
        };
        cap.SetResourceReference(Border.BackgroundProperty, "ControlFillColorDefaultBrush");
        cap.SetResourceReference(Border.BorderBrushProperty, "ControlStrokeColorDefaultBrush");
        return cap;
    }

    public static StackPanel Keycaps(IEnumerable<string> parts)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var part in parts) panel.Children.Add(Keycap(part));
        return panel;
    }

    /// <summary>Key caps followed by what they do.</summary>
    public static FrameworkElement KeyHint(IEnumerable<string> keys, string text)
    {
        var panel = Keycaps(keys);
        panel.Margin = new Thickness(12, 4, 12, 4);
        var description = Text(text, 12, secondary: true);
        description.VerticalAlignment = VerticalAlignment.Center;
        description.Margin = new Thickness(6, 0, 0, 0);
        panel.Children.Add(description);
        return panel;
    }

    /// <summary>A short text in a rounded frame, such as "Chosen" next to a label.</summary>
    public static Border Pill(string text)
    {
        var pill = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(8, 1, 8, 2),
            BorderThickness = new Thickness(1),
            Child = Text(text, 11, secondary: true),
        };
        pill.SetResourceReference(Border.BorderBrushProperty, "AccentFillColorDefaultBrush");
        return pill;
    }

    /// <summary>A brush from the current theme, or <paramref name="fallback"/> where the theme has none.</summary>
    public static Brush ThemeBrush(string key, Brush fallback) =>
        Application.Current?.TryFindResource(key) as Brush ?? fallback;
}
