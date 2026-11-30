// SPDX-License-Identifier: GPL-3.0-only

using System.Reflection;
using System.Windows.Threading;
using Keyfari.Core;
using Velopack;
using Velopack.Sources;

namespace Keyfari.App;

/// <summary>
/// Keeps the app up to date with Velopack, which plays the part Sparkle plays on macOS: it reads
/// the releases on GitHub, downloads the update, installs it and starts the new version.
/// </summary>
/// <remarks>
/// The macOS releases live in the same GitHub repository. They carry no Velopack release
/// manifest, so Velopack should pass over them, but that must be verified on Windows before the
/// first release (design doc, section 7). If it does not, the feed moves to <c>site/windows/</c>
/// on GitHub Pages, like the macOS appcast. Prereleases are included because every Windows 0.x
/// version is published as one.
/// </remarks>
internal sealed class AppUpdater : IDisposable
{
    /// <summary>The releases are read from the project's own repository, the one the About window links to.</summary>
    private static string Repository => ProductCatalog.Own.Repository;
    /// <summary>The first check waits until the start-up work is done and the network is likely up.</summary>
    private static readonly TimeSpan FirstCheckDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);

    private readonly SettingsStore store;
    private readonly Func<System.Windows.Window?> owner;
    private readonly Action beforeRestart;
    private readonly UpdateManager? manager;
    private readonly DispatcherTimer timer = new();
    private bool isBusy;
    private bool isRestarting;

    /// <param name="store">The settings, for the daily check.</param>
    /// <param name="owner">The window to show questions in front of, if one is open.</param>
    /// <param name="beforeRestart">Undoes what Keyfari changed in the system before the update replaces it.</param>
    public AppUpdater(SettingsStore store, Func<System.Windows.Window?> owner, Action beforeRestart)
    {
        this.store = store;
        this.owner = owner;
        this.beforeRestart = beforeRestart;
        try
        {
            var candidate = new UpdateManager(new GithubSource(Repository, accessToken: null, prerelease: true));
            // A build run from the output folder was not installed by Velopack and has nothing to update.
            if (candidate.IsInstalled) manager = candidate;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Error("The updater could not start", exception);
        }
        timer.Tick += async (_, _) =>
        {
            timer.Interval = CheckInterval;
            if (store.Settings.UpdateCheckEnabled) await CheckAsync(userInitiated: false);
        };
    }

    /// <summary>Whether this build can install updates by itself.</summary>
    public bool InstallsUpdates => manager is not null;

    /// <summary>The version of this build as people see it.</summary>
    public string CurrentVersion =>
        manager?.CurrentVersion?.ToString()
        ?? Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "–";

    public void Start()
    {
        if (manager is null)
        {
            Log.Info("Not installed by Velopack, so this build does not look for updates");
            return;
        }
        SettingsChanged();
    }

    /// <summary>Follows the setting that switches the daily check on and off.</summary>
    public void SettingsChanged()
    {
        if (manager is null) return;
        // The time of the last check is not kept: Keyfari usually runs for days, and checking
        // once after each start costs one small request.
        if (store.Settings.UpdateCheckEnabled && !timer.IsEnabled)
        {
            timer.Interval = FirstCheckDelay;
            timer.Start();
        }
        else if (!store.Settings.UpdateCheckEnabled)
        {
            timer.Stop();
        }
    }

    /// <summary>The check the user asked for. Unlike the daily one, it also says when there is nothing new or something failed.</summary>
    public async void CheckNow()
    {
        if (manager is null) return;
        await CheckAsync(userInitiated: true);
    }

    private async Task CheckAsync(bool userInitiated)
    {
        if (manager is null || isBusy) return;
        isBusy = true;
        try
        {
            var update = await manager.CheckForUpdatesAsync();
            if (update is null)
            {
                if (userInitiated)
                {
                    Dialogs.Inform(owner(), Tr("Keyfari is up to date."), Tr("Version {0} is the newest version.", CurrentVersion));
                }
                return;
            }

            // The user sees the new version and decides; nothing is downloaded behind their back.
            var version = update.TargetFullRelease.Version.ToString();
            var accepted = Dialogs.Confirm(
                owner(),
                Tr("Keyfari {0} is available.", version),
                Tr("You have version {0}. Keyfari restarts after the update.", CurrentVersion),
                Tr("Update and Restart"),
                Tr("Later"));
            if (!accepted) return;

            await manager.DownloadUpdatesAsync(update);
            isRestarting = true;
            beforeRestart();
            manager.ApplyUpdatesAndRestart(update.TargetFullRelease);
        }
        // Anything at all: this runs from a timer and an async void, where an escaping exception would end the app.
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Error("The update check failed", exception);
            if (isRestarting)
            {
                // The shortcuts and the icon are gone already; a Keyfari left running without them would only confuse.
                System.Windows.Application.Current?.Shutdown();
                return;
            }
            if (userInitiated)
            {
                Dialogs.Inform(owner(), Tr("Could not check for updates."), Tr("Check the internet connection, then try again."));
            }
        }
        finally
        {
            isBusy = false;
        }
    }

    public void Dispose() => timer.Stop();
}
