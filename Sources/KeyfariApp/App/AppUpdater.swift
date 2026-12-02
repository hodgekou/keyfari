// SPDX-License-Identifier: GPL-3.0-only

import AppKit
import KeyfariCore
import OverlayKit
import Sparkle
import os

/// Keeps Keyfari up to date: automatically checks and pre-downloads the latest compatible full
/// release in the background when enabled, verifies its EdDSA signature, re-checks before
/// installing, and hands confirmed installs to Sparkle for extraction, replacement and relaunch.
///
/// Updates are never installed silently on quit without explicit user confirmation.
@MainActor
final class AppUpdater: NSObject, UpdatePresenter {
    private let log = Logger(subsystem: "app.keyfari.Keyfari", category: "update")
    private let store: SettingsStore
    /// Wait briefly after launch so startup stays responsive and networking is settled.
    private static let initialCheckDelay: Duration = .seconds(30)
    /// How long to wait between automatic background checks, in seconds.
    private static let checkInterval: TimeInterval = 24 * 60 * 60

    private var coordinator: UpdateCoordinator?
    private var sparkleInstaller: SparkleInstaller?
    private var initialCheckTask: Task<Void, Never>?
    private var scheduleTimer: Timer?

    /// Version of a verified update ready on disk, if any.
    private(set) var stagedVersion: String?
    /// Whether an update check, download, or install is currently running.
    private(set) var isBusy = false

    /// Called when `stagedVersion` or `isBusy` changes so the UI can refresh.
    var onStateChange: (@MainActor () -> Void)?

    /// The version of this build as people see it, or a dash when it has none.
    static var currentVersion: String {
        Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "–"
    }

    /// Whether this build can verify and install updates by itself.
    static var installsUpdates: Bool {
        updateConfiguration() != nil
    }

    init(store: SettingsStore) {
        self.store = store
        super.init()
        if let config = Self.updateConfiguration() {
            let installer = SparkleInstaller(log: log)
            self.sparkleInstaller = installer
            let stagedStore = StagedUpdateStore(rootDirectory: Self.cacheRootDirectory(), verifier: config.verifier)
            let backend = MacUpdateBackend(
                feedURL: config.feedURL,
                currentVersion: config.currentVersion,
                stagedStore: stagedStore,
                installer: installer,
                log: log
            )
            self.coordinator = UpdateCoordinator(
                backend: backend,
                presenter: self,
                automaticUpdatesEnabled: store.effective.updateCheckEnabled
            )
        }
    }

    func start() {
        guard let coordinator else {
            log.notice("No update key or feed in this build, so it does not look for updates")
            return
        }
        sparkleInstaller?.start()
        Task { @MainActor [weak self] in
            await coordinator.restoreStagedState()
            self?.configureSchedule()
        }
    }

    /// Follows the setting that switches automatic checks and background pre-downloads on and off.
    func settingsChanged() {
        let enabled = store.effective.updateCheckEnabled
        coordinator?.setAutomaticUpdatesEnabled(enabled)
        configureSchedule()
    }

    /// Manual check requested from Settings ("Check Now").
    func checkNow() {
        coordinator?.runUserCheck()
    }

    /// Menu bar action: opens the install prompt if a verified update is already staged, otherwise checks now.
    func checkOrInstallFromMenu() {
        if stagedVersion != nil {
            coordinator?.installStagedIfAvailable()
        } else {
            coordinator?.runUserCheck()
        }
    }

    /// Cancels timers and background work on shutdown. Never installs unconfirmed updates on quit.
    func stop() {
        initialCheckTask?.cancel()
        initialCheckTask = nil
        scheduleTimer?.invalidate()
        scheduleTimer = nil
        coordinator?.cancelBackgroundWork()
        sparkleInstaller?.stopLocalServer()
    }

    // MARK: UpdatePresenter

