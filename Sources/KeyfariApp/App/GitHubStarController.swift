// SPDX-License-Identifier: GPL-3.0-only

import Foundation
import KeyfariCore
import Observation
import OverlayKit
import os

/// Coordinates starring Keyfari on GitHub via the local `gh` CLI, falling back silently to the
/// default browser when `gh` is unavailable or fails.
@MainActor
@Observable
final class GitHubStarController {
    private static let starredSelfKey = "starredSelf"

    @ObservationIgnored private let defaults: UserDefaults
    private var state: GitHubStarState
    /// Stored here rather than in `@State` because Command Line Tools ship without SwiftUI's macro plugin.
    var isHoveringStarButton = false

    var hasStarred: Bool { state.starredSelf }
    var isStarring: Bool { state.isStarring }

    init(defaults: UserDefaults = .standard) {
        self.defaults = defaults
        // Reads only the local flag; opening the About view never triggers a network request.
        state = GitHubStarState(starredSelf: defaults.bool(forKey: Self.starredSelfKey))
    }

    func openRepositoryInBrowser() {
        ProductLinks.open(ProductCatalog.own.repositoryURL)
    }

    func starOrOpen() {
        switch state.beginAction() {
        case .ignore:
            return
        case .openInBrowser:
            openRepositoryInBrowser()
        case .runCLI:
            Task { [weak self] in
                let succeeded = await Task.detached(priority: .userInitiated) {
                    await Self.runGitHubCLI()
                }.value
                guard let self else { return }
                switch self.state.completeCLI(succeeded: succeeded) {
                case .starred:
                    self.defaults.set(true, forKey: Self.starredSelfKey)
                    Toast.show(tr("Thanks! Starred Keyfari on GitHub."), for: .seconds(3))
                case .fallbackToBrowser:
                    self.openRepositoryInBrowser()
                }
            }
        }
    }

    /// Invokes `gh` directly via argv (no shell) with a short timeout and discards all stdio so
    /// prompts cannot hang and no credentials or responses are ever logged.
    private nonisolated static func runGitHubCLI() async -> Bool {
        let environmentPath = ProcessInfo.processInfo.environment["PATH"]
        guard
            let executablePath = GitHubStar.resolveExecutable(
                environmentPath: environmentPath,
                isExecutable: { FileManager.default.isExecutableFile(atPath: $0) }
            )
        else {
            return false
        }

        let process = Process()
        process.executableURL = URL(fileURLWithPath: executablePath)
        process.arguments = GitHubStar.commandArguments
        var environment = ProcessInfo.processInfo.environment
        environment["GH_PROMPT_DISABLED"] = "1"
        environment["NO_COLOR"] = "1"
        process.environment = environment
        process.standardInput = FileHandle.nullDevice
        process.standardOutput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice

        return await withCheckedContinuation { continuation in
            struct WaitState: Sendable {
                var settled = false
                var timeoutTask: Task<Void, Never>?
            }

            let waitState = OSAllocatedUnfairLock(initialState: WaitState())
            let finish: @Sendable (Bool) -> Void = { result in
                let decision: (shouldResume: Bool, timeoutTask: Task<Void, Never>?) = waitState.withLock { state in
                    guard !state.settled else { return (false, nil) }
                    state.settled = true
                    let task = state.timeoutTask
                    state.timeoutTask = nil
                    return (true, task)
                }
                decision.timeoutTask?.cancel()
                if decision.shouldResume {
                    continuation.resume(returning: result)
                }
            }

            process.terminationHandler = { terminated in
                let ok = terminated.terminationReason == .exit && terminated.terminationStatus == 0
                finish(ok)
            }

            do {
                try process.run()
            } catch {
                finish(false)
                return
            }

            let timeoutTask = Task.detached(priority: .utility) {
                try? await Task.sleep(for: GitHubStar.timeout)
                guard !Task.isCancelled else { return }
                if process.isRunning {
                    process.terminate()
                }
                finish(false)
            }

            let alreadySettled = waitState.withLock { state -> Bool in
                if state.settled { return true }
                state.timeoutTask = timeoutTask
                return false
            }
            if alreadySettled {
                timeoutTask.cancel()
            }
        }
    }
}
