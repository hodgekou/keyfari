// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>Shortcuts, startup, language, updates, ignored applications, sounds, backup and diagnostics.</summary>
internal static class GeneralPane
{
    public static IEnumerable<UIElement> Build(PaneContext context)
    {
        var settings = context.Settings;
        var app = context.App;

        UIElement? refused = app.RefusedShortcuts.Count == 0
            ? null
            : Ui.Notice(
                Tr("Windows refused {0}, probably because another application uses it. Choose another shortcut in the settings.",
                    string.Join(", ", app.RefusedShortcuts.Select(shortcut => shortcut.DisplayString))),
                NoticeKind.Warning);
        yield return Ui.Card(
            Tr("Shortcuts"),
            Recorder(context, "Show hints", "Label everything clickable", settings.HintShortcut, false, (s, k) => s with { HintShortcut = k!.Value }),
            Recorder(context, "Search", "Find an element by its text", settings.SearchShortcut, false, (s, k) => s with { SearchShortcut = k!.Value }),
            Recorder(context, "Scroll mode", "Scroll with H J K L", settings.ScrollShortcut, false, (s, k) => s with { ScrollShortcut = k!.Value }),
            Recorder(context, "Repeat last click", "Click the element you clicked last once more", settings.RepeatClickShortcut, true, (s, k) => s with { RepeatClickShortcut = k }),
            Recorder(context, "Previous desktop", "Go one desktop to the left", settings.PreviousDesktopShortcut, true, (s, k) => s with { PreviousDesktopShortcut = k }),
            Recorder(context, "Next desktop", "Go one desktop to the right", settings.NextDesktopShortcut, true, (s, k) => s with { NextDesktopShortcut = k }),
            refused);

        yield return Ui.Card(
            Tr("Startup"),
            Ui.ToggleRow(Tr("Launch at login"), Tr("Start Keyfari when you sign in to Windows"), settings.LaunchAtLogin,
                on => context.Update(s => s with { LaunchAtLogin = on })),
            Ui.Row(Tr("Welcome guide"), Tr("The shortcuts and the first choices, step by step"), Ui.Button(Tr("Show Guide"), app.OpenWelcome)),
            Ui.ToggleRow(Tr("Show notification area icon"), Tr("When hidden, open Keyfari again to get back to these settings"), settings.ShowTrayIcon,
                on => context.Update(s => s with { ShowTrayIcon = on })));

        yield return Ui.Card(Tr("Language"), Ui.Row(Tr("Interface language"), Tr("Takes effect immediately"), LanguagePicker(context)));

        var checkNow = Ui.Button(Tr("Check Now"), app.Updater.CheckNow);
        checkNow.IsEnabled = app.Updater.InstallsUpdates;
        yield return Ui.Card(
            Tr("Updates"),
            Ui.ToggleRow(
                Tr("Check for updates"),
                Tr("Checks daily and prepares the latest update in the background. Only installs after you confirm"),
                settings.UpdateCheckEnabled,
                on => context.Update(s => s with { UpdateCheckEnabled = on })),
            Ui.Row(
                Tr("Version {0}", app.Updater.CurrentVersion),
                app.Updater.InstallsUpdates ? null : Tr("This copy was not set up by the installer, so it cannot update itself."),
                checkNow));

        yield return Ui.Card(Tr("Ignored applications"), IgnoredApplications.Build(context));

        yield return Ui.Card(
            Tr("Sound effects"),
            Ui.ToggleRow(Tr("Click sounds"), Tr("Play a sound after a successful click"), settings.SuccessSoundEnabled, on =>
            {
                // Played once on the way on, so the user knows what to listen for.
                if (context.Update(s => s with { SuccessSoundEnabled = on }) == SettingsUpdate.Applied && on) SoundFeedback.Success();
            }),
            Ui.ToggleRow(Tr("Warning sounds"), Tr("Play a sound for invalid or unavailable actions"), settings.WarningSoundEnabled, on =>
            {
                if (context.Update(s => s with { WarningSoundEnabled = on }) == SettingsUpdate.Applied && on) SoundFeedback.Warning();
            }));

        yield return Ui.Card(
            Tr("Backup"),
            Ui.Row(
                Tr("Settings and remembered labels"),
                Tr("Save them to a file to take to another computer. Statistics are not included"),
                Ui.Horizontal(
                    Ui.Button(Tr("Export…"), () => app.ExportSettings(context.Window)),
                    Ui.Button(Tr("Import…"), () => app.ImportSettings(context.Window)))));

        var copied = Ui.Text("", 12, secondary: true);
        copied.VerticalAlignment = VerticalAlignment.Center;
        copied.Margin = new Thickness(0, 0, 8, 0);
        var copy = Ui.Button(Tr("Copy"), () =>
            copied.Text = app.CopyDiagnostics() ? Tr("Diagnostic information copied.") : Tr("The clipboard is in use by another program. Try again."));
        var copyPanel = new StackPanel { Orientation = Orientation.Horizontal };
        copyPanel.Children.Add(copied);
        copyPanel.Children.Add(copy);
        yield return Ui.Card(
            Tr("Troubleshooting"),
            Ui.Row(Tr("Diagnostic information"), Tr("Versions, displays and the names of changed settings, for a bug report"), copyPanel));
    }

