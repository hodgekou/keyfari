// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using Keyfari.Core;
using Keyfari.Modes;

namespace Keyfari.App;

/// <summary>
/// Ties the application together: the stored data, the modes, the notification area icon, the
/// windows and the updater. It is also what the modes call back into. Lives on the UI thread.
/// </summary>
internal sealed class AppController : IModeHost, IDisposable
{
    private readonly Application application;
    private ModeCoordinator? modes;
    private TrayIcon? tray;
    private SettingsWindow? settingsWindow;
    private WelcomeWindow? welcomeWindow;
    private AboutWindow? aboutWindow;
    private bool isDisposed;

    public AppController(Application application)
    {
        this.application = application;
        // Before anything is read: an import the app was ended in the middle of is completed first,
        // so the settings and the labels are never read half from the old set and half from the new.
        AtomicFile.Recover(DataFolder.Root);
        Store = SettingsStore.Load();
        LabelStore = LabelStore.Load();
        Usage = UsageStore.Load();
        // Velopack ends the process without the WPF exit event, so everything is undone before it restarts.
        Updater = new AppUpdater(
            Store,
            () => OpenWindow,
            Dispose,
            (title, text) => tray?.ShowNotification(title, text, isWarning: false));
        GitHubStar = new GitHubStarController(() => tray?.ShowNotification("Keyfari", Tr("Thanks! Starred Keyfari on GitHub."), isWarning: false));
    }

    public SettingsStore Store { get; }
    public LabelStore LabelStore { get; }
    public UsageStore Usage { get; }
    public AppUpdater Updater { get; }
    public GitHubStarController GitHubStar { get; }

    /// <summary>The shortcuts Windows refused at the last registration, usually because another application holds them.</summary>
    public IReadOnlyList<Shortcut> RefusedShortcuts { get; private set; } = [];

    public event Action? RefusedShortcutsChanged;

    /// <summary>Raised after a click was counted, so an open Stats pane can show it.</summary>
    public event Action? UsageChanged;

    /// <summary>The window to show questions in front of: the settings, else the welcome guide.</summary>
    private Window? OpenWindow => (Window?)settingsWindow ?? welcomeWindow;

    public void Start()
    {
        Cleanup.RestoreScreenReaderFlag();
        L10n.Apply(Store.Settings.Language);
        // Decided before anything is saved, since saving settings would make this look like a later launch.
        var showWelcome = ConsumeFirstLaunch();
        // Written again even when unchanged, so the entry follows the program if it moved.
        LaunchAtLogin.Apply(Store.Settings.LaunchAtLogin);

        // The icon comes first: refused shortcuts are reported next to it.
        tray = new TrayIcon(
            OpenSettings,
            Updater.CheckOrInstallFromMenu,
            () => Updater.InstallsUpdates,
            () => Updater.StagedVersion,
            OpenWelcome,
            OpenAbout,
            GitHubStar.StarOrOpen,
            Quit)
        {
            Visible = Store.Settings.ShowTrayIcon,
        };
        Store.Changed += SettingsChanged;
        modes = new ModeCoordinator(this);
        ApplyModes();
        Updater.Start();
        if (showWelcome) OpenWelcome();
    }

    // MARK: IModeHost

    Settings IModeHost.Settings => Store.Settings;

    Language IModeHost.Language => L10n.CurrentLanguage;

    StableLabelBook IModeHost.Labels => LabelStore.Book;

    void IModeHost.SaveLabels()
    {
        // Remembered labels are a convenience, so a failed save never interrupts a mode: the book keeps
        // the change in memory, the modes go on using it until Keyfari quits, and the next successful
        // save writes it. AtomicFile has logged why the file could not be written.
        if (!LabelStore.Save()) Log.Info("The remembered labels are kept in memory until a later save succeeds");
    }

    void IModeHost.RecordUsage(string appId, int clicks, bool isNewAction)
    {
        if (!Store.Settings.UsageStatisticsEnabled) return;
        Usage.Record(appId, clicks, isNewAction);
        UsageChanged?.Invoke();
    }

    void IModeHost.PlaySuccessSound()
    {
        if (Store.Settings.SuccessSoundEnabled) SoundFeedback.Success();
    }

    void IModeHost.PlayWarningSound()
    {
        if (Store.Settings.WarningSoundEnabled) SoundFeedback.Warning();
    }

    // MARK: Settings

    private void SettingsChanged(SettingsChange change)
    {
        L10n.Apply(change.New.Language);
        if (change.New.LaunchAtLogin != change.Old.LaunchAtLogin) LaunchAtLogin.Apply(change.New.LaunchAtLogin);
        if (tray is not null) tray.Visible = change.New.ShowTrayIcon;
        if (change.New.UpdateCheckEnabled != change.Old.UpdateCheckEnabled) Updater.SettingsChanged();
        ApplyModes();
    }

