// SPDX-License-Identifier: GPL-3.0-only

import CryptoKit
import Foundation
import Testing

@testable import KeyfariCore

private let validEdSignature = Data(repeating: 0xAB, count: 64).base64EncodedString()
private let secondEdSignature = Data(repeating: 0xCD, count: 64).base64EncodedString()

@Suite struct UpdatesTests {
    // MARK: Version comparison

    @Test func comparesVersionsNumericallyAndHandlesPrerelease() throws {
        let v1 = try #require(UpdateVersion("1.0.0"))
        let v1Short = try #require(UpdateVersion("1.0"))
        let v1Pre = try #require(UpdateVersion("1.0.0-beta.1"))
        let v1Pre2 = try #require(UpdateVersion("1.0.0-beta.2"))
        let v4 = try #require(UpdateVersion("v4.0.0"))
        let v10 = try #require(UpdateVersion("10.0.0"))

        #expect(v1 == v1Short)
        #expect(v1Pre < v1Pre2)
        #expect(v1Pre2 < v1)
        #expect(v1 < v4)
        #expect(v4 < v10)
        #expect(UpdateVersion("") == nil)
        #expect(UpdateVersion("1.a.0") == nil)
        #expect(UpdateVersion("1..0") == nil)
    }

    // MARK: Appcast parsing and target selection

    @Test func jumpsDirectlyFromV1ToLatestCompatibleFullTargetV4() throws {
        let xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle">
              <channel>
                <title>Keyfari</title>
                <item>
                  <title>5.0.0</title>
                  <sparkle:version>5.0.0</sparkle:version>
                  <sparkle:shortVersionString>5.0.0</sparkle:shortVersionString>
                  <sparkle:minimumSystemVersion>15.0</sparkle:minimumSystemVersion>
                  <enclosure url="https://github.com/hodgekou/keyfari/releases/download/v5.0.0/Keyfari-5.0.0.dmg" sparkle:edSignature="\(validEdSignature)" length="5000" type="application/octet-stream"/>
                </item>
                <item>
                  <title>4.0.0</title>
                  <sparkle:version>4.0.0</sparkle:version>
                  <sparkle:shortVersionString>4.0.0</sparkle:shortVersionString>
                  <sparkle:minimumSystemVersion>14.0</sparkle:minimumSystemVersion>
                  <description><![CDATA[<h3>Added</h3><ul><li>Direct upgrade to v4</li></ul>]]></description>
                  <sparkle:deltas>
                    <enclosure url="https://github.com/hodgekou/keyfari/releases/download/v4.0.0/Keyfari-3-to-4.delta" sparkle:deltaFrom="3.0.0" sparkle:edSignature="\(secondEdSignature)" length="500"/>
                  </sparkle:deltas>
                  <enclosure url="https://github.com/hodgekou/keyfari/releases/download/v4.0.0/Keyfari-4.0.0.dmg" sparkle:edSignature="\(validEdSignature)" length="4000" type="application/octet-stream"/>
                </item>
                <item>
                  <title>2.0.0</title>
                  <sparkle:version>2.0.0</sparkle:version>
                  <sparkle:shortVersionString>2.0.0</sparkle:shortVersionString>
                  <sparkle:minimumSystemVersion>14.0</sparkle:minimumSystemVersion>
                  <enclosure url="https://github.com/hodgekou/keyfari/releases/download/v2.0.0/Keyfari-2.0.0.dmg" sparkle:edSignature="\(validEdSignature)" length="2000" type="application/octet-stream"/>
                </item>
              </channel>
            </rss>
            """
        let items = try AppcastFeed.parse(Data(xml.utf8))
        #expect(items.count == 3)

        let macOS14 = UpdateEnvironment(
            currentVersion: try #require(UpdateVersion("1.0.0")),
            osVersion: try #require(UpdateVersion("14.6.0")),
            architecture: "arm64"
        )
        let target = try #require(AppcastFeed.selectLatestCompatible(from: items, for: macOS14))
        #expect(target.version == UpdateVersion("4.0.0"))
        #expect(target.enclosureURL.lastPathComponent == "Keyfari-4.0.0.dmg")
        #expect(target.plainReleaseNotes?.contains("Direct upgrade to v4") == true)

        // On macOS 15, v5.0.0 becomes compatible and is chosen directly from v1.0.0.
        let macOS15 = UpdateEnvironment(
            currentVersion: try #require(UpdateVersion("1.0.0")),
            osVersion: try #require(UpdateVersion("15.1.0")),
            architecture: "arm64"
        )
        let target15 = try #require(AppcastFeed.selectLatestCompatible(from: items, for: macOS15))
        #expect(target15.version == UpdateVersion("5.0.0"))
    }

    @Test func rejectsIncompatiblePlatformsInsecureURLsBadSignaturesAndWrongChannels() throws {
        let xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle">
              <channel>
                <item>
                  <sparkle:version>9.0.0</sparkle:version>
                  <enclosure url="https://example.com/win.exe" sparkle:os="windows" sparkle:edSignature="\(validEdSignature)" length="100"/>
                </item>
                <item>
                  <sparkle:version>8.0.0</sparkle:version>
                  <sparkle:channel>beta</sparkle:channel>
                  <enclosure url="https://example.com/beta.dmg" sparkle:edSignature="\(validEdSignature)" length="100"/>
                </item>
                <item>
                  <sparkle:version>7.0.0</sparkle:version>
                  <enclosure url="http://example.com/insecure.dmg" sparkle:edSignature="\(validEdSignature)" length="100"/>
                </item>
                <item>
                  <sparkle:version>6.0.0</sparkle:version>
                  <enclosure url="https://example.com/badsig.dmg" sparkle:edSignature="not-a-64-byte-sig" length="100"/>
                </item>
                <item>
                  <sparkle:version>5.0.0</sparkle:version>
                  <sparkle:hardwareRequirements>arm64</sparkle:hardwareRequirements>
                  <enclosure url="https://example.com/arm64-only.dmg" sparkle:edSignature="\(validEdSignature)" length="100"/>
                </item>
                <item>
                  <sparkle:version>4.0.0</sparkle:version>
                  <enclosure url="https://example.com/universal.dmg" sparkle:os="macos" sparkle:edSignature="\(validEdSignature)" length="100"/>
                </item>
              </channel>
            </rss>
            """
        let items = try AppcastFeed.parse(Data(xml.utf8))
        let intelEnv = UpdateEnvironment(
            currentVersion: try #require(UpdateVersion("1.0.0")),
            osVersion: try #require(UpdateVersion("14.0")),
            architecture: "x86_64"
        )
        let selected = try #require(AppcastFeed.selectLatestCompatible(from: items, for: intelEnv))
        #expect(selected.version == UpdateVersion("4.0.0"))
    }

