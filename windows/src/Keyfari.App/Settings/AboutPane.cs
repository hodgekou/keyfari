// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>This project's repository, and the author's other projects in a block of their own.</summary>
internal static class AboutPane
{
    public static IEnumerable<UIElement> Build(PaneContext context)
    {
        yield return Ui.Card(
            ProductCatalog.Own.Name,
            ProductRow(ProductCatalog.Own),
            Ui.Row(Tr("Version {0}", context.App.Updater.CurrentVersion), null, null));

        // A card of its own, so the other projects are not taken for parts of Keyfari.
        yield return Ui.Card(
            Tr("More from hodgekou"),
            [
                .. ProductCatalog.Siblings.Select(ProductRow),
                LinkRow(Tr("All projects by hodgekou"), ProductCatalog.ShortAddress(ProductCatalog.AuthorProfile), ProductCatalog.AuthorProfile),
            ]);
    }

    private static UIElement ProductRow(Product product) => LinkRow(product.Name, Tr(product.Tagline), product.Repository);

    /// <summary>A title and an explanation, with a button that opens the address in the browser.</summary>
    private static UIElement LinkRow(string title, string detail, string address)
    {
        var button = Ui.Button(Tr("View on GitHub"), () => Links.Open(address));
        button.ToolTip = ProductCatalog.ShortAddress(address);
        // Every row has the same button, so a screen reader is told which project each one opens.
        System.Windows.Automation.AutomationProperties.SetName(button, $"{Tr("View on GitHub")}: {title}");
        return Ui.Row(title, detail, button);
    }
}
