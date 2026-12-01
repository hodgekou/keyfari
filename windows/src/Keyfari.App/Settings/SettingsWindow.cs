// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Keyfari.App;

/// <summary>The settings: a sidebar of panes on the left and the selected pane on the right, as on macOS.</summary>
internal sealed class SettingsWindow : Window
{
    private readonly AppController app;
    private readonly ShortcutCapture capture;
    private readonly ListBox sidebar = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent };
    private readonly TextBlock tagline;
    private readonly ScrollViewer scroller = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private SettingsPane pane = SettingsPane.General;

    public SettingsWindow(AppController app)
    {
        this.app = app;
        capture = new ShortcutCapture(this);
        Width = 860;
        Height = 680;
        MinWidth = 720;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var side = new DockPanel { Margin = new Thickness(12, 16, 12, 12) };
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 16) };
        if (Brand.Image() is { } image) brand.Children.Add(new Image { Source = image, Width = 40, Height = 40, Margin = new Thickness(0, 0, 10, 0) });
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(Ui.Text("Keyfari", 15, weight: FontWeights.Bold));
        tagline = Ui.Text("", 11, secondary: true);
        names.Children.Add(tagline);
        brand.Children.Add(names);
        DockPanel.SetDock(brand, Dock.Top);
        side.Children.Add(brand);
        side.Children.Add(sidebar);
        var sideBackground = new Border { Child = side };
        sideBackground.SetResourceReference(Border.BackgroundProperty, "LayerOnMicaBaseAltFillColorDefaultBrush");
        root.Children.Add(sideBackground);

        Grid.SetColumn(scroller, 1);
        root.Children.Add(scroller);
        Content = root;

        foreach (var candidate in Enum.GetValues<SettingsPane>()) sidebar.Items.Add(new ListBoxItem { Tag = candidate, Padding = new Thickness(8, 6, 8, 6) });
        sidebar.SelectionChanged += (_, _) =>
        {
            if (sidebar.SelectedItem is ListBoxItem { Tag: SettingsPane selected } && selected != pane)
            {
                pane = selected;
                capture.Stop();
                Rebuild(keepScroll: false);
            }
        };

        L10n.LanguageChanged += DeferredLanguageChange;
        app.Store.Changed += StoreChanged;
        app.RefusedShortcutsChanged += RefusedShortcutsChanged;
        app.UsageChanged += UsageChanged;
        app.LabelStore.Changed += LabelsChanged;
        app.GitHubStar.StateChanged += GitHubStarChanged;
        Closed += (_, _) =>
        {
            L10n.LanguageChanged -= DeferredLanguageChange;
            app.Store.Changed -= StoreChanged;
            app.RefusedShortcutsChanged -= RefusedShortcutsChanged;
            app.UsageChanged -= UsageChanged;
            app.LabelStore.Changed -= LabelsChanged;
            app.GitHubStar.StateChanged -= GitHubStarChanged;
            capture.Dispose();
        };

        LanguageChanged();
        sidebar.SelectedIndex = 0;
    }

    /// <summary>
    /// The language is usually changed from the picker in this window; the rebuild waits until the
    /// picker's own event is over, rather than removing the picker while it still runs.
    /// </summary>
    private void DeferredLanguageChange() => Dispatcher.InvokeAsync(LanguageChanged);

    /// <summary>Every text in the new language at once, as the macOS window does by rebuilding.</summary>
    private void LanguageChanged()
    {
        Title = Tr("Keyfari Settings");
        tagline.Text = Tr("Keyboard navigation");
        foreach (ListBoxItem item in sidebar.Items)
        {
            var itemPane = (SettingsPane)item.Tag;
            var glyph = new TextBlock { Text = itemPane.Glyph(), FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15, Width = 26, VerticalAlignment = VerticalAlignment.Center };
            var label = new TextBlock { Text = Tr(itemPane.Title()), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(glyph);
            row.Children.Add(label);
            item.Content = row;
            System.Windows.Automation.AutomationProperties.SetName(item, label.Text);
        }
        Rebuild(keepScroll: true);
    }

    private void StoreChanged(SettingsChange change)
    {
        // Changes made in this window are already on screen; others, such as an import or the
        // welcome guide, are not.
        if (change.Origin != this) Rebuild(keepScroll: true);
    }

    private void RefusedShortcutsChanged()
    {
        if (pane == SettingsPane.General) Rebuild(keepScroll: true);
    }

    private void UsageChanged()
    {
        if (pane == SettingsPane.Stats) Rebuild(keepScroll: true);
    }

    private void LabelsChanged()
    {
        // Not while a label is being typed: the draft would be lost.
        if (pane == SettingsPane.Hints && !scroller.IsKeyboardFocusWithin) Rebuild(keepScroll: true);
    }

    private void GitHubStarChanged()
    {
        if (pane == SettingsPane.About) Rebuild(keepScroll: true);
    }

    private void Rebuild(bool keepScroll)
    {
        var offset = scroller.VerticalOffset;
        var context = new PaneContext(app, this, capture, () => Rebuild(keepScroll: true));

        var content = new StackPanel { Margin = new Thickness(28, 24, 28, 28), MaxWidth = Ui.ContentWidth + 120, HorizontalAlignment = HorizontalAlignment.Stretch };
        content.Children.Add(Ui.Text(Tr(pane.Title()), 26, weight: FontWeights.SemiBold));
        var subtitle = Ui.Text(Tr(pane.Subtitle()), 12, secondary: true);
        subtitle.Margin = new Thickness(0, 2, 0, 20);
        content.Children.Add(subtitle);
        foreach (var element in pane switch
        {
            SettingsPane.General => GeneralPane.Build(context),
            SettingsPane.Hints => HintsPane.Build(context),
            SettingsPane.Scrolling => ScrollingPane.Build(context),
            SettingsPane.About => AboutPane.Build(context),
            _ => StatsPane.Build(context),
        })
        {
            content.Children.Add(element);
        }
        scroller.Content = content;
        if (keepScroll) Dispatcher.InvokeAsync(() => scroller.ScrollToVerticalOffset(offset), DispatcherPriority.Loaded);
        else scroller.ScrollToTop();
    }
}