    @Test func cacheCleanupPreservesActiveStagedVersionAndRemovesStaleAndTempEntries() throws {
        let current = try #require(UpdateVersion("2.0.0"))
        let staged = try #require(UpdateVersion("4.0.0"))
        let obsolete = UpdatePolicy.obsoleteCacheEntries(
            entries: ["1.0.0", "2.0.0", "3.0.0", "4.0.0", "staging-abc.part", "download.part", "garbage"],
            currentVersion: current,
            activeStagedVersion: staged
        )
        #expect(Set(obsolete) == Set(["1.0.0", "2.0.0", "3.0.0", "staging-abc.part", "download.part", "garbage"]))
    }

    // MARK: Async coordinator tests

    @Test @MainActor func backgroundCheckPreDownloadsLatestFullTargetAndWaitsForUserConfirmation() async throws {
        let v1 = try #require(UpdateVersion("1.0.0"))
        let v4 = try makeItem(version: "4.0.0", signature: validEdSignature)
        let backend = MockUpdateBackend(currentVersion: v1, feedResponses: [.updateAvailable(v4)])
        let presenter = MockUpdatePresenter(choices: [.later])
        let coordinator = UpdateCoordinator(backend: backend, presenter: presenter, automaticUpdatesEnabled: true)

        await coordinator.runBackgroundCheck()?.value

        #expect(await backend.downloadedVersions == ["4.0.0"])
        #expect(await backend.installedVersions.isEmpty)
        #expect(coordinator.stagedUpdate?.item.version == v4.version)
        #expect(presenter.promptedVersions == ["4.0.0"])
        #expect(await backend.cleanedKeeping.last == v4.version)
    }