    func updateStateDidChange(stagedUpdate: StagedUpdate?, isCheckingOrDownloading: Bool) {
        stagedVersion = stagedUpdate?.item.shortVersion
        isBusy = isCheckingOrDownloading
        onStateChange?()
    }

    func promptToInstall(_ staged: StagedUpdate) async -> UpdatePromptChoice {
        NSApp.activate(ignoringOtherApps: true)
        let alert = NSAlert()
        alert.alertStyle = .informational
        alert.messageText = tr("Keyfari %@ is ready to install.", staged.item.shortVersion)
        var detail = tr("You have version %@. Keyfari restarts after the update.", Self.currentVersion)
        if let notes = staged.item.plainReleaseNotes {
            let trimmed = notes.count > 420 ? String(notes.prefix(420)) + "…" : notes
            detail += "\n\n" + trimmed
        }
        alert.informativeText = detail
        alert.addButton(withTitle: tr("Update and Restart"))
        alert.addButton(withTitle: tr("Later"))
        return alert.runModal() == .alertFirstButtonReturn ? .installNow : .later
    }

    func showNotice(_ notice: UpdateNotice) {
        switch notice {
        case .upToDate(let current):
            showAlert(
                title: tr("Keyfari is up to date."),
                detail: tr("Version %@ is the newest version.", current)
            )
        case .offlinePreservingCache(let version):
            if let version {
                showAlert(
                    title: tr("Could not verify the latest update."),
                    detail: tr("You appear to be offline. Keyfari %@ is still cached; try again when you are connected.", version)
                )
            } else {
                showAlert(
                    title: tr("Could not check for updates."),
                    detail: tr("Check the internet connection, then try again.")
                )
            }
        case .preparingNewerInBackground(let newerVersion):
            Toast.show(tr("Keyfari %@ is available. Preparing it in the background…", newerVersion), for: .seconds(4))
        case .downloadFailed:
            showAlert(
                title: tr("Could not download the update."),
                detail: tr("Check the internet connection, then try again.")
            )
        case .installFailed:
            showAlert(
                title: tr("Could not install the update."),
                detail: tr("The downloaded update is kept. Try again later.")
            )
        }
    }

    // MARK: Scheduling & configuration

    private func configureSchedule() {
        initialCheckTask?.cancel()
        initialCheckTask = nil
        scheduleTimer?.invalidate()
        scheduleTimer = nil

        guard coordinator != nil, store.effective.updateCheckEnabled else { return }

        initialCheckTask = Task { @MainActor [weak self] in
            try? await Task.sleep(for: Self.initialCheckDelay)
            guard !Task.isCancelled, let self, self.store.effective.updateCheckEnabled else { return }
            self.coordinator?.runBackgroundCheck()
        }

        scheduleTimer = Timer.scheduledTimer(withTimeInterval: Self.checkInterval, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, self.store.effective.updateCheckEnabled else { return }
                self.coordinator?.runBackgroundCheck()
            }
        }
    }

    private func showAlert(title: String, detail: String) {
        NSApp.activate(ignoringOtherApps: true)
        let alert = NSAlert()
        alert.alertStyle = .informational
        alert.messageText = title
        alert.informativeText = detail
        alert.runModal()
    }

    private struct Configuration {
        let feedURL: URL
        let currentVersion: UpdateVersion
        let verifier: UpdateSignatureVerifier
    }

    private static func updateConfiguration() -> Configuration? {
        func infoString(_ key: String) -> String {
            (Bundle.main.object(forInfoDictionaryKey: key) as? String ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        }
        let publicKey = infoString("SUPublicEDKey")
        let rawFeed = infoString("SUFeedURL")
        let rawVersion = infoString("CFBundleVersion")
        guard let verifier = UpdateSignatureVerifier(base64PublicKey: publicKey),
            let feedURL = URL(string: rawFeed),
            feedURL.scheme?.lowercased() == "https",
            let currentVersion = UpdateVersion(rawVersion)
        else {
            return nil
        }
        return Configuration(feedURL: feedURL, currentVersion: currentVersion, verifier: verifier)
    }

    private static func cacheRootDirectory() -> URL {
        let caches = FileManager.default.urls(for: .cachesDirectory, in: .userDomainMask).first ?? FileManager.default.temporaryDirectory
        let bundleID = Bundle.main.bundleIdentifier ?? "app.keyfari.Keyfari"
        return
            caches
            .appendingPathComponent(bundleID, isDirectory: true)
            .appendingPathComponent("Updates", isDirectory: true)
    }
}

