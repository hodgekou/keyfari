// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using System.Windows.Controls;

namespace Keyfari.App;

/// <summary>
/// Questions and messages. Not <c>MessageBox</c>: its buttons are named in the Windows display
/// language, which may differ from the language chosen in Keyfari, and they cannot say what they do.
/// </summary>
internal static class Dialogs
{
    public static void Inform(Window? owner, string message, string detail) =>
        Show(owner, message, detail, Tr("OK"), cancel: null);

    /// <summary>Returns true when the user chose <paramref name="confirm"/>.</summary>
    public static bool Confirm(Window? owner, string message, string detail, string confirm, string cancel) =>
        Show(owner, message, detail, confirm, cancel);

    private static bool Show(Window? owner, string message, string detail, string confirm, string? cancel)
    {
        var dialog = new Window
        {
            Title = "Keyfari",
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = owner is null,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            Topmost = owner is null,
        };
        if (owner is { IsVisible: true }) dialog.Owner = owner;

        var heading = Ui.Text(message, 15, weight: FontWeights.SemiBold);
        var body = Ui.Text(detail, 13, secondary: true);
        body.Margin = new Thickness(0, 8, 0, 20);

        var confirmButton = Ui.Button(confirm, () => dialog.DialogResult = true, isAccent: true);
        confirmButton.IsDefault = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(confirmButton);
        if (cancel is not null)
        {
            var cancelButton = Ui.Button(cancel, () => dialog.DialogResult = false);
            cancelButton.IsCancel = true;
            cancelButton.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(cancelButton);
        }
        else
        {
            // Esc closes a message too. Not IsCancel: that would set the result a second time after the click.
            dialog.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Escape) dialog.DialogResult = true;
            };
        }

        var content = new StackPanel { Margin = new Thickness(24), MaxWidth = 420 };
        content.Children.Add(heading);
        content.Children.Add(body);
        content.Children.Add(buttons);
        dialog.Content = content;
        dialog.Loaded += (_, _) => confirmButton.Focus();
        return dialog.ShowDialog() == true;
    }
}