    @Test @MainActor func preInstallRecheckRefreshesStaleCacheInBackgroundAndReprompts() async throws {
        let v1 = try #require(UpdateVersion("1.0.0"))
        let v2 = try makeItem(version: "2.0.0", signature: validEdSignature)
        let v4 = try makeItem(version: "4.0.0", signature: secondEdSignature)

        // Check 1 (background): v2 available -> downloaded -> user clicks "Update and Restart".
        // Check 2 (pre-install recheck for v2): server now has v4 -> prepares v4 -> re-prompts.
        // Check 3 (pre-install recheck for v4): server still has v4 -> installs v4!
        let backend = MockUpdateBackend(
            currentVersion: v1,
            feedResponses: [
                .updateAvailable(v2),
                .updateAvailable(v4),
                .updateAvailable(v4),
            ]
        )
        let presenter = MockUpdatePresenter(choices: [.installNow, .installNow])
        let coordinator = UpdateCoordinator(backend: backend, presenter: presenter, automaticUpdatesEnabled: true)

        await coordinator.runBackgroundCheck()?.value

        #expect(await backend.downloadedVersions == ["2.0.0", "4.0.0"])
        #expect(presenter.promptedVersions == ["2.0.0", "4.0.0"])
        #expect(presenter.notices == [.preparingNewerInBackground(newerVersion: "4.0.0")])
        #expect(await backend.installedVersions == ["4.0.0"])
        #expect(await backend.cleanedKeeping.last == v4.version)
    }

    @Test @MainActor func offlinePreInstallRecheckKeepsStagedCacheAndPromptsRetryLater() async throws {
        let v1 = try #require(UpdateVersion("1.0.0"))
        let v2 = try makeItem(version: "2.0.0", signature: validEdSignature)
        let stagedV2 = StagedUpdate(item: v2, fileName: "Keyfari-2.0.0.dmg", fileSize: 2048)

        let backend = MockUpdateBackend(
            currentVersion: v1,
            initialStaged: stagedV2,
            feedResponses: [.offlineOrFailed("The Internet connection appears to be offline.")]
        )
        let presenter = MockUpdatePresenter(choices: [.installNow])
        let coordinator = UpdateCoordinator(backend: backend, presenter: presenter, automaticUpdatesEnabled: true)

        await coordinator.restoreStagedState()
        #expect(coordinator.stagedUpdate == stagedV2)

        await coordinator.installStagedIfAvailable()?.value

        #expect(coordinator.stagedUpdate == stagedV2)
        #expect(await backend.installedVersions.isEmpty)
        #expect(presenter.notices == [.offlinePreservingCache(stagedVersion: "2.0.0")])
        // Cleanup must never have been asked to wipe the staged update.
        let keptHistory = await backend.cleanedKeeping
        #expect(!keptHistory.contains(nil))
    }