// MARK: - Backend

private enum MacUpdateError: Error {
    case httpStatus(Int)
    case insecureDownloadURL
    case missingStagedArchive
}

private final class MacUpdateBackend: UpdateBackend, @unchecked Sendable {
    let currentVersion: UpdateVersion
    private let feedURL: URL
    private let stagedStore: StagedUpdateStore
    private let installer: SparkleInstaller
    private let log: Logger
    private let session: URLSession

    init(
        feedURL: URL,
        currentVersion: UpdateVersion,
        stagedStore: StagedUpdateStore,
        installer: SparkleInstaller,
        log: Logger
    ) {
        self.feedURL = feedURL
        self.currentVersion = currentVersion
        self.stagedStore = stagedStore
        self.installer = installer
        self.log = log

        let config = URLSessionConfiguration.ephemeral
        config.waitsForConnectivity = false
        config.timeoutIntervalForRequest = 30
        config.timeoutIntervalForResource = 300
        config.httpAdditionalHeaders = ["User-Agent": "Keyfari/\(currentVersion.rawValue)"]
        self.session = URLSession(configuration: config)
    }

    func fetchLatestCompatible() async -> FeedCheckOutcome {
        var request = URLRequest(url: feedURL, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 30)
        request.setValue("application/xml, application/rss+xml, text/xml", forHTTPHeaderField: "Accept")
        do {
            let (data, response) = try await session.data(for: request)
            if let http = response as? HTTPURLResponse, !(200...299).contains(http.statusCode) {
                log.error("Update feed returned HTTP \(http.statusCode, privacy: .public)")
                return .offlineOrFailed("HTTP \(http.statusCode)")
            }
            let items = try AppcastFeed.parse(data)
            let env = Self.currentEnvironment(currentVersion: currentVersion)
            if let latest = AppcastFeed.selectLatestCompatible(from: items, for: env) {
                return .updateAvailable(latest)
            }
            return .upToDate
        } catch is CancellationError {
            return .offlineOrFailed("Cancelled")
        } catch {
            log.notice("Could not fetch update feed: \(error.localizedDescription, privacy: .public)")
            return .offlineOrFailed(error.localizedDescription)
        }
    }

    func loadValidStagedUpdate() async -> StagedUpdate? {
        stagedStore.loadLatestValid(newerThan: currentVersion)
    }

    func verifyStagedUpdate(_ staged: StagedUpdate) async -> Bool {
        stagedStore.verify(staged)
    }

    func downloadAndStage(_ item: AppcastItem) async throws -> StagedUpdate {
        guard item.enclosureURL.scheme?.lowercased() == "https" else {
            throw MacUpdateError.insecureDownloadURL
        }
        let request = URLRequest(url: item.enclosureURL, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 60)
        let (downloadedURL, response) = try await session.download(for: request)
        if let http = response as? HTTPURLResponse, !(200...299).contains(http.statusCode) {
            try? FileManager.default.removeItem(at: downloadedURL)
            throw MacUpdateError.httpStatus(http.statusCode)
        }

        let fm = FileManager.default
        try fm.createDirectory(at: stagedStore.rootDirectory, withIntermediateDirectories: true)
        let partURL = stagedStore.rootDirectory.appendingPathComponent("staging-\(UUID().uuidString).part")
        do {
            try fm.moveItem(at: downloadedURL, to: partURL)
        } catch {
            try? fm.removeItem(at: downloadedURL)
            throw error
        }

        do {
            let staged = try stagedStore.commitDownloadedFile(at: partURL, for: item)
            log.notice("Pre-downloaded and verified Keyfari \(staged.item.shortVersion, privacy: .public)")
            return staged
        } catch {
            log.error("Downloaded update failed verification: \(String(describing: error), privacy: .public)")
            throw error
        }
    }

