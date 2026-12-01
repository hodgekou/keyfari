// SPDX-License-Identifier: GPL-3.0-only

import Foundation
import Testing

@testable import KeyfariCore

@Suite struct GitHubStarTests {
    @Test func targetAndCommandFollowTheBuiltInRepository() {
        #expect(GitHubStar.repositorySlug == "hodgekou/keyfari")
        #expect(ProductCatalog.own.repository == "https://github.com/\(GitHubStar.repositorySlug)")
        #expect(GitHubStar.apiPath == "user/starred/hodgekou/keyfari")
        #expect(GitHubStar.commandArguments == ["api", "-X", "PUT", "user/starred/hodgekou/keyfari", "--silent"])
        #expect(GitHubStar.timeout == .seconds(5))
    }

    @Test func searchesCommonLocationsAndPathWithoutDuplicates() {
        let paths = GitHubStar.candidateExecutablePaths(environmentPath: "/usr/local/bin:/custom/bin/:/opt/homebrew/bin::/extra/bin")
        #expect(
            paths == [
                "/opt/homebrew/bin/gh",
                "/usr/local/bin/gh",
                "/usr/bin/gh",
                "/custom/bin/gh",
                "/extra/bin/gh",
            ])
    }

    @Test func resolvesFirstExecutableOrNil() {
        let found = GitHubStar.resolveExecutable(environmentPath: "/custom/bin") { path in
            path == "/usr/local/bin/gh" || path == "/custom/bin/gh"
        }
        #expect(found == "/usr/local/bin/gh")

        let fromPath = GitHubStar.resolveExecutable(environmentPath: "/custom/bin") { path in
            path == "/custom/bin/gh"
        }
        #expect(fromPath == "/custom/bin/gh")

        let missing = GitHubStar.resolveExecutable(environmentPath: "/custom/bin") { _ in false }
        #expect(missing == nil)
    }

    @Test func stateMachineRunsCLIOnceAndRemembersSuccess() {
        var state = GitHubStarState(starredSelf: false)
        #expect(!state.starredSelf)
        #expect(!state.isStarring)

        #expect(state.beginAction() == .runCLI)
        #expect(state.isStarring)
        #expect(!state.starredSelf)

        // Prevent duplicate concurrent clicks while `gh` is running.
        #expect(state.beginAction() == .ignore)

        #expect(state.completeCLI(succeeded: true) == .starred)
        #expect(!state.isStarring)
        #expect(state.starredSelf)

        // Once starred, further clicks always open the repository in the browser (never unstar).
        #expect(state.beginAction() == .openInBrowser)
        #expect(!state.isStarring)
        #expect(state.starredSelf)
    }

    @Test func stateMachineFallsBackSilentlyOnFailureAndAllowsRetry() {
        var state = GitHubStarState(starredSelf: false)
        #expect(state.beginAction() == .runCLI)
        #expect(state.completeCLI(succeeded: false) == .fallbackToBrowser)
        #expect(!state.isStarring)
        #expect(!state.starredSelf)

        // The button returns to idle so a later click can try `gh` again.
        #expect(state.beginAction() == .runCLI)
        #expect(state.isStarring)
    }

    @Test func persistedStarredStateOpensBrowserDirectly() {
        var state = GitHubStarState(starredSelf: true)
        #expect(state.beginAction() == .openInBrowser)
        #expect(!state.isStarring)
        #expect(state.starredSelf)
    }

    @Test func starCopyMatchesBilingualSpecAndHasJapaneseTranslations() {
        let expected: [(english: String, chinese: String)] = [
            ("Star Keyfari on GitHub", "给 Keyfari 点个 Star"),
            ("Support Keyfari", "支持 Keyfari"),
            ("Enjoying Keyfari? A GitHub star helps others discover it.", "觉得好用？在 GitHub 点个 Star，帮助更多人发现它"),
            ("Star on GitHub", "点个 Star"),
            ("Starring…", "正在点 Star…"),
            ("Starred", "已点 Star"),
            ("Open repository in browser", "在浏览器中打开 GitHub 仓库"),
            ("Thanks! Starred Keyfari on GitHub.", "感谢支持！已为 Keyfari 点亮 Star"),
        ]
        for pair in expected {
            #expect(Localizer.text(pair.english, in: .english) == pair.english)
            #expect(Localizer.text(pair.english, in: .chinese) == pair.chinese)
            #expect(Localizer.table[pair.english]?.japanese.isEmpty == false)
        }
    }
}
