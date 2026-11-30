// SPDX-License-Identifier: GPL-3.0-only

import KeyfariCore
import SwiftUI

/// What Keyfari is, its version and a link to its repository. Not AppKit's standard About panel:
/// that one names the version in the language of the system, which may differ from the language
/// chosen in Keyfari, and keeps its text when that language changes while it is open.
struct AboutView: View {
    @Bindable var store: SettingsStore

    var body: some View {
        VStack(spacing: 0) {
            Image(nsImage: Brand.icon)
                .resizable()
                .frame(width: 84, height: 84)
                .padding(.bottom, 8)
            Text(ProductCatalog.own.name).font(.system(size: 20, weight: .bold))
            Text(tr("Version %@", AppUpdater.currentVersion))
                .font(.system(size: 12))
                .foregroundStyle(.secondary)
                .padding(.top, 2)
            Text(tr(ProductCatalog.own.tagline))
                .font(.system(size: 12))
                .multilineTextAlignment(.center)
                .fixedSize(horizontal: false, vertical: true)
                .padding(.top, 14)
            if let url = ProductCatalog.own.repositoryURL {
                // Opens in the default browser.
                Link(ProductLinks.shortAddress(ProductCatalog.own.repository), destination: url)
                    .font(.system(size: 12))
                    .accessibilityLabel("\(tr("GitHub Repository")): \(ProductLinks.shortAddress(ProductCatalog.own.repository))")
                    .padding(.top, 10)
            }
        }
        .padding(.horizontal, 28)
        // Room for the transparent title bar the content runs under.
        .padding(.top, 34)
        .padding(.bottom, 26)
        .frame(width: 320)
        // A new identity rebuilds the view, so a language change reaches all of the text at once.
        .id(store.settings.language)
    }
}
