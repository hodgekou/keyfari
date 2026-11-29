// SPDX-License-Identifier: GPL-3.0-only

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
    private readonly Forms.ToolStripMenuItem quitItem;
    private readonly Func<bool> canCheckForUpdates;

    public TrayIcon(Action openSettings, Action checkForUpdates, Func<bool> canCheckForUpdates, Action openWelcome, Action quit)
    {
        this.canCheckForUpdates = canCheckForUpdates;
        settingsItem = new Forms.ToolStripMenuItem("", null, (_, _) => openSettings());
        updateItem = new Forms.ToolStripMenuItem("", null, (_, _) => checkForUpdates());
        welcomeItem = new Forms.ToolStripMenuItem("", null, (_, _) => openWelcome());
        quitItem = new Forms.ToolStripMenuItem("", null, (_, _) => quit());
        // The menu opens with the settings in bold, as Windows does for the double-click action.
        settingsItem.Font = new System.Drawing.Font(settingsItem.Font, System.Drawing.FontStyle.Bold);

        var menu = new Forms.ContextMenuStrip();
        menu.Items.AddRange([settingsItem, updateItem, welcomeItem, new Forms.ToolStripSeparator(), quitItem]);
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
        updateItem.Text = Tr("Check for Updates…");
        updateItem.Enabled = canCheckForUpdates();
        welcomeItem.Text = Tr("Welcome Guide…");
        quitItem.Text = Tr("Quit Keyfari");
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
