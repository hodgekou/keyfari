// SPDX-License-Identifier: GPL-3.0-only

using System.Media;
using System.Windows;
using System.Windows.Controls;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>A row that shows a shortcut as key caps and records a new one when clicked.</summary>
internal static class ShortcutRecorder
{
    /// <param name="capture">The window's recorder, shared so only one row records at a time.</param>
    /// <param name="title">What the shortcut does.</param>
    /// <param name="detail">A line of explanation.</param>
    /// <param name="current">The shortcut in force, or null when it is off.</param>
    /// <param name="isOptional">Whether the shortcut may be switched off.</param>
    /// <param name="commit">Stores a new shortcut, or null to switch it off. Returns why it was refused, or null when it was stored.</param>
    public static FrameworkElement Create(
        ShortcutCapture capture, string title, string detail, Shortcut? current, bool isOptional, Func<Shortcut?, string?> commit)
    {
        var shortcut = current;
        var error = Ui.Notice("", NoticeKind.Error);
        error.Visibility = Visibility.Collapsed;
        error.Margin = new Thickness(12, 0, 12, 8);

        var button = new Button { Padding = new Thickness(6, 3, 6, 3), MinHeight = 30, ToolTip = Tr("Click, then press the new shortcut. Esc cancels.") };
        var clear = new Button { Content = "✕", Padding = new Thickness(8, 3, 8, 3), ToolTip = Tr("Turn this shortcut off"), Margin = new Thickness(6, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(clear, Tr("Turn this shortcut off"));
        var recorder = new object();

        void Refresh()
        {
            var isRecording = capture.ActiveRecorder == recorder;
            button.Content = isRecording
                ? Ui.Text(Tr("Press a shortcut…"), 12)
                : shortcut is { } value ? Ui.Keycaps(value.DisplayParts) : Ui.Text(Tr("Record shortcut"), 12);
            clear.Visibility = isOptional && shortcut is not null && !isRecording ? Visibility.Visible : Visibility.Collapsed;
        }

        void ShowError(string? message)
        {
            error.Text = message is null ? "" : "⚠ " + message;
            error.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        }

        void Recorded(Shortcut candidate)
        {
            if (!candidate.IsUsable)
            {
                // A bare key or Shift and a key would swallow ordinary typing.
                SystemSounds.Beep.Play();
                ShowError(Tr("A shortcut needs Ctrl, Alt or the Windows key."));
                return;
            }
            var problem = commit(candidate);
            ShowError(problem);
            if (problem is null) shortcut = candidate;
            Refresh();
        }

        button.Click += (_, _) =>
        {
            if (capture.ActiveRecorder == recorder)
            {
                capture.Stop();
                return;
            }
            ShowError(null);
            capture.Start(recorder, Recorded);
        };
        clear.Click += (_, _) =>
        {
            var problem = commit(null);
            ShowError(problem);
            if (problem is null) shortcut = null;
            Refresh();
        };

        void StateChanged() => Refresh();
        button.Loaded += (_, _) => capture.StateChanged += StateChanged;
        // The panes are rebuilt often; a handler left on the capture would keep the old row alive.
        button.Unloaded += (_, _) => capture.StateChanged -= StateChanged;
        Refresh();

        var controls = Ui.Horizontal(button, clear);
        clear.Margin = new Thickness(6, 0, 0, 0);
        var stack = new StackPanel();
        stack.Children.Add(Ui.Row(title, detail, controls));
        stack.Children.Add(error);
        return stack;
    }
}
