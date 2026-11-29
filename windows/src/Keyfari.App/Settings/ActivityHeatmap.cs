// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>A calendar of squares, one a day and one column a week, shaded by how much was clicked that day.</summary>
internal static class ActivityHeatmap
{
    /// <summary>About half a year, which fits the width of the pane.</summary>
    public const int WeekCount = 26;
    private const double Side = 13;
    private const double Gap = 3;

    public static UIElement Build(UsageLedger ledger)
    {
        // The week starts on the day the user's regional settings say, as the Windows calendar does.
        var firstDay = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        var weeks = ledger.Activity(WeekCount, DateOnly.FromDateTime(DateTime.Now), firstDay);
        var busiest = weeks.SelectMany(week => week).OfType<int>().DefaultIfEmpty(0).Max();
        var tint = Ui.ThemeBrush("AccentFillColorDefaultBrush", new SolidColorBrush(Color.FromRgb(56, 148, 107))) is SolidColorBrush accent
            ? accent.Color
            : Color.FromRgb(56, 148, 107);
        var empty = Ui.ThemeBrush("ControlStrokeColorDefaultBrush", new SolidColorBrush(Color.FromArgb(18, 0, 0, 0)));

        var grid = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var week in weeks)
        {
            var column = new StackPanel { Margin = new Thickness(0, 0, Gap, 0) };
            foreach (var clicks in week)
            {
                var square = Square(clicks is { } count ? UsageLedger.ActivityLevel(count, busiest) : null, tint, empty);
                if (clicks is { } value) square.ToolTip = Tr("{0} clicks", value);
                column.Children.Add(square);
            }
            grid.Children.Add(column);
        }

        var legend = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var scale = new StackPanel { Orientation = Orientation.Horizontal };
        scale.Children.Add(LegendText(Tr("Less")));
        for (var level = 0; level <= 4; level++)
        {
            var square = Square(level, tint, empty);
            square.Margin = new Thickness(0, 0, 3, 0);
            scale.Children.Add(square);
        }
        scale.Children.Add(LegendText(Tr("More")));
        DockPanel.SetDock(scale, Dock.Right);
        legend.Children.Add(scale);
        legend.Children.Add(LegendText(Tr("The last {0} weeks, one square a day", weeks.Count)));

        var stack = new StackPanel { Margin = new Thickness(12) };
        stack.Children.Add(grid);
        stack.Children.Add(legend);
        return stack;
    }

    /// <summary>One day. A day that has not come yet keeps its place but shows nothing.</summary>
    private static Rectangle Square(int? level, Color tint, Brush empty) => new()
    {
        Width = Side,
        Height = Side,
        RadiusX = 3,
        RadiusY = 3,
        Margin = new Thickness(0, 0, 0, Gap),
        Fill = level switch
        {
            null => Brushes.Transparent,
            0 => empty,
            _ => new SolidColorBrush(Color.FromArgb((byte)(255 * (0.25 + 0.25 * (level.Value - 1))), tint.R, tint.G, tint.B)),
        },
    };

    private static TextBlock LegendText(string text)
    {
        var block = Ui.Text(text, 10, secondary: true);
        block.VerticalAlignment = VerticalAlignment.Center;
        block.Margin = new Thickness(0, 0, 5, 0);
        return block;
    }
}
