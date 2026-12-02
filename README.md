# Keyfari

**English** · [简体中文](README.zh-CN.md) · [日本語](README.ja.md)

> **The keyboard instead of the mouse.**

Navigate your Mac or Windows PC with the keyboard. Press **⌘⇧Space** on a Mac, or **Ctrl+Shift+Space** on Windows, to show letter labels on buttons, links and menu items across all displays. Type a label to click its target.

Keyfari runs on **macOS** and **Windows**: [install on macOS](#macos) · [install on Windows](#windows) (preview)

Keyfari is a free, open-source alternative to Vimac and Homerow. It also lets you find controls by name, scroll pages and select windows in Mission Control. With Screen Recording access, labels also cover text inside images and icons that applications do not expose.

| Standard labels in Preview | With Screen Recording access |
| --- | --- |
| ![Labels on the Preview toolbar](docs/images/hints-without-text-detection.png) | ![Additional labels on text inside the image](docs/images/hints-with-text-detection.png) |

## Install

### macOS

Requires **macOS 14 Sonoma or later** on a Mac with Apple silicon.

Keyfari 0.6.1 is the last version for Intel Macs. Download it from [its release page](https://github.com/hodgekou/keyfari/releases/tag/v0.6.1), or install it with:

```sh
curl -fsSL https://raw.githubusercontent.com/hodgekou/keyfari/main/install.sh | bash -s -- --version v0.6.1
```

**One command (recommended)**

Paste this command into Terminal and press Return.

```sh
curl -fsSL https://raw.githubusercontent.com/hodgekou/keyfari/main/install.sh | bash
```

The installer resolves the latest macOS release, verifies its SHA-256 checksum and the app’s code signature, gracefully quits any running Keyfari, migrates previous installations while keeping your settings, installs Keyfari in Applications, and opens it. Run the same command again to update, pass `--version vX.Y.Z` for a specific release, or `--uninstall` (`--purge` to also remove settings) to remove it.

**Direct download** — Download the `.dmg` under **Assets** on the [latest release](https://github.com/hodgekou/keyfari/releases/latest). Open it and drag **Keyfari** into **Applications**.

### Windows

The Windows version is in preview. It runs on Windows 10 22H2 and Windows 11, on x64 and arm64, and is developed separately from the macOS version, with its own version numbers.

1. On the [releases page](https://github.com/hodgekou/keyfari/releases), find the newest release titled **Keyfari for Windows**. It is marked **Pre-release**.
2. Under **Assets**, download `Keyfari-win-x64-Setup.exe`, or `Keyfari-win-arm64-Setup.exe` on an Arm PC such as one with a Snapdragon processor.
3. Run it. It needs no administrator rights.

The installer is not code signed, so the first time Microsoft Defender SmartScreen stops it with **Windows protected your PC** and names the publisher as **Unknown publisher**. This means only that Windows does not know the file; choose **More info**, then **Run anyway**.

The shortcuts are the macOS ones with Ctrl in place of ⌘. The [Windows README](windows/README.md) covers first launch, shortcuts and known limitations. The rest of this page describes the macOS version.

## First launch

If you used the one-command installer, skip to step 4.

The disk image is not signed with an Apple Developer ID, so macOS blocks it the first time. Follow steps 1 to 3, or, if you prefer Terminal, run this once instead and then open Keyfari:

```sh
xattr -dr com.apple.quarantine /Applications/Keyfari.app
```

1. Open Keyfari from Applications. If macOS says it could not verify the app, click **Done**.

   <img src="site/first-launch/not-opened.png" width="298" alt="macOS alert: “Keyfari.app” Not Opened, with Move to Trash and Done buttons">

   [Follow the first-launch guide with screenshots on GitHub Pages](https://hodgekou.github.io/keyfari/#first-launch)

2. In **System Settings → Privacy & Security → Security**, find the Keyfari message and click **Open Anyway**.
3. macOS asks once more. Click **Open Anyway**, the middle button, and confirm with your password or Touch ID. The blue button here is **Move to Trash**, so take care not to click it out of habit.

   <img src="site/first-launch/confirm-open.png" width="298" alt="Confirmation dialog with Open Anyway in the middle and Move to Trash highlighted in blue">

4. Follow the Welcome Guide to grant **Accessibility** access for clicking and scrolling. For labels on text inside images and on icons that applications do not expose, also grant **Screen Recording** access.

## Try it in Finder

Open a Finder window, press **⌘⇧Space**, then release the keys. Type the letters beside a folder to click it. Press **Esc** to cancel.

| Action | Default shortcut | Next step |
| --- | --- | --- |
| Click or right-click | ⌘⇧Space | Type the label. Hold Shift on the last letter for a right-click. |
| Find a control by name | ⌘⇧/ | Type part of the name, select a match with the arrow keys and press Return. |
| Scroll | ⌘⇧J | Press J to scroll down, K to scroll up and Esc to finish. |
| Select a window | ⌘⇧Space in Mission Control | Type the window’s label. |

## Settings and updates

Open **Settings** from Keyfari’s menu bar icon to change shortcuts, adjust label appearance or export settings and remembered labels. If the icon is hidden, reopen Keyfari from Applications.

![Settings with a preview of label appearance](docs/images/settings.png)

Keyfari checks for updates daily and pre-downloads the latest compatible release in the background, verified against the project’s EdDSA signature. It only installs and restarts after you confirm, re-checking before installation so a stale cache is refreshed automatically and preserving the cache if you are offline. Choose **Check for Updates…** in its menu for a manual check, or disable automatic checks in Settings. When upgrading from 0.3.0 or earlier, you may need to grant Accessibility and Screen Recording access again.

## Privacy

Text recognition runs on your Mac. Screenshots stay in memory, and settings, remembered labels and optional usage statistics stay on the device. Keyfari uses the network to check for and download updates. You can disable automatic checks in Settings.

## Contributing

To build Keyfari locally or submit a change, see the [contributing guide](CONTRIBUTING.md). Use [GitHub Issues](https://github.com/hodgekou/keyfari/issues) for bugs and the [security policy](SECURITY.md) for security reports.

## More from hodgekou

Keyfari is one of several open-source projects by the same author:

- [Doorman](https://github.com/hodgekou/doorman): Walk away, and your Mac locks itself.
- [GitDiff](https://github.com/hodgekou/gitdiff): Lightweight desktop Git client for macOS and Windows.
- [weread2notion-AI](https://github.com/hodgekou/weread2notion-AI): Sync WeRead bookshelf, highlights and notes to Notion.

[All projects by hodgekou](https://github.com/hodgekou)

[Website](https://hodgekou.github.io/keyfari/) · [Changelog](CHANGELOG.md) · [GPL-3.0 license](LICENSE)
