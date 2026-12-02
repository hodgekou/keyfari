// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

/// <summary>Platform update operations abstracted for deterministic unit testing.</summary>
public interface IUpdateBackend
{
    UpdateVersion CurrentVersion { get; }
    Task<RemoteCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken);
    UpdatePackageInfo? LoadStagedUpdate();
    bool VerifyStagedPackage(UpdatePackageInfo staged);
    Task<UpdatePackageInfo> DownloadFullTargetAsync(UpdatePackageInfo target, CancellationToken cancellationToken);
    void CleanupPackages(string? keepStagedFileName);
    void ApplyAndRestart(UpdatePackageInfo staged);
}

/// <summary>UI hooks called on the caller's synchronization context (the WPF UI thread in production).</summary>
public interface IUpdatePresenter
{
    void OnStateChanged(UpdatePackageInfo? stagedUpdate, bool isBusy);
    bool ConfirmInstall(UpdatePackageInfo staged);
    void NotifyUpToDate(string currentVersion);
    void NotifyOfflinePreservingCache(string? stagedVersion);
    void NotifyPreparingNewerInBackground(string newerVersion);
    void NotifyDownloadFailed(string version);
    void NotifyInstallFailed(string version);
}

/// <summary>
/// Coordinates background checks, full-target pre-downloads, mandatory pre-install re-checks,
/// cache retention while offline, concurrency coalescing, and failure recovery.
/// </summary>
public sealed class UpdateWorkflow
{
    private readonly IUpdateBackend backend;
    private readonly IUpdatePresenter presenter;

    private Task? inFlightTask;
    private CancellationTokenSource? inFlightCts;
    private bool inFlightUserInitiated;
    private UpdateVersion? lastPromptedVersion;

    public UpdateWorkflow(IUpdateBackend backend, IUpdatePresenter presenter, bool automaticUpdatesEnabled = true)
    {
        this.backend = backend;
        this.presenter = presenter;
        AutomaticUpdatesEnabled = automaticUpdatesEnabled;
    }

    public bool AutomaticUpdatesEnabled { get; private set; }
    public UpdatePackageInfo? StagedUpdate { get; private set; }
    public bool IsBusy { get; private set; }
    public bool IsInstalling { get; private set; }

    /// <summary>Restores any already-downloaded verified package from disk and cleans stale files.</summary>
    public void RestoreStagedState()
    {
        var existing = backend.LoadStagedUpdate();
        if (existing is not null && existing.Version > backend.CurrentVersion && backend.VerifyStagedPackage(existing))
        {
            StagedUpdate = existing;
            backend.CleanupPackages(existing.FileName);
        }
        else
        {
            StagedUpdate = null;
            backend.CleanupPackages(null);
        }
        NotifyPresenter();
    }

    /// <summary>Follows the user setting: cancels in-flight background-only work when disabled.</summary>
    public void SetAutomaticUpdatesEnabled(bool enabled)
    {
        AutomaticUpdatesEnabled = enabled;
        if (!enabled && !inFlightUserInitiated && !IsInstalling)
        {
            inFlightCts?.Cancel();
        }
    }

    /// <summary>Starts a background auto-check and pre-download if enabled and idle.</summary>
    public Task? RunBackgroundCheckAsync()
    {
        if (!AutomaticUpdatesEnabled || IsInstalling) return null;
        if (inFlightTask is not null) return inFlightTask;
        return StartOperation(userInitiated: false, ct => CheckAndPrepareAsync(initialUserInitiated: false, ct));
    }

    /// <summary>Starts a user-initiated check, or promotes an in-flight background check to user-initiated.</summary>
    public Task? RunUserCheckAsync()
    {
        if (IsInstalling) return null;
        if (inFlightTask is not null)
        {
            inFlightUserInitiated = true;
            return inFlightTask;
        }
        return StartOperation(userInitiated: true, ct => CheckAndPrepareAsync(initialUserInitiated: true, ct));
    }

    /// <summary>Prompts to install the staged update (running a pre-install re-check), or checks if none is staged.</summary>
    public Task? InstallStagedOrCheckAsync()
    {
        if (IsInstalling) return null;
        if (inFlightTask is not null)
        {
            inFlightUserInitiated = true;
            return inFlightTask;
        }
        if (StagedUpdate is not { } staged)
        {
            return RunUserCheckAsync();
        }
        return StartOperation(userInitiated: true, ct => PromptAndInstallAsync(staged, forcePrompt: true, ct));
    }

    /// <summary>Cancels non-installing work on shutdown. Never installs unconfirmed updates on quit.</summary>
    public void CancelBackgroundWork()
    {
        if (IsInstalling) return;
        inFlightCts?.Cancel();
    }

    private Task StartOperation(bool userInitiated, Func<CancellationToken, Task> operation)
    {
        IsBusy = true;
        inFlightUserInitiated = userInitiated;
        var cts = new CancellationTokenSource();
        inFlightCts = cts;
        NotifyPresenter();

        // Publish the in-flight task before the operation body runs. The body can complete
        // synchronously (its cleanup must not be overwritten by a stale, finished task) and can
        // re-enter through a modal confirmation dialog (re-entrant calls must coalesce onto it).
        var starter = new Task<Task>(() => RunGuardedAsync(operation, cts));
        var task = starter.Unwrap();
        inFlightTask = task;
        starter.RunSynchronously();
        return task;
    }

    private async Task RunGuardedAsync(Func<CancellationToken, Task> operation, CancellationTokenSource cts)
    {
        try
        {
            await operation(cts.Token);
        }
        catch (OperationCanceledException)
        {
            backend.CleanupPackages(StagedUpdate?.FileName);
        }
        finally
        {
            if (ReferenceEquals(inFlightCts, cts))
            {
                inFlightTask = null;
                inFlightCts = null;
                inFlightUserInitiated = false;
                IsBusy = false;
                NotifyPresenter();
            }
            cts.Dispose();
        }
    }

