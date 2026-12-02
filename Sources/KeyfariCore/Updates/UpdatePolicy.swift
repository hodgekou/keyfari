// SPDX-License-Identifier: GPL-3.0-only

import Foundation

/// A verified update package staged on disk, ready to be handed to Sparkle upon user confirmation.
public struct StagedUpdate: Sendable, Equatable, Codable {
    public let item: AppcastItem
    public let fileName: String
    public let fileSize: UInt64

    public init(item: AppcastItem, fileName: String, fileSize: UInt64) {
        self.item = item
        self.fileName = fileName
        self.fileSize = fileSize
    }

    /// Whether this staged update represents the exact same remote target (version, URL, and signature).
    public func matches(_ remote: AppcastItem) -> Bool {
        item.version == remote.version
            && item.enclosureURL == remote.enclosureURL
            && item.edSignature == remote.edSignature
    }
}

/// Result of fetching the remote appcast feed.
public enum FeedCheckOutcome: Sendable, Equatable {
    case updateAvailable(AppcastItem)
    case upToDate
    case offlineOrFailed(String)
}

/// Action to take after checking the remote feed during background or manual check.
public enum CheckDecision: Sendable, Equatable {
    case upToDate(cleanupStaged: Bool)
    case ready(StagedUpdate, shouldPrompt: Bool)
    case download(AppcastItem)
    case offline(preservedStaged: StagedUpdate?, message: String)
}

/// Action to take after re-checking the remote feed right before installing a staged update.
public enum PreInstallDecision: Sendable, Equatable {
    /// Remote still points at the exact staged update; proceed with installation and restart.
    case installStaged(StagedUpdate)
    /// Remote moved to a newer (or re-signed) compatible target; prepare it in the background and re-prompt.
    case prepareNewerAndReprompt(AppcastItem)
    /// Current version is already up to date (or the release was retracted); clean up stale cache.
    case alreadyUpToDate
    /// Offline or check failed; keep the verified staged cache intact and ask the user to retry later.
    case offlineKeepCache(StagedUpdate)
}

/// Pure update planning and cache-retention rules, shared between production code and unit tests.
public enum UpdatePolicy {
    /// Decides how to handle a feed check result given the current staged update and whether the user initiated it.
    public static func decideAfterCheck(
        currentVersion: UpdateVersion,
        outcome: FeedCheckOutcome,
        staged: StagedUpdate?,
        lastPromptedVersion: UpdateVersion?,
        userInitiated: Bool
    ) -> CheckDecision {
        let validStaged = staged.flatMap { $0.item.version > currentVersion ? $0 : nil }
        switch outcome {
        case .upToDate:
            return .upToDate(cleanupStaged: staged != nil)
        case .offlineOrFailed(let message):
            return .offline(preservedStaged: validStaged, message: message)
        case .updateAvailable(let target):
            guard target.version > currentVersion else {
                return .upToDate(cleanupStaged: staged != nil)
            }
            if let validStaged, validStaged.matches(target) {
                let shouldPrompt = userInitiated || lastPromptedVersion != validStaged.item.version
                return .ready(validStaged, shouldPrompt: shouldPrompt)
            }
            return .download(target)
        }
    }

    /// Decides how to proceed after the mandatory pre-install re-check when the user confirms installation.
    public static func decideBeforeInstall(
        currentVersion: UpdateVersion,
        staged: StagedUpdate,
        recheck: FeedCheckOutcome
    ) -> PreInstallDecision {
        switch recheck {
        case .offlineOrFailed:
            return .offlineKeepCache(staged)
        case .upToDate:
            return .alreadyUpToDate
        case .updateAvailable(let latest):
            guard latest.version > currentVersion else {
                return .alreadyUpToDate
            }
            if staged.matches(latest) {
                return .installStaged(staged)
            }
            return .prepareNewerAndReprompt(latest)
        }
    }

