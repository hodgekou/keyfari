// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>Scroll speed, direction, behaviour and keys.</summary>
internal static class ScrollingPane
{
    public static IEnumerable<UIElement> Build(PaneContext context)
    {
        var settings = context.Settings;

        yield return Ui.Card(
            Tr("Speed"),
            Ui.SliderRow(Tr("Scroll speed"), settings.ScrollSpeed, 1, 100, 1, value => $"{value:0}",
                value => context.Update(s => s with { ScrollSpeed = (int)Math.Round(value) })),
            Ui.SliderRow(Tr("Speed with Shift"), settings.DashMultiplier, 0.25, 10, 0.25,
                value => "× " + value.ToString("0.00", CultureInfo.CurrentCulture),
                value => context.Update(s => s with { DashMultiplier = value })));

        yield return Ui.Card(
            Tr("Direction"),
            Ui.ToggleRow(Tr("Reverse horizontal"), null, settings.ReverseHorizontal, on => context.Update(s => s with { ReverseHorizontal = on })),
            Ui.ToggleRow(Tr("Reverse vertical"), null, settings.ReverseVertical, on => context.Update(s => s with { ReverseVertical = on })));

        var arrows = new ComboBox { Width = 180 };
        arrows.Items.Add(new ComboBoxItem { Content = Tr("Select"), Tag = false });
        arrows.Items.Add(new ComboBoxItem { Content = Tr("Scroll"), Tag = true });
        arrows.SelectedIndex = settings.ArrowKeysScroll ? 1 : 0;
        arrows.SelectionChanged += (_, _) =>
        {
            if (arrows.SelectedItem is ComboBoxItem { Tag: bool scroll }) context.Update(s => s with { ArrowKeysScroll = scroll });
        };
        yield return Ui.Card(
            Tr("Behaviour"),
            Ui.Row(Tr("Arrow keys"), Tr("Go to another scroll area, or scroll like the scroll keys"), arrows),
            Ui.ToggleRow(Tr("Show scroll area numbers"), Tr("The number next to the outline, for jumping with 0–9"),
                settings.ShowScrollAreaNumbers, on => context.Update(s => s with { ShowScrollAreaNumbers = on })),
            Ui.SliderRow(Tr("Leave when idle"), settings.ScrollIdleTimeout, 0, 30, 1,
                value => value == 0 ? Tr("Never") : Tr("{0} s", (int)value),
                value => context.Update(s => s with { ScrollIdleTimeout = value })));

        yield return Ui.Card(Tr("Keys"), KeyFields(context));
    }

    /// <summary>
    /// The two sets of scroll keys. They only make sense together, so a change is saved once both
    /// fields hold six different letters; until then the fields say so and the keys in force stay.
    /// </summary>
    private static UIElement KeyFields(PaneContext context)
    {
        TextBox Field(string text, int length) => new()
        {
            Text = text,
            Width = 90,
            MaxLength = length,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 14,
        };
        var scroll = Field(context.Settings.ScrollKeys, 4);
        var halfPage = Field(context.Settings.HalfPageKeys, 2);
        var problem = Ui.Notice(Tr("The six letters must all be different, and G is taken. Until they are, the keys below stay in use."), NoticeKind.Warning);
        problem.Visibility = Visibility.Collapsed;
        var hints = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };

        void FillHints()
        {
            var keys = context.Settings;
            hints.Children.Clear();
            hints.Children.Add(Ui.KeyHint(keys.ScrollKeys.Select(key => key.ToString().ToUpperInvariant()), Tr("Scroll left, down, up, right")));
            hints.Children.Add(Ui.KeyHint(keys.HalfPageKeys.Select(key => key.ToString().ToUpperInvariant()), Tr("Half a page down, up")));
            hints.Children.Add(Ui.KeyHint(["G", "G"], Tr("Top  ·  Shift-G for the bottom")));
            hints.Children.Add(Ui.KeyHint(["Tab"], Tr("Next scroll area  ·  0–9 to jump")));
        }

        void Changed()
        {
            var scrollText = scroll.Text.Trim().ToLowerInvariant();
            var halfPageText = halfPage.Text.Trim().ToLowerInvariant();
            var result = ScrollKeys.Parse(scrollText, halfPageText) is null
                ? SettingsUpdate.Invalid
                : context.Update(s => s with { ScrollKeys = scrollText, HalfPageKeys = halfPageText });
            // A failed save is reported by the context, which builds the pane again with the keys in force.
            problem.Visibility = result == SettingsUpdate.Invalid ? Visibility.Visible : Visibility.Collapsed;
            if (result == SettingsUpdate.Applied) FillHints();
        }
        scroll.TextChanged += (_, _) => Changed();
        halfPage.TextChanged += (_, _) => Changed();
        System.Windows.Automation.AutomationProperties.SetName(scroll, Tr("Scroll keys"));
        System.Windows.Automation.AutomationProperties.SetName(halfPage, Tr("Half-page keys"));
        FillHints();

        var stack = new StackPanel();
        stack.Children.Add(Ui.Row(Tr("Scroll keys"), Tr("Four letters: left, down, up, right"), scroll));
        stack.Children.Add(Ui.Divider());
        stack.Children.Add(Ui.Row(Tr("Half-page keys"), Tr("Two letters: down, up"), halfPage));
        stack.Children.Add(problem);
        stack.Children.Add(Ui.Divider());
        stack.Children.Add(hints);
        return stack;
    }
}