    func cleanupCache(keeping stagedVersion: UpdateVersion?) async {
        stagedStore.cleanup(currentVersion: currentVersion, keeping: stagedVersion)
    }

    func installAndRestart(_ staged: StagedUpdate) async throws {
        guard let archiveURL = stagedStore.archiveURL(for: staged), stagedStore.verify(staged) else {
            throw MacUpdateError.missingStagedArchive
        }
        try await installer.install(staged: staged, archiveURL: archiveURL)
    }

    private static func currentEnvironment(currentVersion: UpdateVersion) -> UpdateEnvironment {
        let os = ProcessInfo.processInfo.operatingSystemVersion
        let osVersion = UpdateVersion(major: os.majorVersion, minor: os.minorVersion, patch: os.patchVersion)
        #if arch(arm64)
        let arch = "arm64"
        #else
        let arch = "x86_64"
        #endif
        return UpdateEnvironment(currentVersion: currentVersion, osVersion: osVersion, architecture: arch)
    }
}

// MARK: - Sparkle handoff

private enum SparkleInstallError: Error {
    case updaterUnavailable
    case versionMismatch
    case sparkleFailed(String)
}

/// Reuses Sparkle's `SPUUpdater` (EdDSA verification, DMG mounting, bundle signature validation,
/// atomic replacement and relaunch) on demand for an already pre-downloaded, user-confirmed update.
@MainActor
private final class SparkleInstaller: NSObject, SPUUpdaterDelegate {
    private let log: Logger
    private var updater: SPUUpdater?
    private var userDriver: SparkleInstallDriver?
    private var localServer: LocalUpdateServer?
    private var activeFeedURL: String?
    private var completion: CheckedContinuation<Void, Error>?

    init(log: Logger) {
        self.log = log
        super.init()
    }

    func start() {
        guard updater == nil else { return }
        let driver = SparkleInstallDriver(log: log)
        let sparkle = SPUUpdater(
            hostBundle: Bundle.main,
            applicationBundle: Bundle.main,
            userDriver: driver,
            delegate: self
        )
        // Background checks and pre-downloads are driven by UpdateCoordinator so Sparkle
        // never silently installs on quit without user confirmation.
        sparkle.automaticallyChecksForUpdates = false
        sparkle.automaticallyDownloadsUpdates = false
        sparkle.sendsSystemProfile = false
        do {
            try sparkle.start()
            self.userDriver = driver
            self.updater = sparkle
        } catch {
            log.error("Sparkle updater could not start: \(error.localizedDescription, privacy: .public)")
        }
    }

    func install(staged: StagedUpdate, archiveURL: URL) async throws {
        guard let updater, let userDriver else {
            throw SparkleInstallError.updaterUnavailable
        }
        stopLocalServer()
        let server = try await LocalUpdateServer.start(staged: staged, archiveURL: archiveURL)
        self.localServer = server
        self.activeFeedURL = server.feedURL.absoluteString
        userDriver.expectedVersion = staged.item.version.rawValue

        try await withCheckedThrowingContinuation { (continuation: CheckedContinuation<Void, Error>) in
            self.completion = continuation
            userDriver.onFailure = { [weak self] message in
                self?.finish(throwing: SparkleInstallError.sparkleFailed(message))
            }
            userDriver.onInstallStarted = { [weak self] in
                // Once Sparkle has extracted and is terminating the app to swap bundles,
                // the local server is no longer needed.
                self?.stopLocalServer()
                self?.finish(throwing: nil)
            }
            updater.checkForUpdates()
        }
    }

