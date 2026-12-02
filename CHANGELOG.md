# Changelog

All notable changes to Keyfari are recorded here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Changed

- Keyfari for macOS now runs on Apple silicon only. 0.6.1 is the last version for Intel Macs: it stays available on the releases page, the installer installs it with `--version v0.6.1`, and Intel Macs are no longer offered updates after it.

## [0.6.1] - 2026-12-01

### Added

- **Star on GitHub** in the menu and in the **About** pane of the settings: stars the repository directly with the GitHub CLI (`gh`) when available and signed in, or opens the repository in the browser otherwise, alongside a dedicated button to open the repository in the browser.

## [0.6.0] - 2026-11-30

### Added

- **About Keyfari** and **GitHub Repository** in the menu: the About window shows the version and a link to the repository, and the menu item opens it directly.
- **More from hodgekou**, a submenu of the menu and a block in the new **About** pane of the settings, lists the author's other open-source projects and links to all of them. The links open in the browser; Keyfari itself requests nothing from them. The README and the landing page list them too.

### Changed

- Installing with Homebrew no longer needs the first-launch steps: the cask removes the quarantine flag, so macOS opens Keyfari straight away. For the disk image, the README and the landing page also give a Terminal command that does the same as Open Anyway.

## [0.5.1] - 2026-11-26

### Changed

- Labels on text and icons that applications do not expose no longer need to be switched on. Screen Recording access is all they need.

### Fixed

- More icons get labels in applications such as WeChat, including all the icons of its sidebar.

## [0.5.0] - 2026-11-25

### Changed

- Nothing in the app itself changed. The README now also comes in Chinese and Japanese, and it and the landing page show the two alerts macOS puts up when Keyfari is opened for the first time, say why they appear and how to get past them.
- This is the first release that updates the Homebrew tap by itself.

## [0.4.1] - 2026-11-22

### Changed

- Nothing in the app itself changed. The README and the landing page were rewritten to put installation and first use first, and to say what Keyfari offers next to Vimac and Homerow.
- This is the first release that copies of 0.4.0 can install by themselves, and the first update between two releases signed with the same certificate, so macOS should keep the Accessibility and Screen Recording permissions across it.

## [0.4.0] - 2026-11-22

### Added

- Scroll mode: the arrow keys can scroll instead of selecting a scroll area, the area numbers can be hidden, and the mode can leave by itself after a time without a key.
- A label that the pointer would cover is drawn next to the pointer instead.
- The menu bar icon can be hidden; opening Keyfari again then opens the settings.
- "Copy" under Troubleshooting in the General pane puts versions, displays, permissions and the names of changed settings on the clipboard, for a bug report.
- The Stats pane shows a calendar of the last half year, one square a day, shaded by how much Keyfari was used.
- The settings and the remembered labels can be exported to a file and imported again, for moving to another Mac. Statistics are not part of the file.
- A compatibility mode makes applications such as Firefox, which show their interface only to assistive apps, usable. It is off by default because it can disturb window managers.
- Single applications can override text detection, icon detection and the compatibility mode, under "Per-application settings" in the General pane.

### Changed

- Releases now share a stable signing identity so Accessibility and Screen Recording permissions persist across updates. When upgrading from 0.3.0 or earlier, macOS may ask you to grant these permissions once more.

### Removed

- Remove the offer to open the download page for a new version. Every release installs updates itself now; a build without the update key no longer looks for updates.

## [0.3.0] - 2026-11-22

### Added

- Hint mode labels every visible window on every display, not only the focused one. Windows on the display under the pointer share the short labels and appear together with the focused window; windows on other displays follow with longer labels that start with the last label character. A window in the background is brought forward before it is clicked. Text detection still reads the focused window only. The setting "Label all visible windows" switches this off.
- The Stable Labels pane lists the remembered labels by how often they were used, most used first, and shows the count.
- Search mode searches every visible window on every display too, after the focused window's elements, and brings a window in the background forward before clicking in it.
- The letters that scroll, and the two for half a page, can be changed in the Scrolling pane.
- Hint mode and search mode cover the icons in the Dock while it shows. The setting "Label the Dock" switches this off.
- An optional shortcut repeats the last click made through a label: it finds the same element again in the frontmost application and clicks it the same way.
- Hint mode can drag: hold Control and Shift on the last letter of a label to pick that element up, then type the label of where to drop it. Nothing is sent until the second label is typed, so `Esc` in between does nothing.
- A welcome guide opens on the first launch: it shows whether the Accessibility permission is granted, the three shortcuts, and the first choices to make. It can be opened again from the menu and from the General pane.
- Experimental: text detection can also label small shapes that line up like the icons of a toolbar. It uses the system's contour detection only, with no model, so it misses lone icons and may label decoration. Off by default, in the AI Detection pane.
- Keyfari keeps itself up to date, with [Sparkle](https://sparkle-project.org): once a day it looks for a newer version, shows what is new and, if you agree, downloads the update, checks the project's signature on it, installs it and restarts. A version can be skipped, and the check can be switched off in the General pane; "Check for Updates…" in the menu checks at once. These are the only network requests the app makes. Versions up to 0.2.0 do not have this and need one last manual update.

## [0.2.0] - 2026-11-22

### Added

- Add local usage statistics for successful clicks, active days and frequently used apps and an estimate of the time saved. They are on by default and can be switched off.
- Add independent, off-by-default sounds for successful clicks and warning feedback.
- Add a Liquid Glass hint theme on macOS 26 and later, with existing themes as the fallback on earlier systems.
- Add optional shortcuts that go one desktop (Space) to the left or right, acting on the display with the focused window.
- Add labels in Mission Control: the hint shortcut labels the windows and desktops of the overview, a typed label opens its item, on every display. An option shows the labels as soon as Mission Control opens.

### Changed

- Stable labels have their own settings pane. It lists the labels Keyfari remembered, and each can be replaced by one of your choice or forgotten.
- An element with text keeps its label when the window title or the surrounding layout changes; one without text, such as a toolbar icon, is recognised by its place in the window. Labels remembered by earlier versions are dropped.

### Removed

- Remove the Control-Option gesture for pinning a label; labels are chosen in the Stable Labels pane instead.
- Remove hold-Space activation and its settings, event interceptor and state machine.
- Remove activation by key sequence, together with the Activation settings pane.

## [0.1.1] - 2026-11-22

### Fixed

- Request Screen Recording access after Accessibility permission is granted when text detection is enabled.
- Keep activation gestures from consuming input in ignored applications or Keyfari's own settings.
- Keep link hint click points inside the visible part of clipped links.

## [0.1.0] - 2026-11-21

The first release.

### Added

- Hint mode: labels on every clickable element of the focused window, the menu bar, menu bar extras and notifications. Modifiers on the last letter select a right click, a double click, a command-click or moving the cursor only.
- Search mode: filter elements by their text, or by pinyin for Chinese text.
- Scroll mode: `h j k l`, half pages, top and bottom, and several scroll areas per window.
- On-screen text detection with Apple's Vision framework, on the device, for windows that expose little to the accessibility tree.
- Activation by customisable global shortcut, by holding `Space`, or by typing a key sequence.
- Click chains, stable labels, four label themes, ignored applications and launch at login.
- A settings window, and an interface in English, Chinese and Japanese.