    private static FrameworkElement Recorder(
        PaneContext context, string title, string detail, Shortcut? current, bool isOptional, Func<Settings, Shortcut?, Settings> apply) =>
        ShortcutRecorder.Create(context.Capture, Tr(title), Tr(detail), current, isOptional, candidate =>
            context.Update(settings => apply(settings, candidate)) switch
            {
                SettingsUpdate.Applied => null,
                SettingsUpdate.Invalid => Tr("{0} is already used by another Keyfari shortcut.", candidate?.DisplayString ?? ""),
                // Not null, so the recorder keeps the shortcut in force until the pane is built again.
                _ => Tr("The settings could not be saved."),
            });

    private static ComboBox LanguagePicker(PaneContext context)
    {
        var picker = new ComboBox { Width = 180 };
        // Each language is listed under its own name, so it can be found from any other.
        (AppLanguage Value, string Name)[] choices =
        [
            (AppLanguage.System, Tr("System default")),
            (AppLanguage.English, Language.English.NativeName()),
            (AppLanguage.Chinese, Language.Chinese.NativeName()),
            (AppLanguage.Japanese, Language.Japanese.NativeName()),
        ];
        foreach (var (value, name) in choices)
        {
            picker.Items.Add(new ComboBoxItem { Content = name, Tag = value });
            if (value == context.Settings.Language) picker.SelectedIndex = picker.Items.Count - 1;
        }
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedItem is ComboBoxItem { Tag: AppLanguage language })
            {
                // The window rebuilds in the new language through L10n.LanguageChanged.
                context.Update(s => s with { Language = language });
            }
        };
        return picker;
    }
}

/// <summary>The applications in which no shortcut does anything, with a way to add and remove them.</summary>
internal static class IgnoredApplications
{
    private const int MaximumIdLength = 256;

    public static UIElement Build(PaneContext context)
    {
        var stack = new StackPanel();
        var ignored = context.Settings.IgnoredApps;
        if (ignored.Count == 0)
        {
            stack.Children.Add(Ui.Notice(Tr("No applications are ignored")));
            stack.Children.Add(Ui.Divider());
        }
        foreach (var id in ignored)
        {
            stack.Children.Add(Ui.Row(id, null, Ui.Button(Tr("Remove"), () =>
            {
                context.Update(s => s with { IgnoredApps = s.IgnoredApps.Where(other => other != id).ToList() });
                context.Rebuild();
            })));
            stack.Children.Add(Ui.Divider());
        }

        var error = Ui.Notice("", NoticeKind.Error);
        error.Visibility = Visibility.Collapsed;
        // Editable, so a program that is not running can be typed in.
        var picker = new ComboBox { IsEditable = true, Width = 220, ToolTip = Tr("Pick a running application or type its program name, such as notepad.exe.") };
        System.Windows.Automation.AutomationProperties.SetName(picker, Tr("Add application"));
        // Filled when opened: looking at every process is too slow to do on each rebuild of the pane.
        picker.DropDownOpened += (_, _) =>
        {
            var current = picker.Text;
            picker.Items.Clear();
            foreach (var id in RunningApplications().Where(id => !context.Settings.IgnoredApps.Contains(id))) picker.Items.Add(id);
            picker.Text = current;
        };
        void Add()
        {
            if (Normalized(picker.Text) is not { } id)
            {
                error.Text = "⚠ " + Tr("This is not a program name. Type it as Task Manager shows it, such as notepad.exe.");
                error.Visibility = Visibility.Visible;
                return;
            }
            if (!context.Settings.IgnoredApps.Contains(id)) context.Update(s => s with { IgnoredApps = [.. s.IgnoredApps, id] });
            context.Rebuild();
        }
        picker.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter) Add();
        };
        var addRow = Ui.Row(
            Tr("Shortcuts do nothing while one of these applications is in front."),
            Tr("Pick a running application or type its program name, such as notepad.exe."),
            Ui.Horizontal(picker, Ui.Button(Tr("Add"), Add)));
        stack.Children.Add(addRow);
        stack.Children.Add(error);
        return stack;
    }

    /// <summary>
    /// The id the way <see cref="AppIdentity"/> writes it, or null when the text cannot be one. A name
    /// without an underscore is a program; package family names always have one.
    /// </summary>
    private static string? Normalized(string text)
    {
        var id = text.Trim();
        if (id.Length is 0 or > MaximumIdLength) return null;
        if (id.Any(character => char.IsWhiteSpace(character) || char.IsControl(character) || "\\/:*?\"<>|".Contains(character))) return null;
        if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return id.ToLowerInvariant();
        return id.Contains('_') ? id : id.ToLowerInvariant() + ".exe";
    }

    /// <summary>The ids of the applications with a window open now, by name.</summary>
    private static IReadOnlyList<string> RunningApplications()
    {
        var ids = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var own = Environment.ProcessId;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id == own || process.MainWindowHandle == 0) continue;
                    var id = AppIdOf(process);
                    if (id.Length > 0) ids.Add(id);
                }
                catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                {
                    // The process ended meanwhile, or belongs to another user.
                }
            }
        }
        return ids.ToList();
    }

    private static string AppIdOf(Process process) => Keyfari.Accessibility.Windows.AppIdOf(process.Id);
}