    @Test @MainActor func failedNewerDownloadPreservesExistingValidStagedCache() async throws {
        let v1 = try #require(UpdateVersion("1.0.0"))
        let v2 = try makeItem(version: "2.0.0", signature: validEdSignature)
        let v4 = try makeItem(version: "4.0.0", signature: secondEdSignature)
        let stagedV2 = StagedUpdate(item: v2, fileName: "Keyfari-2.0.0.dmg", fileSize: 2048)

        let backend = MockUpdateBackend(
            currentVersion: v1,
            initialStaged: stagedV2,
            feedResponses: [.updateAvailable(v4)],
            failDownloadForVersions: ["4.0.0"]
        )
        let presenter = MockUpdatePresenter(choices: [.installNow])
        let coordinator = UpdateCoordinator(backend: backend, presenter: presenter, automaticUpdatesEnabled: true)

        await coordinator.restoreStagedState()
        await coordinator.installStagedIfAvailable()?.value

        #expect(coordinator.stagedUpdate == stagedV2)
        #expect(await backend.installedVersions.isEmpty)
        #expect(
            presenter.notices == [
                .preparingNewerInBackground(newerVersion: "4.0.0"),
                .downloadFailed(version: "4.0.0"),
            ])
        // Cleanup preserved v2 instead of wiping it.
        #expect(await backend.cleanedKeeping.last == v2.version)
    }

    @Test @MainActor func respectsUserSettingDisablingAutomaticChecksAndAllowsManualCheck() async throws {
        let v1 = try #require(UpdateVersion("1.0.0"))
        let v4 = try makeItem(version: "4.0.0", signature: validEdSignature)
        let backend = MockUpdateBackend(currentVersion: v1, feedResponses: [.updateAvailable(v4)])
        let presenter = MockUpdatePresenter(choices: [.later])
        let coordinator = UpdateCoordinator(backend: backend, presenter: presenter, automaticUpdatesEnabled: false)

        // Background check is ignored when disabled.
        let bgTask = coordinator.runBackgroundCheck()
        #expect(bgTask == nil)
        #expect(await backend.fetchCount == 0)

        // Manual check still works even when automatic checks are disabled.
        await coordinator.runUserCheck()?.value
        #expect(await backend.fetchCount == 1)
        #expect(await backend.downloadedVersions == ["4.0.0"])
        #expect(presenter.promptedVersions == ["4.0.0"])
    }

    @Test @MainActor func concurrentManualCheckPromotesInFlightBackgroundCheckInsteadOfDuplicating() async throws {
        let v1 = try #require(UpdateVersion("1.0.0"))
        let backend = MockUpdateBackend(currentVersion: v1, feedResponses: [.upToDate], fetchDelayNanoseconds: 50_000_000)
        let presenter = MockUpdatePresenter(choices: [])
        let coordinator = UpdateCoordinator(backend: backend, presenter: presenter, automaticUpdatesEnabled: true)

        let first = coordinator.runBackgroundCheck()
        let second = coordinator.runUserCheck()
        #expect(first != nil)
        #expect(second != nil)
        await second?.value

        // Only a single network fetch happened, and the promoted user check still showed the up-to-date notice.
        #expect(await backend.fetchCount == 1)
        #expect(presenter.notices == [.upToDate(currentVersion: "1.0.0")])
    }

    @Test @MainActor func corruptedStagedFileIsRedownloadedBeforeInstalling() async throws {
        let v1 = try #require(UpdateVersion("1.0.0"))
        let v4 = try makeItem(version: "4.0.0", signature: validEdSignature)
        let stagedV4 = StagedUpdate(item: v4, fileName: "Keyfari-4.0.0.dmg", fileSize: 4096)

        let backend = MockUpdateBackend(
            currentVersion: v1,
            initialStaged: stagedV4,
            feedResponses: [.updateAvailable(v4)],
            stagedIntact: false
        )
        let presenter = MockUpdatePresenter(choices: [.installNow])
        let coordinator = UpdateCoordinator(backend: backend, presenter: presenter, automaticUpdatesEnabled: true)

        await coordinator.restoreStagedState()
        await coordinator.installStagedIfAvailable()?.value

        #expect(await backend.downloadedVersions == ["4.0.0"])
        #expect(await backend.installedVersions == ["4.0.0"])
    }

    @Test @MainActor func installFailureRecoversCleanlyAndAllowsRetry() async throws {
        let v1 = try #require(UpdateVersion("1.0.0"))
        let v4 = try makeItem(version: "4.0.0", signature: validEdSignature)
        let stagedV4 = StagedUpdate(item: v4, fileName: "Keyfari-4.0.0.dmg", fileSize: 4096)

        let backend = MockUpdateBackend(
            currentVersion: v1,
            initialStaged: stagedV4,
            feedResponses: [.updateAvailable(v4), .updateAvailable(v4)],
            failFirstInstall: true
        )
        let presenter = MockUpdatePresenter(choices: [.installNow, .installNow])
        let coordinator = UpdateCoordinator(backend: backend, presenter: presenter, automaticUpdatesEnabled: true)

        await coordinator.restoreStagedState()
        await coordinator.installStagedIfAvailable()?.value
        #expect(!coordinator.isInstalling)
        #expect(presenter.notices == [.installFailed(version: "4.0.0")])
        #expect(coordinator.stagedUpdate == stagedV4)

        // Retry succeeds cleanly.
        await coordinator.installStagedIfAvailable()?.value
        #expect(await backend.installedVersions == ["4.0.0"])
    }

    @Test func singleItemAppcastRoundTripsValidXML() throws {
        let item = try makeItem(version: "4.0.0", signature: validEdSignature)
        let localURL = try #require(URL(string: "http://127.0.0.1:42424/token/Keyfari-4.0.0.dmg"))
        let xmlData = AppcastFeed.renderSingleItemAppcast(for: item, localEnclosureURL: localURL, fileSize: 4096)
        let parsed = try AppcastFeed.parse(xmlData)
        #expect(parsed.count == 1)
        #expect(parsed[0].version == item.version)
        #expect(parsed[0].enclosureURL == localURL)
        #expect(parsed[0].edSignature == validEdSignature)
        #expect(parsed[0].length == 4096)
    }

    @Test func stagedUpdateStoreVerifiesEd25519SignatureDetectsTamperingAndCleansObsoleteCache() throws {
        let privateKey = Curve25519.Signing.PrivateKey()
        let publicKeyBase64 = privateKey.publicKey.rawRepresentation.base64EncodedString()
        let verifier = try #require(UpdateSignatureVerifier(base64PublicKey: publicKeyBase64))

        let root = FileManager.default.temporaryDirectory.appendingPathComponent("keyfari-update-test-\(UUID().uuidString)", isDirectory: true)
        defer { try? FileManager.default.removeItem(at: root) }
        let store = StagedUpdateStore(rootDirectory: root, verifier: verifier)

        let payloadV2 = Data("keyfari-dmg-payload-v2".utf8)
        let sigV2 = try privateKey.signature(for: payloadV2).base64EncodedString()
        let itemV2 = AppcastItem(
            version: try #require(UpdateVersion("2.0.0")),
            shortVersion: "2.0.0",
            enclosureURL: try #require(URL(string: "https://github.com/hodgekou/keyfari/releases/download/v2.0.0/Keyfari-2.0.0.dmg")),
            edSignature: sigV2,
            length: UInt64(payloadV2.count)
        )

        let tempV2 = root.appendingPathComponent("staging-v2.part")
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        try payloadV2.write(to: tempV2)
        let stagedV2 = try store.commitDownloadedFile(at: tempV2, for: itemV2)
        #expect(store.verify(stagedV2))
        #expect(store.loadLatestValid(newerThan: try #require(UpdateVersion("1.0.0"))) == stagedV2)

        // Bad signature is rejected without touching the existing valid staged v2.
        let tamperedPayload = Data("tampered-payload-v4".utf8)
        let tempBad = root.appendingPathComponent("staging-bad.part")
        try tamperedPayload.write(to: tempBad)
        let badItemV4 = AppcastItem(
            version: try #require(UpdateVersion("4.0.0")),
            shortVersion: "4.0.0",
            enclosureURL: try #require(URL(string: "https://github.com/hodgekou/keyfari/releases/download/v4.0.0/Keyfari-4.0.0.dmg")),
            edSignature: sigV2,
            length: UInt64(tamperedPayload.count)
        )
        #expect(throws: StagedUpdateStoreError.invalidSignature) {
            _ = try store.commitDownloadedFile(at: tempBad, for: badItemV4)
        }
        #expect(store.verify(stagedV2))
        #expect(!FileManager.default.fileExists(atPath: tempBad.path))

        // Valid v4 commits cleanly, and cleanup deletes v2 and temp files while preserving v4.
        let payloadV4 = Data("keyfari-dmg-payload-v4-verified".utf8)
        let sigV4 = try privateKey.signature(for: payloadV4).base64EncodedString()
        let itemV4 = AppcastItem(
            version: try #require(UpdateVersion("4.0.0")),
            shortVersion: "4.0.0",
            enclosureURL: try #require(URL(string: "https://github.com/hodgekou/keyfari/releases/download/v4.0.0/Keyfari-4.0.0.dmg")),
            edSignature: sigV4,
            length: UInt64(payloadV4.count)
        )
        let tempV4 = root.appendingPathComponent("staging-v4.part")
        try payloadV4.write(to: tempV4)
        let stagedV4 = try store.commitDownloadedFile(at: tempV4, for: itemV4)

        let leftoverTemp = root.appendingPathComponent("staging-leftover.part")
        try Data("partial".utf8).write(to: leftoverTemp)

        store.cleanup(currentVersion: try #require(UpdateVersion("1.0.0")), keeping: stagedV4.item.version)
        #expect(store.verify(stagedV4))
        #expect(!FileManager.default.fileExists(atPath: root.appendingPathComponent("2.0.0").path))
        #expect(!FileManager.default.fileExists(atPath: leftoverTemp.path))

        // Tampering with the staged DMG on disk is caught before installation.
        let archiveURL = try #require(store.archiveURL(for: stagedV4))
        try Data("corrupted-after-staging-same-len!".utf8).write(to: archiveURL)
        #expect(!store.verify(stagedV4))
    }

    // MARK: Helpers

    private func makeItem(version: String, signature: String) throws -> AppcastItem {
        let parsed = try #require(UpdateVersion(version))
        let url = try #require(URL(string: "https://github.com/hodgekou/keyfari/releases/download/v\(version)/Keyfari-\(version).dmg"))
        return AppcastItem(
            version: parsed,
            shortVersion: version,
            enclosureURL: url,
            edSignature: signature,
            length: 4096,
            minimumSystemVersion: UpdateVersion("14.0")
        )
    }
}