    func stopLocalServer() {
        localServer?.stop()
        localServer = nil
        activeFeedURL = nil
    }

    private func finish(throwing error: Error?) {
        guard let continuation = completion else { return }
        completion = nil
        userDriver?.onFailure = nil
        userDriver?.onInstallStarted = nil
        if let error {
            stopLocalServer()
            continuation.resume(throwing: error)
        } else {
            continuation.resume()
        }
    }

    // MARK: SPUUpdaterDelegate

    func feedURLString(for updater: SPUUpdater) -> String? {
        activeFeedURL
    }

    func updater(_ updater: SPUUpdater, didFinishUpdateCycleFor updateCheck: SPUUpdateCheck, error: (any Error)?) {
        if let error {
            log.error("Sparkle update cycle finished with error: \(error.localizedDescription, privacy: .public)")
            finish(throwing: error)
        } else {
            stopLocalServer()
            finish(throwing: nil)
        }
    }
}

/// Non-interactive `SPUUserDriver` invoked only after the user has explicitly confirmed installation.
@MainActor
private final class SparkleInstallDriver: NSObject, SPUUserDriver {
    private let log: Logger
    var expectedVersion: String?
    var onFailure: (@MainActor (String) -> Void)?
    var onInstallStarted: (@MainActor () -> Void)?

    init(log: Logger) {
        self.log = log
        super.init()
    }

    func show(_ request: SPUUpdatePermissionRequest, reply: @escaping (SUUpdatePermissionResponse) -> Void) {
        reply(SUUpdatePermissionResponse(automaticUpdateChecks: false, sendSystemProfile: false))
    }

    func showUserInitiatedUpdateCheck(cancellation: @escaping () -> Void) {}

    func showUpdateFound(with appcastItem: SUAppcastItem, state: SPUUserUpdateState, reply: @escaping (SPUUserUpdateChoice) -> Void) {
        if let expectedVersion, appcastItem.versionString != expectedVersion {
            log.error(
                "Sparkle feed version mismatch: expected \(expectedVersion, privacy: .public), got \(appcastItem.versionString, privacy: .public)")
            reply(.dismiss)
            onFailure?("Version mismatch")
            return
        }
        reply(.install)
    }

    func showUpdateReleaseNotes(with downloadData: SPUDownloadData) {}

    func showUpdateReleaseNotesFailedToDownloadWithError(_ error: any Error) {}

    func showUpdateNotFoundWithError(_ error: any Error, acknowledgement: @escaping () -> Void) {
        acknowledgement()
        onFailure?(error.localizedDescription)
    }

    func showUpdaterError(_ error: any Error, acknowledgement: @escaping () -> Void) {
        log.error("Sparkle reported an error: \(error.localizedDescription, privacy: .public)")
        acknowledgement()
        onFailure?(error.localizedDescription)
    }

    func showDownloadInitiated(cancellation: @escaping () -> Void) {}

    func showDownloadDidReceiveExpectedContentLength(_ expectedContentLength: UInt64) {}

    func showDownloadDidReceiveData(ofLength length: UInt64) {}

    func showDownloadDidStartExtractingUpdate() {}

    func showExtractionReceivedProgress(_ progress: Double) {}

    func showReady(toInstallAndRelaunch reply: @escaping (SPUUserUpdateChoice) -> Void) {
        onInstallStarted?()
        reply(.install)
    }

    func showInstallingUpdate(withApplicationTerminated applicationTerminated: Bool, retryTerminatingApplication: @escaping () -> Void) {}

    func showUpdateInstalledAndRelaunched(_ relaunched: Bool, acknowledgement: @escaping () -> Void) {
        acknowledgement()
    }

    func dismissUpdateInstallation() {}
}