    private async Task CheckAndPrepareAsync(bool initialUserInitiated, CancellationToken cancellationToken)
    {
        if (StagedUpdate is { } current)
        {
            if (!backend.VerifyStagedPackage(current))
            {
                StagedUpdate = null;
                backend.CleanupPackages(null);
                NotifyPresenter();
            }
        }
        else
        {
            RestoreStagedState();
        }
        cancellationToken.ThrowIfCancellationRequested();

        var result = await backend.CheckForUpdatesAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var isUserInitiated = initialUserInitiated || inFlightUserInitiated;
        var decision = UpdatePolicy.DecideAfterCheck(
            backend.CurrentVersion,
            result,
            StagedUpdate,
            lastPromptedVersion,
            isUserInitiated);

        switch (decision.Kind)
        {
            case CheckDecisionKind.UpToDate:
                if (decision.CleanupStaged)
                {
                    StagedUpdate = null;
                    backend.CleanupPackages(null);
                    NotifyPresenter();
                }
                if (isUserInitiated) presenter.NotifyUpToDate(backend.CurrentVersion.RawValue);
                break;

            case CheckDecisionKind.Offline:
                // Keep any valid staged package intact when offline.
                StagedUpdate = decision.Package;
                NotifyPresenter();
                if (isUserInitiated) presenter.NotifyOfflinePreservingCache(decision.Package?.Version.RawValue);
                break;

            case CheckDecisionKind.Ready when decision.Package is { } ready:
                StagedUpdate = ready;
                NotifyPresenter();
                if (decision.ShouldPrompt)
                {
                    await PromptAndInstallAsync(ready, forcePrompt: isUserInitiated, cancellationToken);
                }
                break;

            case CheckDecisionKind.Download when decision.Package is { } target:
                var downloaded = await DownloadTargetAsync(target, reportFailure: isUserInitiated, cancellationToken);
                if (downloaded is null) return;
                var shouldPrompt = isUserInitiated || inFlightUserInitiated || lastPromptedVersion != downloaded.Version;
                if (shouldPrompt)
                {
                    await PromptAndInstallAsync(downloaded, forcePrompt: isUserInitiated || inFlightUserInitiated, cancellationToken);
                }
                break;
        }
    }

    private async Task<UpdatePackageInfo?> DownloadTargetAsync(
        UpdatePackageInfo target,
        bool reportFailure,
        CancellationToken cancellationToken)
    {
        try
        {
            var downloaded = await backend.DownloadFullTargetAsync(target, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!backend.VerifyStagedPackage(downloaded))
            {
                throw new InvalidOperationException("Downloaded update package failed integrity verification.");
            }
            StagedUpdate = downloaded;
            backend.CleanupPackages(downloaded.FileName);
            NotifyPresenter();
            return downloaded;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Keep any previous valid staged package intact; only remove temp/partial artifacts.
            backend.CleanupPackages(StagedUpdate?.FileName);
            if (reportFailure || inFlightUserInitiated)
            {
                presenter.NotifyDownloadFailed(target.Version.RawValue);
            }
            return null;
        }
    }

    private async Task PromptAndInstallAsync(UpdatePackageInfo initialStaged, bool forcePrompt, CancellationToken cancellationToken)
    {
        var currentStaged = initialStaged;
        var mustPrompt = forcePrompt;

        for (var attempt = 0; attempt < 3; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!mustPrompt && lastPromptedVersion == currentStaged.Version) return;

            lastPromptedVersion = currentStaged.Version;
            if (!presenter.ConfirmInstall(currentStaged)) return;

            var recheck = await backend.CheckForUpdatesAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            var decision = UpdatePolicy.DecideBeforeInstall(backend.CurrentVersion, currentStaged, recheck);
            switch (decision.Kind)
            {
                case PreInstallDecisionKind.OfflineKeepCache:
                    StagedUpdate = currentStaged;
                    NotifyPresenter();
                    presenter.NotifyOfflinePreservingCache(currentStaged.Version.RawValue);
                    return;

                case PreInstallDecisionKind.AlreadyUpToDate:
                    StagedUpdate = null;
                    backend.CleanupPackages(null);
                    NotifyPresenter();
                    presenter.NotifyUpToDate(backend.CurrentVersion.RawValue);
                    return;

                case PreInstallDecisionKind.PrepareNewerAndReprompt when decision.Package is { } newer:
                    presenter.NotifyPreparingNewerInBackground(newer.Version.RawValue);
                    var refreshed = await DownloadTargetAsync(newer, reportFailure: true, cancellationToken);
                    if (refreshed is null) return;
                    currentStaged = refreshed;
                    mustPrompt = true;
                    break;

                case PreInstallDecisionKind.InstallStaged when decision.Package is { } verified:
                    var readyToInstall = verified;
                    if (!backend.VerifyStagedPackage(verified))
                    {
                        var redownloaded = await DownloadTargetAsync(verified, reportFailure: true, cancellationToken);
                        if (redownloaded is null) return;
                        readyToInstall = redownloaded;
                    }

                    IsInstalling = true;
                    NotifyPresenter();
                    try
                    {
                        backend.ApplyAndRestart(readyToInstall);
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        IsInstalling = false;
                        lastPromptedVersion = null;
                        NotifyPresenter();
                        presenter.NotifyInstallFailed(readyToInstall.Version.RawValue);
                    }
                    return;
            }
        }
    }

    private void NotifyPresenter() => presenter.OnStateChanged(StagedUpdate, IsBusy || IsInstalling);
}
