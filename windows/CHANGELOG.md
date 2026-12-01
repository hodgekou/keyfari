# Changelog for Windows

All notable changes to Keyfari for Windows are recorded here. The macOS version keeps its own [changelog](../CHANGELOG.md); the two are numbered separately. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/). Releases are tagged `windows-v` followed by the version.

## [Unreleased]

## [0.2.1] - 2026-12-01

### Added

- **Star on GitHub** in the notification area menu and in the **About** pane of the settings: stars the repository directly with the GitHub CLI (`gh`) when available and signed in, or opens the repository in the browser otherwise, alongside a dedicated button to open the repository in the browser.

## [0.2.0] - 2026-11-30

### Added

- **About Keyfari** and **GitHub Repository** in the notification area menu: the About window shows the version and a link to the repository, and the menu item opens it directly.
- **More from hodgekou**, a submenu of the menu and a block in the new **About** pane of the settings, lists the author's other open-source projects and links to all of them. The links open in the browser; Keyfari itself requests nothing from them.

## [0.1.1] - 2026-11-29

### Changed

- The default shortcuts are now the same keys as on macOS, with Ctrl in place of Command: **Ctrl+Shift+Space** for hints, **Ctrl+Shift+/** for search and **Ctrl+Shift+J** for scrolling. They were Alt+;, Alt+/ and Alt+J. Settings from 0.1.0 that still have those three move to the new ones; if you changed any of them, all three stay as you set them.

## [0.1.0] - 2026-11-29

The first preview of Keyfari for Windows, written for Windows from the start and sharing no code with the macOS version.

### Added

- Hints: press **Alt+;** to show letter labels on buttons, links and menu items in every visible window on every display, and on the taskbar buttons. Type a label to click its target. Hold Shift on the last letter for a right-click; continuous clicks, keyboard drags and repeating the last click work as on macOS.
- Search: press **Alt+/**, type part of a control's name and press Enter.
- Scroll: press **Alt+J**, then H, J, K and L to scroll and Esc to finish.
- Labels on text the screen shows but applications do not expose, read on the PC with Windows' own text recognition.
- Stable and custom labels, settings per application, ignored applications, usage statistics, and export and import of settings. Files exported by the macOS version cannot be imported, and the other way round, because the two store shortcuts differently.
- The interface in English, Chinese and Japanese.
- An installer that needs no administrator rights, installs for the current account and can be removed from **Settings > Apps**. Keyfari checks for updates daily and installs them itself.

### Known limitations

- Windows that run as administrator cannot be labelled or clicked. Keyfari says so instead of showing labels.
- Labels do not cover the Start menu or other parts of the system shell drawn above normal windows.
- There is no equivalent of the macOS Mission Control labels.
- The installer is not code signed yet, so SmartScreen warns about it the first time.