    /// Returns which cache directory entries should be deleted while keeping the active staged version (if any).
    ///
    /// Temp files (`*.part`, `staging-*`) are always deleted when no download is active.
    /// Version folders `<= currentVersion` or different from `activeStagedVersion` are deleted.
    public static func obsoleteCacheEntries(
        entries: [String],
        currentVersion: UpdateVersion,
        activeStagedVersion: UpdateVersion?
    ) -> [String] {
        var remove: [String] = []
        for entry in entries {
            if entry.hasPrefix("staging-") || entry.hasSuffix(".part") {
                remove.append(entry)
                continue
            }
            guard let version = UpdateVersion(entry) else {
                remove.append(entry)
                continue
            }
            if version <= currentVersion {
                remove.append(entry)
                continue
            }
            if let activeStagedVersion, version != activeStagedVersion {
                remove.append(entry)
            } else if activeStagedVersion == nil {
                remove.append(entry)
            }
        }
        return remove
    }
}

/// User choice when prompted to install a prepared update.
public enum UpdatePromptChoice: Sendable, Equatable {
    case installNow
    case later
}

/// Outcomes emitted for UI feedback and verification.
public enum UpdateNotice: Sendable, Equatable {
    case upToDate(currentVersion: String)
    case offlinePreservingCache(stagedVersion: String?)
    case preparingNewerInBackground(newerVersion: String)
    case downloadFailed(version: String)
    case installFailed(version: String)
}

/// Platform backend used by `UpdateCoordinator` so the entire async lifecycle can be unit tested.
public protocol UpdateBackend: Sendable {
    var currentVersion: UpdateVersion { get }
    func fetchLatestCompatible() async -> FeedCheckOutcome
    func loadValidStagedUpdate() async -> StagedUpdate?
    func verifyStagedUpdate(_ staged: StagedUpdate) async -> Bool
    func downloadAndStage(_ item: AppcastItem) async throws -> StagedUpdate
    func cleanupCache(keeping stagedVersion: UpdateVersion?) async
    func installAndRestart(_ staged: StagedUpdate) async throws
}

/// UI callbacks invoked on the main actor.
@MainActor
public protocol UpdatePresenter: AnyObject {
    func updateStateDidChange(stagedUpdate: StagedUpdate?, isCheckingOrDownloading: Bool)
    func promptToInstall(_ staged: StagedUpdate) async -> UpdatePromptChoice
    func showNotice(_ notice: UpdateNotice)
}

/// Serializes background checks, pre-downloads, pre-install rechecks, and user prompts.
///
/// Concurrency invariants:
/// - At most one check/download operation runs at a time (`inFlightTask`).
/// - If a user clicks "Check for Updates…" while a background download is running, the in-flight
///   operation is promoted to user-initiated so the user gets immediate feedback once it finishes.
/// - Disabling `automaticUpdatesEnabled` cancels any background-only check/download immediately.
/// - Installation never runs without explicit user confirmation AND a fresh online re-check.
@MainActor
public final class UpdateCoordinator {
    private let backend: any UpdateBackend
    private weak var presenter: (any UpdatePresenter)?

    public private(set) var automaticUpdatesEnabled: Bool
    public private(set) var stagedUpdate: StagedUpdate?
    public private(set) var isBusy = false
    public private(set) var isInstalling = false

    private var inFlightTask: Task<Void, Never>?
    private var inFlightUserInitiated = false
    private var lastPromptedVersion: UpdateVersion?

    public init(backend: any UpdateBackend, presenter: (any UpdatePresenter)? = nil, automaticUpdatesEnabled: Bool = true) {
        self.backend = backend
        self.presenter = presenter
        self.automaticUpdatesEnabled = automaticUpdatesEnabled
    }

    /// Loads any already-verified staged update from disk and cleans up obsolete or partial cache files.
    public func restoreStagedState() async {
        let existing = await backend.loadValidStagedUpdate()
        if let existing, existing.item.version > backend.currentVersion {
            stagedUpdate = existing
            await backend.cleanupCache(keeping: existing.item.version)
        } else {
            stagedUpdate = nil
            await backend.cleanupCache(keeping: nil)
        }
        notifyPresenter()
    }

