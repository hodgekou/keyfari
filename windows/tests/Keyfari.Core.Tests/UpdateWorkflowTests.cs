// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class UpdateWorkflowTests
{
    [Fact]
    public void VersionComparisonHandlesDirectMultiStepJumpAndPrerelease()
    {
        var v1 = UpdateVersion.Parse("1.0.0")!;
        var v1Short = UpdateVersion.Parse("1.0")!;
        var v1Pre = UpdateVersion.Parse("1.0.0-beta.1")!;
        var v1Pre2 = UpdateVersion.Parse("1.0.0-beta.2")!;
        var v4 = UpdateVersion.Parse("v4.0.0")!;

        Assert.Equal(v1, v1Short);
        Assert.True(v1Pre < v1Pre2);
        Assert.True(v1Pre2 < v1);
        Assert.True(v1 < v4);
        Assert.Null(UpdateVersion.Parse(""));
        Assert.Null(UpdateVersion.Parse("1.a.0"));
    }

    [Fact]
    public void ObsoletePackageCleanupKeepsActiveStagedCurrentFullAndMetadata()
    {
        var current = UpdateVersion.Parse("0.2.1")!;
        var obsolete = UpdatePolicy.ObsoletePackageFiles(
            [
                "Keyfari-0.2.1-win-x64-full.nupkg",
                "Keyfari-0.3.0-win-x64-full.nupkg",
                "Keyfari-0.4.0-win-x64-full.nupkg",
                "Keyfari-0.4.0-win-x64-full.nupkg.partial",
                "download.tmp",
                "releases.win-x64.json",
                ".velopack_lock",
            ],
            current,
            "Keyfari-0.4.0-win-x64-full.nupkg");

        Assert.Equal(
            [
                "Keyfari-0.3.0-win-x64-full.nupkg",
                "Keyfari-0.4.0-win-x64-full.nupkg.partial",
                "download.tmp",
            ],
            obsolete);
    }

    [Fact]
    public async Task BackgroundCheckPreDownloadsV4FromV1AndWaitsForUserConfirmation()
    {
        var v1 = UpdateVersion.Parse("1.0.0")!;
        var v4 = MakePackage("4.0.0", "sha4");
        var backend = new FakeUpdateBackend(v1, [RemoteCheckResult.Available(v4)]);
        var presenter = new FakeUpdatePresenter([false]);
        var workflow = new UpdateWorkflow(backend, presenter, automaticUpdatesEnabled: true);

        await workflow.RunBackgroundCheckAsync()!;

        Assert.Equal(["4.0.0"], backend.DownloadedVersions);
        Assert.Empty(backend.AppliedVersions);
        Assert.Equal(v4, workflow.StagedUpdate);
        Assert.Equal(["4.0.0"], presenter.PromptedVersions);
        Assert.Equal(v4.FileName, backend.CleanupKeepHistory[^1]);
    }

    [Fact]
    public async Task PreInstallRecheckRefreshesStaleCacheInBackgroundAndReprompts()
    {
        var v1 = UpdateVersion.Parse("1.0.0")!;
        var v2 = MakePackage("2.0.0", "sha2");
        var v4 = MakePackage("4.0.0", "sha4");
        var backend = new FakeUpdateBackend(
            v1,
            [
                RemoteCheckResult.Available(v2),
                RemoteCheckResult.Available(v4),
                RemoteCheckResult.Available(v4),
            ]);
        var presenter = new FakeUpdatePresenter([true, true]);
        var workflow = new UpdateWorkflow(backend, presenter, automaticUpdatesEnabled: true);

        await workflow.RunBackgroundCheckAsync()!;

        Assert.Equal(["2.0.0", "4.0.0"], backend.DownloadedVersions);
        Assert.Equal(["2.0.0", "4.0.0"], presenter.PromptedVersions);
        Assert.Equal(["4.0.0"], presenter.PreparingNewerVersions);
        Assert.Equal(["4.0.0"], backend.AppliedVersions);
        Assert.Equal(v4.FileName, backend.CleanupKeepHistory[^1]);
    }

    [Fact]
    public async Task OfflinePreInstallRecheckKeepsStagedCacheAndPromptsRetryLater()
    {
        var v1 = UpdateVersion.Parse("1.0.0")!;
        var v2 = MakePackage("2.0.0", "sha2");
        var backend = new FakeUpdateBackend(
            v1,
            [RemoteCheckResult.Offline("offline")],
            initialStaged: v2);
        var presenter = new FakeUpdatePresenter([true]);
        var workflow = new UpdateWorkflow(backend, presenter, automaticUpdatesEnabled: true);

        workflow.RestoreStagedState();
        await workflow.InstallStagedOrCheckAsync()!;

        Assert.Equal(v2, workflow.StagedUpdate);
        Assert.Empty(backend.AppliedVersions);
        Assert.Equal(["2.0.0"], presenter.OfflineStagedVersions);
        Assert.DoesNotContain(null, backend.CleanupKeepHistory);
    }

    [Fact]
    public async Task FailedNewerDownloadPreservesExistingValidStagedCache()
    {
        var v1 = UpdateVersion.Parse("1.0.0")!;
        var v2 = MakePackage("2.0.0", "sha2");
        var v4 = MakePackage("4.0.0", "sha4");
        var backend = new FakeUpdateBackend(
            v1,
            [RemoteCheckResult.Available(v4)],
            initialStaged: v2,
            failDownloadVersions: ["4.0.0"]);
        var presenter = new FakeUpdatePresenter([true]);
        var workflow = new UpdateWorkflow(backend, presenter, automaticUpdatesEnabled: true);

        workflow.RestoreStagedState();
        await workflow.InstallStagedOrCheckAsync()!;

        Assert.Equal(v2, workflow.StagedUpdate);
        Assert.Empty(backend.AppliedVersions);
        Assert.Equal(["4.0.0"], presenter.PreparingNewerVersions);
        Assert.Equal(["4.0.0"], presenter.DownloadFailedVersions);
        Assert.Equal(v2.FileName, backend.CleanupKeepHistory[^1]);
    }

    [Fact]
    public async Task RespectsDisabledAutomaticUpdatesSettingAndAllowsManualCheck()
    {
        var v1 = UpdateVersion.Parse("1.0.0")!;
        var v4 = MakePackage("4.0.0", "sha4");
        var backend = new FakeUpdateBackend(v1, [RemoteCheckResult.Available(v4)]);
        var presenter = new FakeUpdatePresenter([false]);
        var workflow = new UpdateWorkflow(backend, presenter, automaticUpdatesEnabled: false);

        Assert.Null(workflow.RunBackgroundCheckAsync());
        Assert.Equal(0, backend.CheckCount);

        await workflow.RunUserCheckAsync()!;
        Assert.Equal(1, backend.CheckCount);
        Assert.Equal(["4.0.0"], backend.DownloadedVersions);
    }

    [Fact]
    public async Task ConcurrentManualCheckPromotesInFlightBackgroundCheckInsteadOfDuplicating()
    {
        var v1 = UpdateVersion.Parse("1.0.0")!;
        var backend = new FakeUpdateBackend(v1, [RemoteCheckResult.UpToDate()], checkDelayMs: 40);
        var presenter = new FakeUpdatePresenter([]);
        var workflow = new UpdateWorkflow(backend, presenter, automaticUpdatesEnabled: true);

        var background = workflow.RunBackgroundCheckAsync();
        var manual = workflow.RunUserCheckAsync();
        Assert.Same(background, manual);
        await manual!;

        Assert.Equal(1, backend.CheckCount);
        Assert.Equal(["1.0.0"], presenter.UpToDateVersions);
    }

    [Fact]
    public async Task CorruptedStagedPackageIsRedownloadedBeforeInstalling()
    {
        var v1 = UpdateVersion.Parse("1.0.0")!;
        var v4 = MakePackage("4.0.0", "sha4");
        var backend = new FakeUpdateBackend(
            v1,
            [RemoteCheckResult.Available(v4)],
            initialStaged: v4);
        var presenter = new FakeUpdatePresenter([true]);
        var workflow = new UpdateWorkflow(backend, presenter, automaticUpdatesEnabled: true);

        workflow.RestoreStagedState();
        backend.CorruptStagedOnDisk();
        await workflow.InstallStagedOrCheckAsync()!;

        Assert.Equal(["4.0.0"], backend.DownloadedVersions);
        Assert.Equal(["4.0.0"], backend.AppliedVersions);
    }

    [Fact]
    public async Task InstallFailureRecoversCleanlyAndAllowsRetry()
    {
        var v1 = UpdateVersion.Parse("1.0.0")!;
        var v4 = MakePackage("4.0.0", "sha4");
        var backend = new FakeUpdateBackend(
            v1,
            [RemoteCheckResult.Available(v4), RemoteCheckResult.Available(v4)],
            initialStaged: v4,
            failFirstApply: true);
        var presenter = new FakeUpdatePresenter([true, true]);
        var workflow = new UpdateWorkflow(backend, presenter, automaticUpdatesEnabled: true);

        workflow.RestoreStagedState();
        await workflow.InstallStagedOrCheckAsync()!;

        Assert.False(workflow.IsInstalling);
        Assert.Equal(["4.0.0"], presenter.InstallFailedVersions);
        Assert.Equal(v4, workflow.StagedUpdate);

        await workflow.InstallStagedOrCheckAsync()!;
        Assert.Equal(["4.0.0"], backend.AppliedVersions);
    }

    [Fact]
    public async Task ReentrantCheckDuringConfirmationCoalescesOntoInstall()
    {
        var v1 = UpdateVersion.Parse("1.0.0")!;
        var v4 = MakePackage("4.0.0", "sha4");
        var backend = new FakeUpdateBackend(v1, [RemoteCheckResult.Available(v4)], initialStaged: v4);
        var presenter = new FakeUpdatePresenter([true]);
        var workflow = new UpdateWorkflow(backend, presenter, automaticUpdatesEnabled: true);
        Task? reentrant = null;
        // A modal confirmation dialog pumps messages, so a timer tick can start a check meanwhile.
        presenter.OnConfirm = () => reentrant = workflow.RunBackgroundCheckAsync();

        workflow.RestoreStagedState();
        var install = workflow.InstallStagedOrCheckAsync()!;
        await install;

        Assert.Same(install, reentrant);
        Assert.Equal(1, backend.CheckCount);
        Assert.Equal(["4.0.0"], backend.AppliedVersions);
    }

    private static UpdatePackageInfo MakePackage(string version, string sha256) =>
        new(UpdateVersion.Parse(version)!, $"Keyfari-{version}-win-x64-full.nupkg", sha256, null, 4096);

    private sealed class FakeUpdateBackend : IUpdateBackend
    {
        private readonly Queue<RemoteCheckResult> responses;
        private readonly HashSet<string> failDownloadVersions;
        private readonly int checkDelayMs;
        private UpdatePackageInfo? staged;
        private bool stagedIntact = true;
        private bool failFirstApply;

        public FakeUpdateBackend(
            UpdateVersion currentVersion,
            IEnumerable<RemoteCheckResult> responses,
            UpdatePackageInfo? initialStaged = null,
            IEnumerable<string>? failDownloadVersions = null,
            int checkDelayMs = 0,
            bool failFirstApply = false)
        {
            CurrentVersion = currentVersion;
            this.responses = new Queue<RemoteCheckResult>(responses);
            staged = initialStaged;
            this.failDownloadVersions = new HashSet<string>(failDownloadVersions ?? [], StringComparer.Ordinal);
            this.checkDelayMs = checkDelayMs;
            this.failFirstApply = failFirstApply;
        }

        public UpdateVersion CurrentVersion { get; }
        public int CheckCount { get; private set; }
        public List<string> DownloadedVersions { get; } = [];
        public List<string> AppliedVersions { get; } = [];
        public List<string?> CleanupKeepHistory { get; } = [];

        public void CorruptStagedOnDisk() => stagedIntact = false;

        public async Task<RemoteCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken)
        {
            CheckCount++;
            if (checkDelayMs > 0) await Task.Delay(checkDelayMs, cancellationToken);
            return responses.Count > 0 ? responses.Dequeue() : RemoteCheckResult.UpToDate();
        }

        public UpdatePackageInfo? LoadStagedUpdate() => staged;

        public bool VerifyStagedPackage(UpdatePackageInfo candidate) => stagedIntact && staged == candidate;

        public Task<UpdatePackageInfo> DownloadFullTargetAsync(UpdatePackageInfo target, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (failDownloadVersions.Contains(target.Version.RawValue))
            {
                throw new InvalidOperationException("Simulated download error");
            }
            DownloadedVersions.Add(target.Version.RawValue);
            staged = target;
            stagedIntact = true;
            return Task.FromResult(target);
        }

        public void CleanupPackages(string? keepStagedFileName)
        {
            CleanupKeepHistory.Add(keepStagedFileName);
            if (staged is not null && !string.Equals(staged.FileName, keepStagedFileName, StringComparison.OrdinalIgnoreCase))
            {
                staged = null;
            }
        }

        public void ApplyAndRestart(UpdatePackageInfo package)
        {
            if (failFirstApply)
            {
                failFirstApply = false;
                throw new InvalidOperationException("Simulated apply failure");
            }
            AppliedVersions.Add(package.Version.RawValue);
        }
    }

    private sealed class FakeUpdatePresenter : IUpdatePresenter
    {
        private readonly Queue<bool> confirmResponses;

        public FakeUpdatePresenter(IEnumerable<bool> confirmResponses)
        {
            this.confirmResponses = new Queue<bool>(confirmResponses);
        }

        public List<string> PromptedVersions { get; } = [];
        public List<string> UpToDateVersions { get; } = [];
        public List<string?> OfflineStagedVersions { get; } = [];
        public List<string> PreparingNewerVersions { get; } = [];
        public List<string> DownloadFailedVersions { get; } = [];
        public List<string> InstallFailedVersions { get; } = [];

        public void OnStateChanged(UpdatePackageInfo? stagedUpdate, bool isBusy) { }

        public Action? OnConfirm { get; set; }

        public bool ConfirmInstall(UpdatePackageInfo staged)
        {
            PromptedVersions.Add(staged.Version.RawValue);
            OnConfirm?.Invoke();
            return confirmResponses.Count > 0 && confirmResponses.Dequeue();
        }

        public void NotifyUpToDate(string currentVersion) => UpToDateVersions.Add(currentVersion);
        public void NotifyOfflinePreservingCache(string? stagedVersion) => OfflineStagedVersions.Add(stagedVersion);
        public void NotifyPreparingNewerInBackground(string newerVersion) => PreparingNewerVersions.Add(newerVersion);
        public void NotifyDownloadFailed(string version) => DownloadFailedVersions.Add(version);
        public void NotifyInstallFailed(string version) => InstallFailedVersions.Add(version);
    }
}
