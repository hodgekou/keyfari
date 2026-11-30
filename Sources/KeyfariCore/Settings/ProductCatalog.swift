// SPDX-License-Identifier: GPL-3.0-only

import Foundation

/// One of the author's open-source projects.
public struct Product: Sendable, Equatable {
    public let name: String
    /// The address of the project's repository.
    public let repository: String
    /// What the project does, in English. It is also the key of its translations in `Localizer`.
    public let tagline: String

    public var repositoryURL: URL? { URL(string: repository) }
}

/// Keyfari and the projects it is published next to. The one place their names and addresses are
/// written down: the About panel, the menu and the settings all read them from here. The links are
/// only ever opened in the browser; the app itself requests nothing from them.
public enum ProductCatalog {
    public static let author = "hodgekou"
    /// The author's profile, which lists every project.
    public static let authorProfile = "https://github.com/hodgekou"
    public static var authorProfileURL: URL? { URL(string: authorProfile) }

    /// This application.
    public static let own = Product(
        name: "Keyfari", repository: "https://github.com/hodgekou/keyfari",
        tagline: "Keyboard-driven navigation: click anything by typing a label.")

    public static let all = [
        Product(name: "Doorman", repository: "https://github.com/hodgekou/doorman", tagline: "Walk away, and your Mac locks itself."),
        own,
        Product(
            name: "GitDiff", repository: "https://github.com/hodgekou/gitdiff",
            tagline: "Lightweight desktop Git client for macOS and Windows."),
        Product(
            name: "weread2notion-AI", repository: "https://github.com/hodgekou/weread2notion-AI",
            tagline: "Sync WeRead bookshelf, highlights and notes to Notion."),
    ]

    /// Every project except this one, in the order they are listed.
    public static var siblings: [Product] { all.filter { $0 != own } }
}