    /// Respects user setting changes: stops future background work and cancels an in-flight background download.
    public func setAutomaticUpdatesEnabled(_ enabled: Bool) {
        automaticUpdatesEnabled = enabled
        if !enabled, !inFlightUserInitiated, !isInstalling {
            inFlightTask?.cancel()
            inFlightTask = nil
            isBusy = false
            notifyPresenter()
        }
    }

    /// Triggers a background auto-check and pre-download when enabled. No-op when disabled or already busy.
    @discardableResult
    public func runBackgroundCheck() -> Task<Void, Never>? {
        guard automaticUpdatesEnabled, !isInstalling else { return nil }
        if inFlightTask != nil { return inFlightTask }
        return startOperation(userInitiated: false) { [weak self] in
            await self?.performCheckAndPrepare(initialUserInitiated: false)
        }
    }

    /// Triggers a user-initiated check, or promotes an active background download to user-initiated.
    @discardableResult
    public func runUserCheck() -> Task<Void, Never>? {
        guard !isInstalling else { return nil }
        if let existing = inFlightTask {
            inFlightUserInitiated = true
            return existing
        }
        return startOperation(userInitiated: true) { [weak self] in
            await self?.performCheckAndPrepare(initialUserInitiated: true)
        }
    }

    /// Starts the install flow for the currently staged update (e.g. from the "Install Update…" menu item).
    @discardableResult
    public func installStagedIfAvailable() -> Task<Void, Never>? {
        guard !isInstalling else { return nil }
        if let existing = inFlightTask {
            inFlightUserInitiated = true
            return existing
        }
        guard let staged = stagedUpdate else {
            return runUserCheck()
        }
        return startOperation(userInitiated: true) { [weak self] in
            await self?.promptAndInstall(staged, forcePrompt: true)
        }
    }

    /// Cancels any active non-installing work (for clean shutdown). Never installs on quit.
    public func cancelBackgroundWork() {
        guard !isInstalling else { return }
        inFlightTask?.cancel()
        inFlightTask = nil
        isBusy = false
    }

    // MARK: Internal workflow

    private func startOperation(userInitiated: Bool, operation: @escaping @MainActor () async -> Void) -> Task<Void, Never> {
        isBusy = true
        inFlightUserInitiated = userInitiated
        notifyPresenter()
        let task = Task { @MainActor [weak self] in
            await operation()
            guard let self else { return }
            self.inFlightTask = nil
            self.inFlightUserInitiated = false
            self.isBusy = false
            self.notifyPresenter()
        }
        inFlightTask = task
        return task
    }

    private func performCheckAndPrepare(initialUserInitiated: Bool) async {
        // Ensure our in-memory staged state reflects what is actually valid on disk.
        if let current = stagedUpdate {
            let stillValid = await backend.verifyStagedUpdate(current)
            if !stillValid {
                stagedUpdate = nil
                await backend.cleanupCache(keeping: nil)
                notifyPresenter()
            }
        } else {
            await restoreStagedState()
        }
        if Task.isCancelled { return }

        let outcome = await backend.fetchLatestCompatible()
        if Task.isCancelled { return }

        let isUserInitiated = initialUserInitiated || inFlightUserInitiated
        let decision = UpdatePolicy.decideAfterCheck(
            currentVersion: backend.currentVersion,
            outcome: outcome,
            staged: stagedUpdate,
            lastPromptedVersion: lastPromptedVersion,
            userInitiated: isUserInitiated
        )

        switch decision {
        case .upToDate(let cleanupStaged):
            if cleanupStaged {
                stagedUpdate = nil
                await backend.cleanupCache(keeping: nil)
                notifyPresenter()
            }
            if isUserInitiated {
                presenter?.showNotice(.upToDate(currentVersion: backend.currentVersion.rawValue))
            }

        case .offline(let preservedStaged, _):
            // Never delete a valid staged cache while offline.
            stagedUpdate = preservedStaged
            notifyPresenter()
            if isUserInitiated {
                presenter?.showNotice(.offlinePreservingCache(stagedVersion: preservedStaged?.item.shortVersion))
            }

        case .ready(let readyStaged, let shouldPrompt):
            stagedUpdate = readyStaged
            notifyPresenter()
            if shouldPrompt {
                await promptAndInstall(readyStaged, forcePrompt: isUserInitiated)
            }

        case .download(let target):
            guard let downloaded = await downloadTarget(target, reportFailureToUser: isUserInitiated) else {
                return
            }
            let promptUser = isUserInitiated || inFlightUserInitiated || lastPromptedVersion != downloaded.item.version
            if promptUser {
                await promptAndInstall(downloaded, forcePrompt: isUserInitiated || inFlightUserInitiated)
            }
        }
    }