    /// <summary>Registers the shortcuts again and tells the user about the ones Windows refused.</summary>
    private void ApplyModes()
    {
        if (modes is null) return;
        var refused = modes.ApplySettings();
        var previous = RefusedShortcuts;
        if (refused.SequenceEqual(previous)) return;
        RefusedShortcuts = refused;
        RefusedShortcutsChanged?.Invoke();
        // Only news is worth a notification; every other settings change registers the same refused shortcuts again.
        var added = refused.Except(previous).ToList();
        if (added.Count > 0) NotifyRefused(added);
    }

    private void NotifyRefused(IReadOnlyList<Shortcut> refused)
    {
        var names = string.Join(", ", refused.Select(shortcut => shortcut.DisplayString));
        var title = Tr("Some shortcuts are not available");
        var text = Tr("Windows refused {0}, probably because another application uses it. Choose another shortcut in the settings.", names);
        if (tray is { Visible: true })
        {
            tray.ShowNotification(title, text, isWarning: true);
        }
        else
        {
            // Without the icon there is nowhere to show a notification, and the shortcuts would fail silently.
            Dialogs.Inform(OpenWindow, title, text);
        }
    }

    /// <summary>
    /// Whether to open the welcome guide, which is for the very first launch only. Records that
    /// the question was asked, so the guide does not open again.
    /// </summary>
    private bool ConsumeFirstLaunch()
    {
        var marker = DataFolder.PathOf(DataFolder.WelcomeMarkerFile);
        var shouldWelcome = FirstLaunch.ShouldWelcome(File.Exists(marker), Store.HadStoredSettings);
        if (shouldWelcome) AtomicFile.Write(marker, DateTimeOffset.Now.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        return shouldWelcome;
    }

    // MARK: Windows

    public void OpenSettings()
    {
        if (isDisposed) return;
        if (settingsWindow is null)
        {
            settingsWindow = new SettingsWindow(this);
            settingsWindow.Closed += (_, _) => settingsWindow = null;
        }
        Bring(settingsWindow);
    }

    public void OpenWelcome()
    {
        if (isDisposed) return;
        if (welcomeWindow is null)
        {
            // A new window each time, so the guide starts from its first step again.
            welcomeWindow = new WelcomeWindow(Store);
            welcomeWindow.Closed += (_, _) => welcomeWindow = null;
        }
        Bring(welcomeWindow);
    }

    public void OpenAbout()
    {
        if (isDisposed) return;
        if (aboutWindow is null)
        {
            // A new window each time, so it is in the language chosen now.
            aboutWindow = new AboutWindow(Updater.CurrentVersion);
            aboutWindow.Closed += (_, _) => aboutWindow = null;
        }
        Bring(aboutWindow);
    }

    private static void Bring(Window window)
    {
        if (!window.IsVisible) window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        // Windows lets a background process take the focus only in some cases; Topmost for a
        // moment brings the window above the others where activation alone is refused.
        window.Activate();
        window.Topmost = true;
        window.Topmost = false;
        window.Focus();
    }

    // MARK: Actions from the settings

    /// <summary>Puts a description of the system and the changed settings on the clipboard. Returns false when the clipboard was busy.</summary>
    public bool CopyDiagnostics()
    {
        var hasTextRecognition = Keyfari.Vision.ScreenTextDetector.IsAvailable;
        var diagnostics = new Diagnostics(
            Updater.CurrentVersion,
            Environment.OSVersion.Version.ToString(),
            System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(),
            System.Windows.Forms.Screen.AllScreens.Select(screen => new Keyfari.Core.Size(screen.Bounds.Width, screen.Bounds.Height)).ToList(),
            hasTextRecognition,
            Updater.InstallsUpdates,
            Store.Settings);
        try
        {
            Clipboard.SetText(diagnostics.Report);
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException exception)
        {
            // Another program holds the clipboard open.
            Log.Error("Could not copy the diagnostic information", exception);
            return false;
        }
    }

    public void ExportSettings(Window owner) => SettingsBackup.Export(owner, Store, LabelStore);

    public void ImportSettings(Window owner) => SettingsBackup.Import(owner, Store, LabelStore, this);

    // MARK: Ending

    private void Quit() => application.Shutdown();

    /// <summary>Unregisters the shortcuts and restores the screen reader flag before the process ends or is replaced.</summary>
    private void PrepareForExit()
    {
        modes?.Cancel();
        modes?.Dispose();
        modes = null;
        Cleanup.RestoreScreenReaderFlag();
    }

    public void Dispose()
    {
        if (isDisposed) return;
        isDisposed = true;
        Store.Changed -= SettingsChanged;
        PrepareForExit();
        Updater.Dispose();
        tray?.Dispose();
        tray = null;
    }
}
