// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Core;
using Forms = System.Windows.Forms;

namespace Keyfari.App;

/// <summary>
/// The icon in the notification area and its menu. WinForms provides the only notification area
/// icon that ships with .NET; it runs on the WPF thread, whose message loop serves it too.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon icon;
    private readonly Forms.ToolStripMenuItem settingsItem;
    private readonly Forms.ToolStripMenuItem updateItem;
    private readonly Forms.ToolStripMenuItem welcomeItem;
    private readonly Forms.ToolStripMenuItem aboutItem;
    private readonly Forms.ToolStripMenuItem starItem;
    private readonly Forms.ToolStripMenuItem moreItem;
    private readonly Forms.ToolStripMenuItem quitItem;
    private readonly Func<bool> canCheckForUpdates;
    private readonly Func<string?> stagedUpdateVersion;

    public TrayIcon(
        Action openSettings,
        Action checkForUpdates,
        Func<bool> canCheckForUpdates,
        Func<string?> stagedUpdateVersion,
        Action openWelcome,
        Action openAbout,
        Action starRepository,
        Action quit)
    {
        this.canCheckForUpdates = canCheckForUpdates;
        this.stagedUpdateVersion = stagedUpdateVersion;
        settingsItem = new Forms.ToolStripMenuItem("", null, (_, _) => openSettings());
        updateItem = new Forms.ToolStripMenuItem("", null, (_, _) => checkForUpdates());
        welcomeItem = new Forms.ToolStripMenuItem("", null, (_, _) => openWelcome());
        aboutItem = new Forms.ToolStripMenuItem("", null, (_, _) => openAbout());
        starItem = new Forms.ToolStripMenuItem("", null, (_, _) => starRepository());
        // The other projects sit in a submenu of their own, so they are not taken for parts of Keyfari.
        moreItem = new Forms.ToolStripMenuItem("");
        quitItem = new Forms.ToolStripMenuItem("", null, (_, _) => quit());
        // The menu opens with the settings in bold, as Windows does for the double-click action.
        settingsItem.Font = new System.Drawing.Font(settingsItem.Font, System.Drawing.FontStyle.Bold);

        var menu = new Forms.ContextMenuStrip();
        menu.Items.AddRange(
        [
            settingsItem, updateItem, welcomeItem,
            new Forms.ToolStripSeparator(), aboutItem, starItem, moreItem,
            new Forms.ToolStripSeparator(), quitItem,
        ]);
        // The texts are set each time the menu opens, so a language change shows without a restart.
        menu.Opening += (_, _) => RefreshTexts();
        RefreshTexts();

        icon = new Forms.NotifyIcon
        {
            Icon = Brand.TrayIcon(),
            Text = "Keyfari",
            ContextMenuStrip = menu,
        };
        icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) openSettings();
        };
    }

    public bool Visible
    {
        get => icon.Visible;
        set => icon.Visible = value;
    }

    /// <summary>A notification next to the icon. Only possible while the icon shows.</summary>
    public void ShowNotification(string title, string text, bool isWarning)
    {
        if (!icon.Visible) return;
        icon.ShowBalloonTip(10_000, title, text, isWarning ? Forms.ToolTipIcon.Warning : Forms.ToolTipIcon.Info);
    }

    private void RefreshTexts()
    {
        settingsItem.Text = Tr("Settings…");
        updateItem.Text = stagedUpdateVersion() is { } staged
            ? Tr("Install Keyfari {0}…", staged)
            : Tr("Check for Updates…");
        updateItem.Enabled = canCheckForUpdates();
        welcomeItem.Text = Tr("Welcome Guide…");
        aboutItem.Text = Tr("About Keyfari");
        starItem.Text = Tr("Star Keyfari on GitHub");
        moreItem.Text = Tr("More from hodgekou");
        RefreshMoreItems();
        quitItem.Text = Tr("Quit Keyfari");
    }

    /// <summary>The other projects, each with what it does, and the author's profile last.</summary>
    private void RefreshMoreItems()
    {
        // Removed items are not disposed by Clear.
        var old = moreItem.DropDownItems.Cast<Forms.ToolStripItem>().ToList();
        moreItem.DropDownItems.Clear();
        foreach (var item in old) item.Dispose();

        foreach (var product in ProductCatalog.Siblings)
        {
            moreItem.DropDownItems.Add(new Forms.ToolStripMenuItem($"{product.Name} — {Tr(product.Tagline)}", null, (_, _) => Links.Open(product.Repository)));
        }
        moreItem.DropDownItems.Add(new Forms.ToolStripSeparator());
        moreItem.DropDownItems.Add(new Forms.ToolStripMenuItem(Tr("All projects by hodgekou"), null, (_, _) => Links.Open(ProductCatalog.AuthorProfile)));
    }

    public void Dispose()
    {
        // Hidden first, or the icon lingers in the notification area until the pointer passes over it.
        icon.Visible = false;
        icon.ContextMenuStrip?.Dispose();
        icon.Icon?.Dispose();
        icon.Dispose();
    }
}