    /// Downloads and verifies `target`, cleaning up old cache only after the new package is verified.
    /// On failure, preserves any previously verified staged update.
    private func downloadTarget(_ target: AppcastItem, reportFailureToUser: Bool) async -> StagedUpdate? {
        do {
            let staged = try await backend.downloadAndStage(target)
            if Task.isCancelled { return nil }
            stagedUpdate = staged
            await backend.cleanupCache(keeping: staged.item.version)
            notifyPresenter()
            return staged
        } catch is CancellationError {
            await backend.cleanupCache(keeping: stagedUpdate?.item.version)
            return nil
        } catch {
            // Preserve previous valid staged cache on failure; only clean up temp/partial files.
            await backend.cleanupCache(keeping: stagedUpdate?.item.version)
            if reportFailureToUser || inFlightUserInitiated {
                presenter?.showNotice(.downloadFailed(version: target.shortVersion))
            }
            return nil
        }
    }

    private func promptAndInstall(_ initialStaged: StagedUpdate, forcePrompt: Bool) async {
        var currentStaged = initialStaged
        var mustPrompt = forcePrompt

        // Bounded loop prevents an infinite cycle if a remote feed changes continuously.
        for _ in 0..<3 {
            if Task.isCancelled { return }
            if !mustPrompt && lastPromptedVersion == currentStaged.item.version {
                return
            }
            lastPromptedVersion = currentStaged.item.version
            guard let choice = await presenter?.promptToInstall(currentStaged), choice == .installNow else {
                return
            }

            // Mandatory pre-install re-check before applying any cached update.
            let recheck = await backend.fetchLatestCompatible()
            if Task.isCancelled { return }

            switch UpdatePolicy.decideBeforeInstall(
                currentVersion: backend.currentVersion,
                staged: currentStaged,
                recheck: recheck
            ) {
            case .offlineKeepCache(let kept):
                stagedUpdate = kept
                notifyPresenter()
                presenter?.showNotice(.offlinePreservingCache(stagedVersion: kept.item.shortVersion))
                return

            case .alreadyUpToDate:
                stagedUpdate = nil
                await backend.cleanupCache(keeping: nil)
                notifyPresenter()
                presenter?.showNotice(.upToDate(currentVersion: backend.currentVersion.rawValue))
                return

            case .prepareNewerAndReprompt(let newer):
                // Cache is stale: tell the user, prepare the newer target in the background, then prompt again.
                presenter?.showNotice(.preparingNewerInBackground(newerVersion: newer.shortVersion))
                guard let refreshed = await downloadTarget(newer, reportFailureToUser: true) else {
                    return
                }
                currentStaged = refreshed
                mustPrompt = true

            case .installStaged(let verified):
                // Re-verify the local file's signature right before handing off to Sparkle.
                let intact = await backend.verifyStagedUpdate(verified)
                let readyToInstall: StagedUpdate
                if intact {
                    readyToInstall = verified
                } else {
                    guard let redownloaded = await downloadTarget(verified.item, reportFailureToUser: true) else {
                        return
                    }
                    readyToInstall = redownloaded
                }

                isInstalling = true
                notifyPresenter()
                do {
                    try await backend.installAndRestart(readyToInstall)
                } catch {
                    isInstalling = false
                    notifyPresenter()
                    presenter?.showNotice(.installFailed(version: readyToInstall.item.shortVersion))
                }
                return
            }
        }
    }

    private func notifyPresenter() {
        presenter?.updateStateDidChange(stagedUpdate: stagedUpdate, isCheckingOrDownloading: isBusy || isInstalling)
    }
}
