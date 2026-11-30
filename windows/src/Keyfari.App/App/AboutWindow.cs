// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>What Keyfari is, its version and the address of its repository, as the About panel shows them on macOS.</summary>
internal sealed class AboutWindow : Window
{
    private readonly string version;

    public AboutWindow(string version)
    {
        this.version = version;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        // The language can change in the settings while this window is open.
        L10n.LanguageChanged += Rebuild;
        Closed += (_, _) => L10n.LanguageChanged -= Rebuild;
        Rebuild();
    }

    /// <summary>Every text in the current language at once, as the settings window does by rebuilding.</summary>
    private void Rebuild()
    {
        Title = Tr("About Keyfari");

        var content = new StackPanel { Margin = new Thickness(32, 28, 32, 24), Width = 300 };
        if (Brand.Image() is { } image)
        {
            content.Children.Add(new Image { Source = image, Width = 72, Height = 72, Margin = new Thickness(0, 0, 0, 12), HorizontalAlignment = HorizontalAlignment.Center });
        }
        content.Children.Add(Centered(Ui.Text(ProductCatalog.Own.Name, 20, weight: FontWeights.Bold)));
        content.Children.Add(Centered(Ui.Text(Tr("Version {0}", version), 12, secondary: true)));

        var tagline = Centered(Ui.Text(Tr(ProductCatalog.Own.Tagline), 12));
        tagline.Margin = new Thickness(0, 14, 0, 10);
        content.Children.Add(tagline);

        var link = new Hyperlink(new Run(ProductCatalog.ShortAddress(ProductCatalog.Own.Repository)));
        link.Click += (_, _) => Links.Open(ProductCatalog.Own.Repository);
        var address = Centered(new TextBlock { FontSize = 12 });
        address.Inlines.Add(link);
        System.Windows.Automation.AutomationProperties.SetName(address, Tr("GitHub Repository"));
        content.Children.Add(address);

        var close = Ui.Button(Tr("OK"), Close, isAccent: true);
        close.IsDefault = true;
        close.IsCancel = true;
        close.HorizontalAlignment = HorizontalAlignment.Center;
        close.Margin = new Thickness(0, 22, 0, 0);
        content.Children.Add(close);

        Content = content;
        close.Loaded += (_, _) => close.Focus();
    }

    private static TextBlock Centered(TextBlock block)
    {
        block.TextAlignment = TextAlignment.Center;
        block.HorizontalAlignment = HorizontalAlignment.Center;
        return block;
    }
}