private enum MockUpdateError: Error {
    case downloadFailed
    case installFailed
}

private actor MockUpdateBackend: UpdateBackend {
    let currentVersion: UpdateVersion
    private var feedResponses: [FeedCheckOutcome]
    private var stagedOnDisk: StagedUpdate?
    private let failDownloadForVersions: Set<String>
    private let fetchDelayNanoseconds: UInt64
    private var stagedIntact: Bool
    private var failFirstInstall: Bool

    private(set) var fetchCount = 0
    private(set) var downloadedVersions: [String] = []
    private(set) var installedVersions: [String] = []
    private(set) var cleanedKeeping: [UpdateVersion?] = []

    init(
        currentVersion: UpdateVersion,
        initialStaged: StagedUpdate? = nil,
        feedResponses: [FeedCheckOutcome],
        failDownloadForVersions: Set<String> = [],
        fetchDelayNanoseconds: UInt64 = 0,
        stagedIntact: Bool = true,
        failFirstInstall: Bool = false
    ) {
        self.currentVersion = currentVersion
        self.stagedOnDisk = initialStaged
        self.feedResponses = feedResponses
        self.failDownloadForVersions = failDownloadForVersions
        self.fetchDelayNanoseconds = fetchDelayNanoseconds
        self.stagedIntact = stagedIntact
        self.failFirstInstall = failFirstInstall
    }

    func fetchLatestCompatible() async -> FeedCheckOutcome {
        fetchCount += 1
        if fetchDelayNanoseconds > 0 {
            try? await Task.sleep(nanoseconds: fetchDelayNanoseconds)
        }
        guard !feedResponses.isEmpty else { return .upToDate }
        return feedResponses.removeFirst()
    }

    func loadValidStagedUpdate() async -> StagedUpdate? {
        stagedOnDisk
    }

    func verifyStagedUpdate(_ staged: StagedUpdate) async -> Bool {
        stagedIntact && stagedOnDisk == staged
    }

    func downloadAndStage(_ item: AppcastItem) async throws -> StagedUpdate {
        if failDownloadForVersions.contains(item.shortVersion) {
            throw MockUpdateError.downloadFailed
        }
        downloadedVersions.append(item.shortVersion)
        let staged = StagedUpdate(item: item, fileName: "Keyfari-\(item.shortVersion).dmg", fileSize: item.length ?? 4096)
        stagedOnDisk = staged
        stagedIntact = true
        return staged
    }

    func cleanupCache(keeping stagedVersion: UpdateVersion?) async {
        cleanedKeeping.append(stagedVersion)
        if let stagedOnDisk, stagedOnDisk.item.version != stagedVersion {
            self.stagedOnDisk = nil
        }
    }

    func installAndRestart(_ staged: StagedUpdate) async throws {
        if failFirstInstall {
            failFirstInstall = false
            throw MockUpdateError.installFailed
        }
        installedVersions.append(staged.item.shortVersion)
    }
}

@MainActor
private final class MockUpdatePresenter: UpdatePresenter {
    private var choices: [UpdatePromptChoice]
    private(set) var promptedVersions: [String] = []
    private(set) var notices: [UpdateNotice] = []
    private(set) var lastStaged: StagedUpdate?

    init(choices: [UpdatePromptChoice]) {
        self.choices = choices
    }

    func updateStateDidChange(stagedUpdate: StagedUpdate?, isCheckingOrDownloading: Bool) {
        lastStaged = stagedUpdate
    }

    func promptToInstall(_ staged: StagedUpdate) async -> UpdatePromptChoice {
        promptedVersions.append(staged.item.shortVersion)
        return choices.isEmpty ? .later : choices.removeFirst()
    }

    func showNotice(_ notice: UpdateNotice) {
        notices.append(notice)
    }
}
