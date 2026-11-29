// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>The remembered labels, most used first and grouped by application. Each can be given another label or forgotten.</summary>
internal static class StableLabelsList
{
    /// <summary>More rows than this would make the pane slow to open; the most used ones are shown.</summary>
    private const int RowLimit = 150;

    public static UIElement Build(PaneContext context)
    {
        var labels = context.App.LabelStore;
        var entries = labels.Book.ByUse;
        var shown = entries.Take(RowLimit).ToList();
        // Applications in the order of their most used label.
        var appIds = shown.Select(entry => entry.AppId).Distinct().ToList();

        var stack = new StackPanel();
        stack.Children.Add(Ui.Notice(Tr("When you click something by its label, Keyfari remembers that label and shows it again next time. The most used come first. Type other letters into a field and press Enter to choose the label yourself.")));
        var problem = Ui.Notice("", NoticeKind.Warning);
        problem.Visibility = Visibility.Collapsed;
        stack.Children.Add(problem);

        if (shown.Count == 0)
        {
            stack.Children.Add(Ui.Divider());
            stack.Children.Add(Ui.Notice(Tr("No labels remembered yet")));
            return stack;
        }

        foreach (var appId in appIds)
        {
            stack.Children.Add(Ui.Divider());
            var heading = Ui.Text(appId, 12, weight: FontWeights.SemiBold);
            heading.Margin = new Thickness(12, 10, 12, 4);
            stack.Children.Add(heading);
            foreach (var entry in shown.Where(entry => entry.AppId == appId)) stack.Children.Add(Row(context, entry, problem));
        }

        stack.Children.Add(Ui.Divider());
        var footer = new DockPanel { Margin = new Thickness(12) };
        var forget = Ui.Button(Tr("Forget all labels"), () =>
        {
            var confirmed = Dialogs.Confirm(context.Window, Tr("Forget all labels?"), Tr("Every remembered and chosen label is removed."), Tr("Forget All"), Tr("Cancel"));
            if (!confirmed) return;
            labels.Book.RemoveAll();
            SaveLabels(context);
            context.Rebuild();
        });
        DockPanel.SetDock(forget, Dock.Right);
        footer.Children.Add(forget);
        if (entries.Count > shown.Count)
        {
            var more = Ui.Text(Tr("{0} more labels are remembered", entries.Count - shown.Count), 11, secondary: true);
            more.VerticalAlignment = VerticalAlignment.Center;
            footer.Children.Add(more);
        }
        else
        {
            footer.Children.Add(new Border());
        }
        stack.Children.Add(footer);
        return stack;
    }

    /// <summary>
    /// Writes the labels after a change made here, and says so when that failed. The change stays in
    /// memory then, as with the labels the modes remember, so the list built again still shows it.
    /// </summary>
    private static void SaveLabels(PaneContext context)
    {
        if (context.App.LabelStore.Save()) return;
        Dialogs.Inform(
            context.Window,
            Tr("The labels could not be saved."),
            Tr("The disk may be full, or Keyfari may not be allowed to write to its folder. The change lasts until Keyfari quits."));
    }

    private static UIElement Row(PaneContext context, StableLabelEntry entry, TextBlock problem)
    {
        var labels = context.App.LabelStore;
        var field = new TextBox
        {
            Text = entry.Label,
            Width = 64,
            MaxLength = StableLabels.MaximumCustomLength,
            CharacterCasing = CharacterCasing.Upper,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        System.Windows.Automation.AutomationProperties.SetName(field, entry.Title);
        var save = Ui.Button(Tr("Save"), () => { }, isAccent: true);
        save.Visibility = Visibility.Collapsed;

        void Save()
        {
            var label = StableLabels.NormalizedCustomLabel(field.Text);
            if (label == entry.Label)
            {
                save.Visibility = Visibility.Collapsed;
                return;
            }
            var alphabet = context.Settings.HintAlphabet;
            switch (labels.Book.SetCustomLabel(label, entry.Id, alphabet))
            {
                case null:
                    problem.Visibility = Visibility.Collapsed;
                    SaveLabels(context);
                    // Focus leaves the field first, or the refresh after saving would wait for it.
                    Keyboard.ClearFocus();
                    context.Rebuild();
                    break;
                case { Kind: CustomLabelProblemKind.Empty }:
                    // Nothing typed: back to the label it has.
                    field.Text = entry.Label;
                    problem.Visibility = Visibility.Collapsed;
                    break;
                case { Kind: CustomLabelProblemKind.Conflicts } conflict:
                    ShowProblem(Tr("{0} is not saved: it would clash with the label {1} chosen for another element of this application.", label, conflict.ConflictingLabel ?? ""));
                    break;
                default:
                    ShowProblem(Tr("{0} is not saved: a label may only use your label characters, {1}.", label, alphabet.ToUpperInvariant()));
                    break;
            }
        }

        void ShowProblem(string text)
        {
            problem.Text = "⚠ " + text;
            problem.Visibility = Visibility.Visible;
        }

        save.Click += (_, _) => Save();
        field.TextChanged += (_, _) =>
            save.Visibility = StableLabels.NormalizedCustomLabel(field.Text) != entry.Label ? Visibility.Visible : Visibility.Collapsed;
        field.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Save();
        };

        var remove = Ui.Button(Tr("Remove"), () =>
        {
            labels.Book.Remove(entry.Id);
            SaveLabels(context);
            context.Rebuild();
        });

        var grid = new Grid { Margin = new Thickness(12, 4, 12, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = Ui.Text(entry.Title, 12);
        title.TextWrapping = TextWrapping.NoWrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.VerticalAlignment = VerticalAlignment.Center;
        var middle = new DockPanel { Margin = new Thickness(10, 0, 10, 0) };
        if (entry.IsCustom)
        {
            var chosen = Ui.Pill(Tr("Chosen"));
            chosen.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(chosen, Dock.Right);
            middle.Children.Add(chosen);
        }
        middle.Children.Add(title);

        var uses = Ui.Text(entry.UseCount == 1 ? Tr("Used once") : Tr("Used {0} times", entry.UseCount), 11, secondary: true);
        uses.VerticalAlignment = VerticalAlignment.Center;
        var right = Ui.Horizontal(uses, save, remove);

        grid.Children.Add(field);
        Grid.SetColumn(middle, 1);
        grid.Children.Add(middle);
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        return grid;
    }
}
