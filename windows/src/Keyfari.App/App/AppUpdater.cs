// SPDX-License-Identifier: GPL-3.0-only

using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Threading;
using Keyfari.Core;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace Keyfari.App;

/// <summary>
/// Keeps the Windows app up to date with Velopack: automatically checks and pre-downloads the
/// latest compatible full release in the background when enabled, re-checks before installing,
/// keeps valid staged cache while offline, and only installs and restarts after user confirmation.
/// </summary>
/// <remarks>
/// The macOS releases live in the same GitHub repository (<c>v*</c>) alongside Windows releases
/// (<c>windows-v*</c>). Velopack's <see cref="GithubSource"/> filters to the installed runtime
/// channel (<c>win-x64</c> or <c>win-arm64</c>) via <c>releases.&lt;rid&gt;.json</c>, and
/// <see cref="UpdateOptions.MaximumDeltasBeforeFallback"/> set to <c>-1</c> ensures direct full
/// upgrades (such as v1 to v4) without chaining intermediate deltas.
/// </remarks>
internal sealed class AppUpdater : IDisposable
{
    /// <summary>The releases are read from the project's own repository, the one the About window links to.</summary>
    private static string Repository => ProductCatalog.Own.Repository;
    /// <summary>The first check waits until start-up work is done and the network is likely up.</summary>
    private static readonly TimeSpan FirstCheckDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);

    private readonly SettingsStore store;
    private readonly Func<System.Windows.Window?> owner;
    private readonly Action<string, string>? notify;
    private readonly UpdateManager? manager;
    private readonly UpdateWorkflow? workflow;
    private readonly DispatcherTimer timer = new();

    /// <param name="store">The settings, for the daily check.</param>
    /// <param name="owner">The window to show questions in front of, if one is open.</param>
    /// <param name="beforeRestart">Undoes what Keyfari changed in the system before the update replaces it.</param>
    /// <param name="notify">Optional non-blocking notification callback (e.g. tray balloon).</param>
    public AppUpdater(
        SettingsStore store,
        Func<System.Windows.Window?> owner,
        Action beforeRestart,
        Action<string, string>? notify = null)
    {
        this.store = store;
        this.owner = owner;
        this.notify = notify;
        try
        {
            var source = new GithubSource(Repository, accessToken: null, prerelease: true);
            var options = new UpdateOptions
            {
                // Always target the latest compatible full release directly (e.g. v1 -> v4).
                MaximumDeltasBeforeFallback = -1,
            };
            var candidate = new UpdateManager(source, options);
            // A build run from the output folder was not installed by Velopack and has nothing to update.
            if (candidate.IsInstalled)
            {
                manager = candidate;
                var current = UpdateVersion.Parse(CurrentVersion) ?? UpdateVersion.Parse("0.0.0")!;
                var backend = new VelopackUpdateBackend(candidate, current, beforeRestart);
                var presenter = new WindowsUpdatePresenter(this);
                workflow = new UpdateWorkflow(backend, presenter, store.Settings.UpdateCheckEnabled);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Error("The updater could not start", exception);
        }

        timer.Tick += async (_, _) =>
        {
            timer.Interval = CheckInterval;
            if (!store.Settings.UpdateCheckEnabled || workflow is null) return;
            await RunGuardedAsync(() => workflow.RunBackgroundCheckAsync());
        };
    }

    /// <summary>Whether this build can install updates by itself.</summary>
    public bool InstallsUpdates => manager is not null && workflow is not null;

    /// <summary>The version of a verified update currently staged on disk, if any.</summary>
    public string? StagedVersion { get; private set; }

    /// <summary>The version of this build as people see it.</summary>
    public string CurrentVersion =>
        manager?.CurrentVersion?.ToString()
        ?? Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "–";

    public void Start()
    {
        if (workflow is null)
        {
            Log.Info("Not installed by Velopack, so this build does not look for updates");
            return;
        }
        workflow.RestoreStagedState();
        SettingsChanged();
    }

    /// <summary>Follows the setting that switches background checks and pre-downloads on and off.</summary>
    public void SettingsChanged()
    {
        if (workflow is null) return;
        workflow.SetAutomaticUpdatesEnabled(store.Settings.UpdateCheckEnabled);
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

    /// <summary>Manual check from Settings ("Check Now").</summary>
    public async void CheckNow()
    {
        if (workflow is null) return;
        await RunGuardedAsync(() => workflow.RunUserCheckAsync());
    }

    /// <summary>Notification area menu action: installs staged update after re-check, or checks now.</summary>
    public async void CheckOrInstallFromMenu()
    {
        if (workflow is null) return;
        await RunGuardedAsync(() => StagedVersion is not null ? workflow.InstallStagedOrCheckAsync() : workflow.RunUserCheckAsync());
    }

    private static async Task RunGuardedAsync(Func<Task?> start)
    {
        try
        {
            if (start() is { } task) await task;
        }
        // Runs from a timer or async void; an escaping exception would terminate the app.
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Error("The update operation failed", exception);
        }
    }

    public void Dispose()
    {
        timer.Stop();
        workflow?.CancelBackgroundWork();
    }

    private sealed class WindowsUpdatePresenter(AppUpdater updater) : IUpdatePresenter
    {
        public void OnStateChanged(UpdatePackageInfo? stagedUpdate, bool isBusy)
        {
            updater.StagedVersion = stagedUpdate?.Version.RawValue;
        }

        public bool ConfirmInstall(UpdatePackageInfo staged) =>
            Dialogs.Confirm(
                updater.owner(),
                Tr("Keyfari {0} is ready to install.", staged.Version.RawValue),
                Tr("You have version {0}. Keyfari restarts after the update.", updater.CurrentVersion),
                Tr("Update and Restart"),
                Tr("Later"));

        public void NotifyUpToDate(string currentVersion) =>
            Dialogs.Inform(
                updater.owner(),
                Tr("Keyfari is up to date."),
                Tr("Version {0} is the newest version.", currentVersion));

        public void NotifyOfflinePreservingCache(string? stagedVersion)
        {
            if (stagedVersion is not null)
            {
                Dialogs.Inform(
                    updater.owner(),
                    Tr("Could not verify the latest update."),
                    Tr("You appear to be offline. Keyfari {0} is still cached; try again when you are connected.", stagedVersion));
            }
            else
            {
                Dialogs.Inform(
                    updater.owner(),
                    Tr("Could not check for updates."),
                    Tr("Check the internet connection, then try again."));
            }
        }

        public void NotifyPreparingNewerInBackground(string newerVersion)
        {
            var title = "Keyfari";
            var detail = Tr("Keyfari {0} is available. Preparing it in the background…", newerVersion);
            if (updater.notify is not null)
            {
                updater.notify(title, detail);
            }
            else
            {
                Dialogs.Inform(updater.owner(), title, detail);
            }
        }

        public void NotifyDownloadFailed(string version) =>
            Dialogs.Inform(
                updater.owner(),
                Tr("Could not download the update."),
                Tr("Check the internet connection, then try again."));

        public void NotifyInstallFailed(string version) =>
            Dialogs.Inform(
                updater.owner(),
                Tr("Could not install the update."),
                Tr("The downloaded update is kept. Try again later."));
    }

    private sealed class VelopackUpdateBackend(
        UpdateManager manager,
        UpdateVersion currentVersion,
        Action beforeRestart) : IUpdateBackend
    {
        private readonly Dictionary<string, UpdateInfo> fetchedUpdates = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, VelopackAsset> knownAssets = new(StringComparer.OrdinalIgnoreCase);

        public UpdateVersion CurrentVersion { get; } = currentVersion;

        public async Task<RemoteCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var info = await manager.CheckForUpdatesAsync();
                cancellationToken.ThrowIfCancellationRequested();
                if (info is null) return RemoteCheckResult.UpToDate();

                var asset = info.TargetFullRelease;
                var package = ToPackageInfo(asset);
                if (package is null) return RemoteCheckResult.Offline("Invalid release version in feed");

                fetchedUpdates[package.FileName] = info;
                knownAssets[package.FileName] = asset;
                return RemoteCheckResult.Available(package);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Log.Error("Could not check for updates", exception);
                return RemoteCheckResult.Offline(exception.Message);
            }
        }

        public UpdatePackageInfo? LoadStagedUpdate()
        {
            var pending = manager.UpdatePendingRestart;
            if (pending is null) return null;
            var package = ToPackageInfo(pending);
            if (package is null) return null;
            knownAssets[package.FileName] = pending;
            return package;
        }

        public bool VerifyStagedPackage(UpdatePackageInfo staged)
        {
            var packagesDir = TryGetPackagesDir();
            if (packagesDir is null)
            {
                return manager.UpdatePendingRestart is { } pending
                    && string.Equals(pending.FileName, staged.FileName, StringComparison.OrdinalIgnoreCase);
            }

            var fullPath = Path.Combine(packagesDir, staged.FileName);
            if (!File.Exists(fullPath)) return false;

            try
            {
                var info = new FileInfo(fullPath);
                if (info.Length <= 0) return false;
                if (staged.Size > 0 && info.Length != staged.Size) return false;

                if (!string.IsNullOrWhiteSpace(staged.Sha256))
                {
                    using var stream = File.OpenRead(fullPath);
                    var actual = Convert.ToHexString(SHA256.HashData(stream));
                    return string.Equals(actual, staged.Sha256, StringComparison.OrdinalIgnoreCase);
                }
                if (!string.IsNullOrWhiteSpace(staged.Sha1))
                {
                    using var stream = File.OpenRead(fullPath);
                    var actual = Convert.ToHexString(SHA1.HashData(stream));
                    return string.Equals(actual, staged.Sha1, StringComparison.OrdinalIgnoreCase);
                }
                return true;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Log.Error("Could not verify staged update package", exception);
                return false;
            }
        }

        public async Task<UpdatePackageInfo> DownloadFullTargetAsync(UpdatePackageInfo target, CancellationToken cancellationToken)
        {
            if (!fetchedUpdates.TryGetValue(target.FileName, out var info))
            {
                info = await manager.CheckForUpdatesAsync()
                    ?? throw new InvalidOperationException("Update is no longer available.");
            }
            await manager.DownloadUpdatesAsync(info, progress: null, cancelToken: cancellationToken);
            var asset = info.TargetFullRelease;
            knownAssets[asset.FileName] = asset;
            return ToPackageInfo(asset) ?? target;
        }

        public void CleanupPackages(string? keepStagedFileName)
        {
            var packagesDir = TryGetPackagesDir();
            if (packagesDir is null || !Directory.Exists(packagesDir)) return;

            try
            {
                var files = Directory.EnumerateFiles(packagesDir).Select(Path.GetFileName).OfType<string>();
                foreach (var obsolete in UpdatePolicy.ObsoletePackageFiles(files, CurrentVersion, keepStagedFileName))
                {
                    try
                    {
                        File.Delete(Path.Combine(packagesDir, obsolete));
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        // A locked file will be removed on a later pass.
                    }
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Log.Error("Could not clean up update cache", exception);
            }
        }

        public void ApplyAndRestart(UpdatePackageInfo staged)
        {
            var asset = knownAssets.TryGetValue(staged.FileName, out var known)
                ? known
                : manager.UpdatePendingRestart;
            if (asset is null || !string.Equals(asset.FileName, staged.FileName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Staged update asset is missing.");
            }

            var toreDown = false;
            try
            {
                beforeRestart();
                toreDown = true;
                manager.ApplyUpdatesAndRestart(asset);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Log.Error("Could not apply update and restart", exception);
                if (toreDown)
                {
                    // The shortcuts and the icon are gone already; a Keyfari left running without them would only confuse.
                    System.Windows.Application.Current?.Shutdown();
                    return;
                }
                throw;
            }
        }

        private static UpdatePackageInfo? ToPackageInfo(VelopackAsset asset)
        {
            var version = UpdateVersion.Parse(asset.Version?.ToString());
            if (version is null || string.IsNullOrWhiteSpace(asset.FileName)) return null;
            return new UpdatePackageInfo(
                version,
                asset.FileName,
                string.IsNullOrWhiteSpace(asset.SHA256) ? null : asset.SHA256,
                string.IsNullOrWhiteSpace(asset.SHA1) ? null : asset.SHA1,
                asset.Size);
        }

        private static string? TryGetPackagesDir()
        {
            try
            {
                return VelopackLocator.Current.PackagesDir;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                return null;
            }
        }
    }
}
