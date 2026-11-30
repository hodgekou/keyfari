// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using Keyfari.Core;

namespace Keyfari.App;

internal enum SettingsPane
{
    General,
    Hints,
    Scrolling,
    Stats,
    About,
}

internal static class SettingsPanes
{
    public static string Title(this SettingsPane pane) => pane switch
    {
        SettingsPane.General => "General",
        SettingsPane.Hints => "Hints",
        SettingsPane.Scrolling => "Scrolling",
        SettingsPane.About => "About",
        _ => "Stats",
    };

    public static string Subtitle(this SettingsPane pane) => pane switch
    {
        SettingsPane.General => "Shortcuts, startup, updates and ignored apps",
        SettingsPane.Hints => "How labels look and behave",
        SettingsPane.Scrolling => "Speed and direction",
        SettingsPane.About => "This project and more from hodgekou",
        _ => "Activity counts that stay on this computer",
    };

    /// <summary>A Segoe Fluent Icons glyph for the sidebar.</summary>
    public static string Glyph(this SettingsPane pane) => pane switch
    {
        SettingsPane.General => "",
        SettingsPane.Hints => "",
        SettingsPane.Scrolling => "",
        SettingsPane.About => "",
        _ => "",
    };
}

/// <summary>What a pane needs while it is built and while the user works in it.</summary>
internal sealed class PaneContext(AppController app, Window window, ShortcutCapture capture, Action rebuild)
{
    public AppController App { get; } = app;
    public SettingsStore Store => App.Store;
    public Settings Settings => App.Store.Settings;
    public Window Window { get; } = window;
    public ShortcutCapture Capture { get; } = capture;

    /// <summary>Builds the pane again, for a change that alters what it shows.</summary>
    public Action Rebuild { get; } = rebuild;

    /// <summary>Set once a failed save is being reported, so a slider dragged on does not queue a message per step.</summary>
    private bool isReportingFailedSave;

    /// <summary>
    /// Stores a change made in this window. The window is named as the origin, so it does not rebuild
    /// itself under the user's hands, which would take the focus out of the field being edited.
    /// </summary>
    /// <remarks>
    /// A change that could not be saved is reported here, for every control alike: the pane is built
    /// again, so no control shows a value that is not in force, and a message says why. Both wait
    /// until the control's own event is over, rather than replacing the control while it still runs.
    /// The callers only have to handle <see cref="SettingsUpdate.Invalid"/> input.
    /// </remarks>
    public SettingsUpdate Update(Func<Settings, Settings> change)
    {
        var result = Store.TryUpdate(change, Window);
        if (result == SettingsUpdate.NotSaved && !isReportingFailedSave)
        {
            isReportingFailedSave = true;
            Window.Dispatcher.InvokeAsync(() =>
            {
                Rebuild();
                Dialogs.Inform(Window, Tr("The settings could not be saved."), Tr("The disk may be full, or Keyfari may not be allowed to write to its folder. Nothing was changed."));
            });
        }
        return result;
    }
}
