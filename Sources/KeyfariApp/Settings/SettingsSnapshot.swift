// SPDX-License-Identifier: GPL-3.0-only

#if DEBUG
import AppKit
import SwiftUI
import KeyfariCore

/// Renders the settings panes, the welcome guide and the About window off screen, for checking the layout during development.
@MainActor
enum SettingsSnapshot {
    static func render(to directory: URL) {
        _ = NSApplication.shared
        try? FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)

        // A throwaway defaults domain, so the user's settings are neither read nor changed.
        let suite = "app.keyfari.Keyfari.snapshot"
        let defaults = UserDefaults(suiteName: suite) ?? .standard
        defaults.removePersistentDomain(forName: suite)
        let store = SettingsStore(defaults: defaults)
        // Two entries, one of them not installed, so both kinds of row are drawn.
        store.settings.ignoredBundleIDs = ["com.apple.Terminal", "com.example.missing"]
        store.settings.appOverrides = ["com.apple.Terminal": AppOverride(compatibilityMode: true)]
        // Some activity, so the Stats pane has something to show.
        store.usageStats.record(bundleID: "com.apple.Terminal", clicks: 7, isNewAction: true)
        // A remembered label and a chosen one, so both kinds of row are drawn.
        for (label, text) in [("S", "Save"), ("D", "New Tab")] {
            store.labelMemory.remember(label, for: ElementSnapshot(role: "AXButton", frame: .zero, searchText: text), bundleID: "com.apple.Terminal")
        }
        store.labelMemory.remember("D", for: ElementSnapshot(role: "AXButton", frame: .zero, searchText: "New Tab"), bundleID: "com.apple.Terminal")
        if let first = store.labelMemory.book.entries.first {
            _ = store.labelMemory.setCustomLabel("JK", id: first.id, alphabet: store.effective.hintAlphabet)
        }

        for language in [AppLanguage.english, .chinese, .japanese] {
            store.settings.language = language
            for pane in SettingsPane.allCases {
                let navigation = SettingsNavigation()
                navigation.pane = pane
                let host = NSHostingView(rootView: SettingsView(store: store, navigation: navigation))
                host.frame = NSRect(origin: .zero, size: host.fittingSize)

                // A window gives the view an appearance and a backing scale to draw with.
                let window = NSWindow(contentRect: host.frame, styleMask: [.borderless], backing: .buffered, defer: false)
                window.contentView = host
                host.layoutSubtreeIfNeeded()

                guard let bitmap = host.bitmapImageRepForCachingDisplay(in: host.bounds) else { continue }
                host.cacheDisplay(in: host.bounds, to: bitmap)
                let url = directory.appendingPathComponent("settings-\(language.rawValue)-\(pane.rawValue).png")
                try? bitmap.representation(using: .png, properties: [:])?.write(to: url)
            }
            for step in 0..<WelcomeNavigation.stepCount {
                let navigation = WelcomeNavigation()
                navigation.step = step
                let host = NSHostingView(rootView: WelcomeView(store: store, navigation: navigation, onDone: {}))
                host.frame = NSRect(origin: .zero, size: host.fittingSize)
                let window = NSWindow(contentRect: host.frame, styleMask: [.borderless], backing: .buffered, defer: false)
                window.contentView = host
                host.layoutSubtreeIfNeeded()
                guard let bitmap = host.bitmapImageRepForCachingDisplay(in: host.bounds) else { continue }
                host.cacheDisplay(in: host.bounds, to: bitmap)
                let url = directory.appendingPathComponent("welcome-\(language.rawValue)-\(step + 1).png")
                try? bitmap.representation(using: .png, properties: [:])?.write(to: url)
            }
            let about = NSHostingView(rootView: AboutView(store: store))
            about.frame = NSRect(origin: .zero, size: about.fittingSize)
            let aboutWindow = NSWindow(contentRect: about.frame, styleMask: [.borderless], backing: .buffered, defer: false)
            aboutWindow.contentView = about
            about.layoutSubtreeIfNeeded()
            if let bitmap = about.bitmapImageRepForCachingDisplay(in: about.bounds) {
                about.cacheDisplay(in: about.bounds, to: bitmap)
                let url = directory.appendingPathComponent("about-\(language.rawValue).png")
                try? bitmap.representation(using: .png, properties: [:])?.write(to: url)
            }
        }
        defaults.removePersistentDomain(forName: suite)
    }
}
#endif
