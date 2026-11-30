// SPDX-License-Identifier: GPL-3.0-only

import AppKit
import KeyfariCore

/// Opens the addresses of `ProductCatalog`. They go to the default browser; the app loads nothing itself.
@MainActor
enum ProductLinks {
    static func open(_ url: URL?) {
        guard let url else { return }
        NSWorkspace.shared.open(url)
    }

    /// An address as people read it, without the scheme: "github.com/hodgekou/keyfari".
    static func shortAddress(_ address: String) -> String {
        address.replacingOccurrences(of: "https://", with: "")
    }
}
