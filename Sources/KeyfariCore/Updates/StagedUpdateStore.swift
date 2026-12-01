// SPDX-License-Identifier: GPL-3.0-only

import Foundation

/// Errors thrown when staging or verifying a downloaded update package on disk.
public enum StagedUpdateStoreError: Error, Equatable {
    case invalidFileName
    case lengthMismatch(expected: UInt64, actual: UInt64)
    case invalidSignature
    case emptyPayload
}

/// Manages verified staged update archives on disk with atomic writes, EdDSA verification, and cache cleanup.
///
/// Directory layout under `rootDirectory`:
/// - `<version>/Keyfari-<version>.dmg`
/// - `<version>/staged.json`
/// - `staging-<uuid>.part` / `staging-<uuid>-dir` (temporary, cleaned up on failure or next launch)
public struct StagedUpdateStore: Sendable {
    private static let manifestFileName = "staged.json"

    public let rootDirectory: URL
    public let verifier: UpdateSignatureVerifier

    public init(rootDirectory: URL, verifier: UpdateSignatureVerifier) {
        self.rootDirectory = rootDirectory
        self.verifier = verifier
    }

    /// Returns the safe file URL for a staged archive, ensuring the filename cannot escape the version folder.
    public func archiveURL(for staged: StagedUpdate) -> URL? {
        guard Self.isPlainFileName(staged.fileName) else { return nil }
        let versionDir = rootDirectory.appendingPathComponent(staged.item.version.rawValue, isDirectory: true)
        let candidate = versionDir.appendingPathComponent(staged.fileName, isDirectory: false)
        guard candidate.deletingLastPathComponent().standardizedFileURL == versionDir.standardizedFileURL else {
            return nil
        }
        return candidate
    }

    /// Verifies a temporary downloaded file's length and EdDSA signature, then commits it atomically into the cache.
    ///
    /// Takes ownership of `temporaryFile` (moves or deletes it). Any previously staged version remains
    /// untouched until verification succeeds, so failed downloads never destroy an existing valid cache.
    public func commitDownloadedFile(at temporaryFile: URL, for item: AppcastItem) throws -> StagedUpdate {
        let fm = FileManager.default
        defer { try? fm.removeItem(at: temporaryFile) }

        let fileName = Self.safeFileName(for: item)
        guard Self.isPlainFileName(fileName) else {
            throw StagedUpdateStoreError.invalidFileName
        }

        let attributes = try fm.attributesOfItem(atPath: temporaryFile.path)
        let actualSize = (attributes[.size] as? NSNumber)?.uint64Value ?? 0
        guard actualSize > 0 else {
            throw StagedUpdateStoreError.emptyPayload
        }
        if let expected = item.length, expected > 0, actualSize != expected {
            throw StagedUpdateStoreError.lengthMismatch(expected: expected, actual: actualSize)
        }
        guard verifier.isValid(base64Signature: item.edSignature, forFileAt: temporaryFile) else {
            throw StagedUpdateStoreError.invalidSignature
        }

        try fm.createDirectory(at: rootDirectory, withIntermediateDirectories: true)
        let stagingDir = rootDirectory.appendingPathComponent("staging-\(UUID().uuidString)", isDirectory: true)
        try fm.createDirectory(at: stagingDir, withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: stagingDir) }

        let stagedArchive = stagingDir.appendingPathComponent(fileName, isDirectory: false)
        try fm.moveItem(at: temporaryFile, to: stagedArchive)

        let staged = StagedUpdate(item: item, fileName: fileName, fileSize: actualSize)
        let manifestData = try JSONEncoder().encode(staged)
        let manifestURL = stagingDir.appendingPathComponent(Self.manifestFileName, isDirectory: false)
        try manifestData.write(to: manifestURL, options: .atomic)

        let finalDir = rootDirectory.appendingPathComponent(item.version.rawValue, isDirectory: true)
        if fm.fileExists(atPath: finalDir.path) {
            try fm.removeItem(at: finalDir)
        }
        try fm.moveItem(at: stagingDir, to: finalDir)
        return staged
    }

    /// Re-verifies that a staged archive still exists on disk with the expected size and valid EdDSA signature.
    public func verify(_ staged: StagedUpdate) -> Bool {
        guard let url = archiveURL(for: staged) else { return false }
        let fm = FileManager.default
        guard let attrs = try? fm.attributesOfItem(atPath: url.path),
            let actualSize = (attrs[.size] as? NSNumber)?.uint64Value,
            actualSize > 0,
            actualSize == staged.fileSize
        else {
            return false
        }
        if let expected = staged.item.length, expected > 0, actualSize != expected {
            return false
        }
        return verifier.isValid(base64Signature: staged.item.edSignature, forFileAt: url)
    }

    /// Scans the cache root and returns the highest-version verified staged update newer than `currentVersion`.
    public func loadLatestValid(newerThan currentVersion: UpdateVersion) -> StagedUpdate? {
        let fm = FileManager.default
        guard let entries = try? fm.contentsOfDirectory(atPath: rootDirectory.path) else { return nil }
        var best: StagedUpdate?
        for entry in entries {
            guard let version = UpdateVersion(entry), version > currentVersion else { continue }
            let manifestURL =
                rootDirectory
                .appendingPathComponent(entry, isDirectory: true)
                .appendingPathComponent(Self.manifestFileName, isDirectory: false)
            guard let data = try? Data(contentsOf: manifestURL),
                let staged = try? JSONDecoder().decode(StagedUpdate.self, from: data),
                staged.item.version == version,
                verify(staged)
            else {
                continue
            }
            if let existing = best {
                if staged.item.version > existing.item.version {
                    best = staged
                }
            } else {
                best = staged
            }
        }
        return best
    }

    /// Deletes obsolete version directories and leftover temp files while keeping `keepingVersion` intact.
    public func cleanup(currentVersion: UpdateVersion, keeping keepingVersion: UpdateVersion?) {
        let fm = FileManager.default
        guard let entries = try? fm.contentsOfDirectory(atPath: rootDirectory.path) else { return }
        let obsolete = UpdatePolicy.obsoleteCacheEntries(
            entries: entries,
            currentVersion: currentVersion,
            activeStagedVersion: keepingVersion
        )
        for entry in obsolete {
            let target = rootDirectory.appendingPathComponent(entry)
            try? fm.removeItem(at: target)
        }
    }

    private static func safeFileName(for item: AppcastItem) -> String {
        let candidate = item.enclosureURL.lastPathComponent
        if isPlainFileName(candidate), candidate.lowercased().hasSuffix(".dmg") {
            return candidate
        }
        return "Keyfari-\(item.version.rawValue).dmg"
    }

    private static func isPlainFileName(_ name: String) -> Bool {
        !name.isEmpty
            && name != "."
            && name != ".."
            && !name.contains("/")
            && !name.contains("\\")
            && !name.contains("\0")
    }
}
