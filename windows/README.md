# Keyfari for Windows (preview)

> **The keyboard instead of the mouse.**

Keyfari for Windows shows letter labels on buttons, links and menu items across all displays. Type a label to click its target. It is a separate program from [Keyfari for macOS](../README.md), written in C# for Windows and sharing no code with it, so the two can differ in features and version numbers. Its changes are listed in its own [changelog](CHANGELOG.md).

This is a preview. Expect rough edges, and please [report what does not work](https://github.com/hodgekou/keyfari/issues/new?template=bug_report.yml) with **Windows** as the platform.

## Requirements

- Windows 10 22H2 or Windows 11
- An x64 (Intel or AMD) or arm64 (for example Snapdragon) PC

The .NET runtime comes with the installer; nothing else needs to be installed first.

## Install

1. Open the [releases page](https://github.com/hodgekou/keyfari/releases) and find the newest release titled **Keyfari for Windows**. Windows releases are marked **Pre-release**.
2. Under **Assets**, download `Keyfari-win-x64-Setup.exe`, or `Keyfari-win-arm64-Setup.exe` on an Arm PC.
3. Run it. It needs no administrator rights and installs Keyfari for your account only.

Keyfari checks for updates daily and pre-downloads the latest compatible full release in the background, only installing and restarting after you confirm (re-checking before install so a stale cache is refreshed automatically and preserving the cache if you are offline). To remove it, open **Settings > Apps > Installed apps**, find Keyfari and choose **Uninstall**.

## First launch

The installer is not code signed, so the first time Microsoft Defender SmartScreen stops it with **Windows protected your PC** and names the publisher as **Unknown publisher**. This means only that Windows does not know the file.

1. Click **More info**.
2. Click **Run anyway**.

Keyfari then starts in the notification area and opens a short welcome guide. Windows needs no extra permission for clicking, scrolling or text recognition.

If you would rather not trust a download, [build it from the source](#building-from-source).

## Shortcuts

The defaults are the same keys as on macOS, with Ctrl in place of Command (⌘). All of them can be changed in the settings.

| Action | Default shortcut | Next step |
| --- | --- | --- |
| Click or right-click | Ctrl+Shift+Space | Type the label. Hold Shift on the last letter for a right-click. |
| Find a control by name | Ctrl+Shift+/ | Type part of the name, select a match with the arrow keys and press Enter. |
| Scroll | Ctrl+Shift+J | Press J to scroll down, K to scroll up and Esc to finish. |

Press **Esc** to cancel any mode.

## Known limitations

- **Windows running as administrator** cannot be labelled or clicked. Windows does not let a normal program send input to them, so Keyfari shows a message instead of labels.
- **The Start menu** and other parts of the system shell drawn above normal windows get no labels.
- **No Mission Control equivalent.** The macOS version labels windows in Mission Control; Task View offers no supported way to do the same.
- Text recognition needs a Windows language with text recognition support installed. Without one, the setting is turned off and says why.

## Building from source

You need Windows 10 22H2 or later and the .NET 10 SDK; `windows/global.json` names the version. Any editor with C# support works; the command line is enough. From the repository root, in PowerShell:

```powershell
windows/scripts/build.ps1      # build with warnings as errors
windows/scripts/test.ps1       # run the unit tests and check the formatting
windows/scripts/package.ps1    # publish a self-contained build and pack an installer into build/windows/releases
```

`windows/scripts/package.ps1 -Runtime win-arm64` packs for Arm PCs. See the [contributing guide](../CONTRIBUTING.md#windows) for what CI checks.

## Project layout

The projects match the macOS modules one to one, so an issue about a module means the same on both platforms.

| Path | Contents |
| --- | --- |
| `windows/src/Keyfari.Core` | Pure logic: label generation, input state machines, settings, translations. Targets plain `net10.0` so no Windows call can slip in; fully unit tested. |
| `windows/src/Keyfari.Accessibility` | UI Automation queries. |
| `windows/src/Keyfari.Input` | Hot keys, the keyboard hook and synthesized input. |
| `windows/src/Keyfari.Overlay` | One transparent window per display that draws labels, the search bar and scroll outlines. |
| `windows/src/Keyfari.Vision` | Screen capture and text recognition. |
| `windows/src/Keyfari.Modes` | Hint, search and scroll modes. |
| `windows/src/Keyfari.App` | The WPF executable: notification area icon, settings, welcome guide and updates. |
| `windows/tests/Keyfari.Core.Tests` | Unit tests. |
| `windows/scripts` | Building, testing, packaging and writing release notes. |

Releases come from `.github/workflows/release-windows.yml` when a tag such as `windows-v0.1.0` is pushed.

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org)

Releases are built from this repository by GitHub Actions. Only binaries built from the project's own source are signed, and every signing request is approved by hand.

| Role | Members |
| --- | --- |
| Committers and reviewers | [hodgekou](https://github.com/hodgekou) |
| Approvers | [hodgekou](https://github.com/hodgekou) |

Until SignPath Foundation approves the project, releases are not signed.

## Privacy

Keyfari for Windows follows the same [privacy statement](../README.md#privacy) as the macOS version. Text recognition runs on your PC, screenshots stay in memory, and settings, remembered labels and optional usage statistics stay on the device. The only network use is the update check, which also downloads the update; it can be turned off in the settings. No telemetry is collected.

## More from hodgekou

Keyfari is one of several open-source projects by the same author:

- [Doorman](https://github.com/hodgekou/doorman): Walk away, and your Mac locks itself.
- [GitDiff](https://github.com/hodgekou/gitdiff): Lightweight desktop Git client for macOS and Windows.
- [weread2notion-AI](https://github.com/hodgekou/weread2notion-AI): Sync WeRead bookshelf, highlights and notes to Notion.

[All projects by hodgekou](https://github.com/hodgekou)

## License

[GPL-3.0](../LICENSE), like the rest of the project.
