// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>How labels look and behave, and the labels Keyfari remembers.</summary>
internal static class HintsPane
{
    public static IEnumerable<UIElement> Build(PaneContext context)
    {
        var settings = context.Settings;

        var preview = new WrapPanel { Margin = new Thickness(16), VerticalAlignment = VerticalAlignment.Center };
        HintPreview.Fill(preview, settings);
        var previewFrame = new Border
        {
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 0, 0, 18),
            MinHeight = 70,
            Child = preview,
            // A light, busy-looking backdrop, like the windows the labels appear over.
            Background = new LinearGradientBrush(Color.FromRgb(236, 241, 255), Color.FromRgb(250, 237, 250), 0),
        };
        yield return previewFrame;
        void Changed(Func<Settings, Settings> change)
        {
            if (context.Update(change) == SettingsUpdate.Applied) HintPreview.Fill(preview, context.Settings);
        }

        yield return Ui.Card(
            Tr("Appearance"),
            Ui.Row(Tr("Theme"), null, ThemePicker(context, Changed)),
            Ui.SliderRow(Tr("Label size"), settings.HintFontSize, 8, 32, 1, value => $"{value:0} pt",
                value => Changed(s => s with { HintFontSize = value })),
            Ui.SliderRow(Tr("Corner radius"), settings.HintCornerRadius, 0, 10, 1, value => $"{value:0} pt",
                value => Changed(s => s with { HintCornerRadius = value })));

        yield return Ui.Card(Tr("Label characters"), AlphabetField(context));

        yield return Ui.Card(
            Tr("Behaviour"),
            Ui.ToggleRow(Tr("Label all visible windows"), Tr("Not only the focused one. Windows on other displays get longer labels"),
                settings.HintAllWindows, on => context.Update(s => s with { HintAllWindows = on })),
            Ui.ToggleRow(Tr("Label the taskbar"), Tr("The buttons on the taskbar get labels"),
                settings.HintTaskbar, on => context.Update(s => s with { HintTaskbar = on })),
            Ui.ToggleRow(Tr("Chain clicks"), Tr("Stay in the mode after a click, until Esc or a text field"),
                settings.ChainClicks, on => context.Update(s => s with { ChainClicks = on })));

        yield return Ui.Card(
            Tr("Stable labels"),
            Ui.ToggleRow(Tr("Keep labels stable"), Tr("An element keeps the label it had when you last clicked it"),
                settings.StableLabels, on => context.Update(s => s with { StableLabels = on })));

        yield return Ui.Card(Tr("Remembered labels"), StableLabelsList.Build(context));
    }

    private static ComboBox ThemePicker(PaneContext context, Action<Func<Settings, Settings>> changed)
    {
        var picker = new ComboBox { Width = 180 };
        foreach (var theme in Enum.GetValues<HintTheme>())
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(HintPreview.Label("A", theme, 11, 4));
            row.Children.Add(new TextBlock { Text = Tr(HintPreview.Name(theme)), VerticalAlignment = VerticalAlignment.Center });
            picker.Items.Add(new ComboBoxItem { Content = row, Tag = theme });
            System.Windows.Automation.AutomationProperties.SetName((ComboBoxItem)picker.Items[^1], Tr(HintPreview.Name(theme)));
            if (theme == context.Settings.HintTheme) picker.SelectedIndex = picker.Items.Count - 1;
        }
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedItem is ComboBoxItem { Tag: HintTheme theme }) changed(s => s with { HintTheme = theme });
        };
        return picker;
    }

    /// <summary>
    /// The label characters. What is typed is saved only once it is a usable alphabet; until then
    /// the field says what is wrong, and the characters in force stay in use.
    /// </summary>
    private static UIElement AlphabetField(PaneContext context)
    {
        var field = new TextBox
        {
            Text = context.Settings.HintAlphabet,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 14,
            MaxLength = 64,
        };
        System.Windows.Automation.AutomationProperties.SetName(field, Tr("Label characters"));
        var help = Ui.Text(Tr("Letters used for labels. Home-row keys first keeps your fingers still."), 11, secondary: true);
        help.Margin = new Thickness(0, 6, 0, 0);
        var problem = Ui.Notice("", NoticeKind.Warning);
        problem.Margin = new Thickness(0, 6, 0, 0);
        problem.Visibility = Visibility.Collapsed;

        field.TextChanged += (_, _) =>
        {
            var alphabet = field.Text.Trim().ToLowerInvariant();
            var result = context.Update(s => s with { HintAlphabet = alphabet });
            // A failed save is reported by the context, which builds the pane again with the characters in force.
            if (result == SettingsUpdate.Applied)
            {
                problem.Visibility = Visibility.Collapsed;
                help.Visibility = Visibility.Visible;
            }
            else if (result == SettingsUpdate.Invalid)
            {
                problem.Text = "⚠ " + Tr("Needs at least {0} different letters. Using {1} for now.",
                    HintLabelGenerator.MinimumAlphabetSize, context.Settings.HintAlphabet);
                problem.Visibility = Visibility.Visible;
                help.Visibility = Visibility.Collapsed;
            }
        };

        var stack = new StackPanel { Margin = new Thickness(12) };
        stack.Children.Add(field);
        stack.Children.Add(help);
        stack.Children.Add(problem);
        return stack;
    }
}
