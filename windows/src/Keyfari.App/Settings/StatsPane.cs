// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>What the modes did, counted on this computer only.</summary>
internal static class StatsPane
{
    private const int TopAppCount = 10;

    public static IEnumerable<UIElement> Build(PaneContext context)
    {
        yield return Ui.Card(
            Tr("Usage statistics"),
            Ui.ToggleRow(Tr("Enable usage statistics"), Tr("Counts stay on this computer and are never sent anywhere"),
                context.Settings.UsageStatisticsEnabled, on =>
                {
                    if (context.Update(s => s with { UsageStatisticsEnabled = on }) == SettingsUpdate.Applied) context.Rebuild();
                }));

        if (!context.Settings.UsageStatisticsEnabled)
        {
            yield return Ui.Notice(Tr("Statistics are off, so nothing is recorded. When they are on, only aggregate counts are stored, on this computer."));
            yield break;
        }

        var ledger = context.App.Usage.Ledger;
        var today = DateOnly.FromDateTime(DateTime.Now);

        var timeSaved = Ui.Text(TimeSavedText(ledger.TotalActions), 28, weight: FontWeights.Bold);
        timeSaved.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
        var across = Ui.Text(Tr("Across {0} keyboard actions", ledger.TotalActions), 11, secondary: true);
        var saved = new StackPanel { Margin = new Thickness(12) };
        saved.Children.Add(timeSaved);
        saved.Children.Add(across);
        yield return Ui.Card(Tr("Time saved"), saved);

        var metrics = new UniformGrid { Columns = 4, Margin = new Thickness(12) };
        metrics.Children.Add(Metric(Tr("Total clicks"), ledger.TotalClicks));
        metrics.Children.Add(Metric(Tr("Current streak"), ledger.CurrentStreak(today)));
        metrics.Children.Add(Metric(Tr("Longest streak"), ledger.LongestStreak()));
        metrics.Children.Add(Metric(Tr("Active days"), ledger.ActiveDays));
        yield return Ui.Card(Tr("Activity"), metrics, ActivityHeatmap.Build(ledger));

        var apps = ledger.AppsByClicks.Take(TopAppCount).ToList();
        yield return apps.Count == 0
            ? Ui.Card(Tr("Top apps"), Ui.Notice(Tr("No clicks recorded yet")))
            : Ui.Card(Tr("Top apps"), apps.Select(app => (UIElement?)Ui.Row(app.AppId, null, Ui.Text(Tr("{0} clicks", app.Clicks), 12, secondary: true))).ToArray());

        var clear = Ui.Button(Tr("Clear statistics"), () =>
        {
            var confirmed = Dialogs.Confirm(context.Window, Tr("Clear the statistics?"), Tr("All counts and streaks start again from zero."), Tr("Clear"), Tr("Cancel"));
            if (!confirmed) return;
            context.App.Usage.Clear();
            context.Rebuild();
        });
        clear.HorizontalAlignment = HorizontalAlignment.Left;
        yield return clear;
    }

    private static string TimeSavedText(int actions)
    {
        var parts = TimeSaved.PartsFor(actions);
        if (parts.Hours > 0) return Tr("{0} h {1} min", parts.Hours, parts.Minutes);
        if (parts.Minutes > 0) return Tr("{0} min {1} s", parts.Minutes, parts.Seconds);
        return Tr("{0} s", parts.Seconds);
    }

    private static UIElement Metric(string title, int value)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        stack.Children.Add(Ui.Text(value.ToString("N0", CultureInfo.CurrentCulture), 20, weight: FontWeights.Bold));
        stack.Children.Add(Ui.Text(title, 10, secondary: true));
        return stack;
    }
}
