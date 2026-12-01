// SPDX-License-Identifier: GPL-3.0-only

import Foundation

/// Pure state and command rules for starring Keyfari on GitHub via the GitHub CLI (`gh`)
/// with a silent fallback to the default browser.
///
/// The target repository is fixed to `ProductCatalog.own` and never accepts arbitrary external names.
public enum GitHubStar {
    /// Fixed `owner/repo` slug derived from `ProductCatalog.own`.
    public static let repositorySlug = "\(ProductCatalog.author)/keyfari"

    /// GitHub REST endpoint used by `gh api` to star the repository.
    public static let apiPath = "user/starred/\(repositorySlug)"

    /// Pure argv array passed directly to `gh` without invoking a shell.
    public static let commandArguments = ["api", "-X", "PUT", apiPath, "--silent"]

    /// Maximum time to wait for `gh` before falling back to opening the browser.
    public static let timeout: Duration = .seconds(5)

    /// Common macOS locations checked before `PATH`, since GUI apps launch with a minimal `PATH`.
    public static let standardSearchDirectories = [
        "/opt/homebrew/bin",
        "/usr/local/bin",
        "/usr/bin",
    ]

    /// Ordered, deduplicated candidate paths for the `gh` executable.
    public static func candidateExecutablePaths(environmentPath: String?) -> [String] {
        var directories = standardSearchDirectories
        if let environmentPath {
            for entry in environmentPath.split(separator: ":") {
                let trimmed = entry.trimmingCharacters(in: .whitespacesAndNewlines)
                if !trimmed.isEmpty {
                    directories.append(trimmed)
                }
            }
        }
        var seen: Set<String> = []
        var paths: [String] = []
        for directory in directories {
            let cleaned = directory.count > 1 && directory.hasSuffix("/") ? String(directory.dropLast()) : directory
            let candidate = cleaned == "/" ? "/gh" : "\(cleaned)/gh"
            if seen.insert(candidate).inserted {
                paths.append(candidate)
            }
        }
        return paths
    }

    /// Returns the first executable `gh` path found across standard locations and `PATH`.
    public static func resolveExecutable(
        environmentPath: String?,
        isExecutable: (String) -> Bool
    ) -> String? {
        candidateExecutablePaths(environmentPath: environmentPath).first(where: isExecutable)
    }
}

/// Decision returned when the user clicks "Star on GitHub" or the menu bar Star item.
public enum GitHubStarStartAction: Sendable, Equatable {
    /// A CLI star attempt is already running; ignore the duplicate click.
    case ignore
    /// Already marked as starred locally; open the repository page in the browser.
    case openInBrowser
    /// Transitioned into the starring state; invoke the `gh` CLI.
    case runCLI
}

/// Outcome returned after a `gh` CLI star attempt completes.
public enum GitHubStarCompletion: Sendable, Equatable {
    /// `gh` succeeded; persist the local flag and show a brief thank-you message.
    case starred
    /// `gh` was unavailable, timed out, or failed; open the repository page silently.
    case fallbackToBrowser
}

/// Pure state machine for the Star button and menu action.
/// Holds only the locally persisted `starredSelf` flag and in-flight state; makes no network calls.
public struct GitHubStarState: Sendable, Equatable {
    public private(set) var starredSelf: Bool
    public private(set) var isStarring: Bool

    public init(starredSelf: Bool = false) {
        self.starredSelf = starredSelf
        self.isStarring = false
    }

    public mutating func beginAction() -> GitHubStarStartAction {
        if isStarring { return .ignore }
        if starredSelf { return .openInBrowser }
        isStarring = true
        return .runCLI
    }

    public mutating func completeCLI(succeeded: Bool) -> GitHubStarCompletion {
        isStarring = false
        if succeeded {
            starredSelf = true
            return .starred
        }
        return .fallbackToBrowser
    }
}
