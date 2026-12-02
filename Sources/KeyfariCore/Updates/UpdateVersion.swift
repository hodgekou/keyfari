// SPDX-License-Identifier: GPL-3.0-only

import Foundation

/// A comparable version number such as `0.6.1` or `14.5.0`.
///
/// Numeric dot-separated components are compared left to right with trailing zeros ignored
/// (`14.0` equals `14.0.0`). An optional prerelease suffix (for example `1.0.0-beta.1`) sorts
/// before the matching release (`1.0.0`).
public struct UpdateVersion: Sendable, Hashable, Comparable, Codable, CustomStringConvertible {
    public let rawValue: String
    public let core: [Int]
    public let prerelease: [String]

    public var description: String { rawValue }

    public init(major: Int, minor: Int, patch: Int) {
        let clampedMajor = max(0, major)
        let clampedMinor = max(0, minor)
        let clampedPatch = max(0, patch)
        self.rawValue = "\(clampedMajor).\(clampedMinor).\(clampedPatch)"
        self.core = [clampedMajor, clampedMinor, clampedPatch]
        self.prerelease = []
    }

    public init?(_ string: String) {
        let trimmed = string.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        let stripped = trimmed.hasPrefix("v") || trimmed.hasPrefix("V") ? String(trimmed.dropFirst()) : trimmed
        let withoutBuild = stripped.split(separator: "+", maxSplits: 1, omittingEmptySubsequences: false).first.map(String.init) ?? stripped
        let parts = withoutBuild.split(separator: "-", maxSplits: 1, omittingEmptySubsequences: false)
        let coreText = String(parts[0])
        guard !coreText.isEmpty else { return nil }

        let segments = coreText.split(separator: ".", omittingEmptySubsequences: false)
        var numbers: [Int] = []
        numbers.reserveCapacity(segments.count)
        for segment in segments {
            guard !segment.isEmpty, segment.allSatisfy(\.isASCII), segment.allSatisfy(\.isNumber),
                let value = Int(segment), value >= 0
            else {
                return nil
            }
            numbers.append(value)
        }

        let pre: [String]
        if parts.count == 2 {
            let preText = String(parts[1])
            guard !preText.isEmpty else { return nil }
            let preSegments = preText.split(separator: ".", omittingEmptySubsequences: false).map(String.init)
            guard preSegments.allSatisfy({ !$0.isEmpty }) else { return nil }
            pre = preSegments
        } else {
            pre = []
        }

        self.rawValue = stripped
        self.core = numbers
        self.prerelease = pre
    }

    public init(from decoder: Decoder) throws {
        let container = try decoder.singleValueContainer()
        let raw = try container.decode(String.self)
        guard let parsed = UpdateVersion(raw) else {
            throw DecodingError.dataCorruptedError(in: container, debugDescription: "Invalid version: \(raw)")
        }
        self = parsed
    }

    public func encode(to encoder: Encoder) throws {
        var container = encoder.singleValueContainer()
        try container.encode(rawValue)
    }

    public static func == (lhs: UpdateVersion, rhs: UpdateVersion) -> Bool {
        normalizedCore(lhs.core) == normalizedCore(rhs.core) && lhs.prerelease == rhs.prerelease
    }

    public func hash(into hasher: inout Hasher) {
        hasher.combine(normalizedCore(core))
        hasher.combine(prerelease)
    }

    public static func < (lhs: UpdateVersion, rhs: UpdateVersion) -> Bool {
        let count = max(lhs.core.count, rhs.core.count)
        for index in 0..<count {
            let left = index < lhs.core.count ? lhs.core[index] : 0
            let right = index < rhs.core.count ? rhs.core[index] : 0
            if left != right { return left < right }
        }
        // Release sorts after prerelease when core components match.
        switch (lhs.prerelease.isEmpty, rhs.prerelease.isEmpty) {
        case (true, true): return false
        case (true, false): return false
        case (false, true): return true
        case (false, false):
            let preCount = max(lhs.prerelease.count, rhs.prerelease.count)
            for index in 0..<preCount {
                if index >= lhs.prerelease.count { return true }
                if index >= rhs.prerelease.count { return false }
                let left = lhs.prerelease[index]
                let right = rhs.prerelease[index]
                if left == right { continue }
                if let leftNum = Int(left), let rightNum = Int(right) {
                    return leftNum < rightNum
                }
                return left < right
            }
            return false
        }
    }
}

private func normalizedCore(_ components: [Int]) -> [Int] {
    var result = components
    while result.count > 1, result.last == 0 {
        result.removeLast()
    }
    return result
}
