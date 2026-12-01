// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using System.Windows.Controls;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>
/// The guide shown on the first launch: learn the shortcuts, then pick the options. Windows asks
/// for no permission, so the macOS step that grants one is left out (design doc, section 6).
/// </summary>
internal sealed class WelcomeWindow : Window
{
    private const int StepCount = 2;

    private readonly SettingsStore store;
    private int step;

    public WelcomeWindow(SettingsStore store)
    {
        this.store = store;
        Width = 600;
        Height = 560;
        ResizeMode = ResizeMode.CanMinimize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        L10n.LanguageChanged += Rebuild;
        store.Changed += StoreChanged;
        Closed += (_, _) =>
        {
            L10n.LanguageChanged -= Rebuild;
            store.Changed -= StoreChanged;
        };
        Rebuild();
    }

    private void StoreChanged(SettingsChange change)
    {
        // A shortcut changed in the settings shows here too.
        if (change.Origin != this) Rebuild();
    }

    private void Rebuild()
    {
        Title = Tr("Welcome to Keyfari");

        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
        if (Brand.Image() is { } image) header.Children.Add(new Image { Source = image, Width = 54, Height = 54, Margin = new Thickness(0, 0, 12, 0) });
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(Ui.Text(Tr("Welcome to Keyfari"), 22, weight: FontWeights.Bold));
        titles.Children.Add(Ui.Text(Tr("Step {0} of {1}", step + 1, StepCount), 12, secondary: true));
        header.Children.Add(titles);

        var body = new StackPanel();
        foreach (var element in step == 0 ? Shortcuts() : Options()) body.Children.Add(element);

        var buttons = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = false };
        if (step > 0)
        {
            var back = Ui.Button(Tr("Back"), () => Go(step - 1));
            DockPanel.SetDock(back, Dock.Left);
            buttons.Children.Add(back);
        }
        var next = step < StepCount - 1 ? Ui.Button(Tr("Continue"), () => Go(step + 1), isAccent: true) : Ui.Button(Tr("Done"), Close, isAccent: true);
        next.IsDefault = true;
        DockPanel.SetDock(next, Dock.Right);
        buttons.Children.Add(next);

        var layout = new DockPanel { Margin = new Thickness(28) };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(header);
        layout.Children.Add(buttons);
        layout.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = layout;
    }

    private void Go(int newStep)
    {
        step = Math.Clamp(newStep, 0, StepCount - 1);
        Rebuild();
    }

    private IEnumerable<UIElement> Shortcuts()
    {
        var settings = store.Settings;
        yield return Paragraph(Tr("Three shortcuts do the work. Try them in any other application once this window is closed."));
        yield return Ui.Card(
            Tr("Shortcuts"),
            ShortcutRow(Tr("Show hints"), Tr("Every button, link and menu item gets a label. Type the label to click"), settings.HintShortcut),
            ShortcutRow(Tr("Search"), Tr("Type part of an element's text, then Enter"), settings.SearchShortcut),
            ShortcutRow(Tr("Scroll mode"), Tr("Scroll with the keyboard; Esc leaves"), settings.ScrollShortcut));
        yield return Ui.Notice(Tr("On the last letter of a label, hold Shift for a right click, Alt for a double click, Ctrl to click with Ctrl held. Esc always leaves."));
    }

    private IEnumerable<UIElement> Options()
    {
        var settings = store.Settings;
        yield return Paragraph(Tr("A few choices. All of them can be changed later in the settings."));
        yield return Ui.Card(
            Tr("Startup"),
            Ui.ToggleRow(Tr("Launch at login"), Tr("Start Keyfari when you sign in to Windows"), settings.LaunchAtLogin,
                on => Update(s => s with { LaunchAtLogin = on })),
            Ui.ToggleRow(
                Tr("Check for updates"),
                Tr("Checks daily and prepares the latest update in the background. Only installs after you confirm"),
                settings.UpdateCheckEnabled,
                on => Update(s => s with { UpdateCheckEnabled = on })));
        yield return Ui.Notice(Tr("Keyfari lives in the notification area, next to the clock. Its menu opens the settings and this guide again."));
    }

    /// <summary>
    /// Stores a choice made here. Only check boxes call it, and their values are always valid; when
    /// the file cannot be written the guide is built again, so the box shows the value in force, and
    /// a message says why. Both wait until the click is over.
    /// </summary>
    private void Update(Func<Settings, Settings> change)
    {
        if (store.TryUpdate(change, this) != SettingsUpdate.NotSaved) return;
        Dispatcher.InvokeAsync(() =>
        {
            Rebuild();
            Dialogs.Inform(this, Tr("The settings could not be saved."), Tr("The disk may be full, or Keyfari may not be allowed to write to its folder. Nothing was changed."));
        });
    }

    private static TextBlock Paragraph(string text)
    {
        var block = Ui.Text(text, 13);
        block.Margin = new Thickness(0, 0, 0, 14);
        return block;
    }

    private static FrameworkElement ShortcutRow(string title, string detail, Shortcut shortcut) =>
        Ui.Row(title, detail, Ui.Keycaps(shortcut.DisplayParts));
}
