# Contributing to Keyfari

Bug reports, fixes and translations are welcome. Open an issue first for anything larger than a small fix, so the approach can be agreed before you spend time on it.

## Getting started

You need macOS 14 or later and a Swift 6 toolchain. The Command Line Tools are enough.

```sh
scripts/bundle.sh          # build build/Keyfari.app (debug)
open build/Keyfari.app     # launch the menu bar app
scripts/test.sh            # run the unit tests
scripts/lint.sh            # check formatting and style
scripts/check-repo.sh      # check licence headers, translations, documented paths and versions
```

`scripts/test.sh` exists because the Command Line Tools keep the Swift Testing macro plugin outside the compiler's default search path. With Xcode installed, plain `swift test` works too.

### Checks before you commit and push

`.pre-commit-config.yaml` runs most of CI's checks locally, so a mistake is caught before it reaches a pull request:

```sh
brew install pre-commit shellcheck actionlint
pre-commit install         # installs the pre-commit and pre-push hooks
```

- **Before a commit**, when the commit touches what they cover: `scripts/lint.sh` (Swift files, `.swift-format`), ShellCheck on the scripts CI checks, and actionlint on the workflows. Housekeeping that CI does not check also runs: trailing whitespace and missing final newlines (fixed in place; `git add` the fix and commit again), YAML syntax, merge conflict markers, large files and private keys.
- **Before a push**: `scripts/check-repo.sh` every time; the build with warnings as errors and `scripts/test.sh` when the pushed commits change `Sources/`, `Tests/` or the package files; and the Windows build, tests and `dotnet format --verify-no-changes` when they change `windows/` or `Resources/Sounds/`. Without the .NET SDK the Windows checks are skipped with a note, and CI for Windows still runs them.

Packaging (`scripts/bundle.sh release`, the bundle checks, `scripts/make-dmg.sh` and `dotnet publish`) runs only in CI. A commit that only deletes files triggers none of the path-based checks. `pre-commit run --all-files` runs the commit checks by hand, and adding `--hook-stage pre-push` runs the push checks. `--no-verify` skips them for one commit or push; CI still runs everything.

### Packaging locally

To build an optimised app for Apple silicon and package it in a disk image, run:

```sh
scripts/bundle.sh release
scripts/make-dmg.sh build/Keyfari.app build/Keyfari.dmg
```

Local builds use ad hoc signing by default. After a rebuild macOS may ask for permissions again. To reuse a signing identity from your keychain, set `KEYFARI_SIGN_IDENTITY` when running the bundle script. See [The signing certificate](#the-signing-certificate) for release builds.

## Project layout

| Path | Contents |
| --- | --- |
| `Sources/KeyfariCore` | Pure logic: label generation, input state machines, settings, translations. No system permissions needed; fully unit tested. |
| `Sources/AXKit` | Accessibility tree access and traversal. |
| `Sources/InputKit` | Event taps, hot keys, activators, synthesized mouse and scroll events. |
| `Sources/OverlayKit` | Transparent per-screen panels that draw labels, the search bar and scroll outlines. |
| `Sources/ScreenVision` | Screenshot text recognition. |
| `Sources/KeyfariApp` | The executable: `App` (lifecycle, menu bar), `Modes` (hint, search, scroll, Mission Control), `Spaces` (desktop switching), `Settings` (settings window). |
| `Tests/KeyfariCoreTests` | Unit tests, one file per suite. |
| `Resources` | `Info.plist`, the application icon and the sounds. |
| `scripts` | Building, testing, linting, checking the repository, packaging and drawing the icon. |
| `site` | The landing page and Sparkle update feed (`site/appcast.xml`), published to GitHub Pages. |
| `install.sh` | The macOS one-command installer and uninstaller. |

## Before you open a pull request

- `scripts/test.sh`, `scripts/lint.sh` and `scripts/check-repo.sh` pass. CI runs all three.
- The build has no warnings. CI builds with warnings as errors: `swift build -Xswiftc -warnings-as-errors`.
- New logic in `KeyfariCore` comes with unit tests.
- Changes to accessibility, input handling or the overlay are tried in a real application. These parts need system permissions and have no automated tests, so say in the pull request what you tried and in which application.

## What CI checks

Every pull request that touches more than `windows/` runs two jobs (the Windows checks are [below](#windows)):

- **Build, test and package**, on macOS: the package builds without warnings, the unit tests pass, `scripts/lint.sh` finds nothing to change, and a release build for Apple silicon is assembled, signed ad hoc and packed into a disk image. The image is kept with the run for a week, so a change can be tried without building it.
- **Check shell scripts and the repository**, on Linux: ShellCheck on `install.sh` and `scripts/*.sh`, and `scripts/check-repo.sh`.

GitHub's macOS runners are sometimes short of capacity, so everything that needs a Mac shares one job. When a job waits too long for a runner, GitHub cancels it with "The job was not acquired by Runner"; `.github/workflows/rerun-starved.yml` then re-runs it, up to three times. It leaves runs alone in which a check failed or a job was cancelled for any other reason.

`main` only takes changes through pull requests, and only once **CI result** and **CI for Windows result** pass. Each sums up its workflow: a platform's checks that a change does not need are skipped and count as passed.

## Conventions

- **Swift 6 language mode** with strict concurrency. UI and mode state live on the main actor; accessibility calls are blocking cross-process requests and never run on the main thread.
- **Formatting** follows `.swift-format`: four spaces, 150 columns. `scripts/lint.sh --fix` applies it.
- **No force unwraps**, no force `try`, no implicitly unwrapped optionals. The linter enforces this.
- **Dependencies point one way**: `KeyfariApp` depends on the kits, the kits depend on `KeyfariCore`, and the kits do not depend on each other. Anything that can be decided without calling the system belongs in `KeyfariCore`, where it can be tested.
- **Comments say why**, not what. Leave a comment where a reader would otherwise have to guess: a workaround, a constraint, a non-obvious choice.
- **One third-party dependency**: [Sparkle](https://sparkle-project.org), which installs updates. It ships as a prebuilt framework that the package manager downloads and `scripts/bundle.sh` puts into the app. Raise an issue before adding another.
- **Every source file starts with** `// SPDX-License-Identifier: GPL-3.0-only`. Code adapted from Vimac keeps the note naming the original file and author.

## Adding or fixing a translation

Interface text lives in `Sources/KeyfariCore/Settings/Localization.swift`. The English text is the key; each entry carries the Chinese and Japanese text. Use `tr("English text")` in the app, and add an entry to the table. A unit test checks that every entry is translated and keeps its `%d` / `%@` placeholders.

To add a language, add a case to `Language` and `AppLanguage`, a field to `Localizer.Entry`, and its text to every entry.

## Debugging aids

Debug builds only:

- `pkill -USR1 -x Keyfari` toggles hint mode and `pkill -USR2 -x Keyfari` toggles scroll mode, so a mode can be driven from a terminal. A release build ignores both signals.
- `Keyfari --open-settings` opens the settings window at launch, and `Keyfari --open-welcome` the welcome guide.
- `Keyfari --render-settings <directory>` writes a PNG of every settings pane, every step of the welcome guide and the About window in every language and exits. It uses a throwaway defaults domain, so it neither reads nor changes your settings.

Logs go to the unified log:

```sh
log stream --predicate 'subsystem == "app.keyfari.Keyfari"'
```

## The icon

`Resources/AppIcon.icns` is drawn by code:

```sh
swift scripts/make-icon.swift /tmp/AppIcon.iconset
iconutil -c icns /tmp/AppIcon.iconset -o Resources/AppIcon.icns
```

## Releasing

1. Add a section for the new version to `CHANGELOG.md`, set the same version in `Resources/Info.plist`, and get both onto `main`. `scripts/check-repo.sh` fails when the two disagree.
2. Tag that commit and push the tag: `git tag v0.2.0 && git push origin v0.2.0`.

The `Release` workflow first checks that the tag has a section in the changelog, then builds the app for Apple silicon, packs it into a disk image together with a `.sha256` checksum file, publishes a GitHub release with that section as its notes, and runs `scripts/publish-feed.sh` to sign the update and add it to `site/appcast.xml`.

### The deploy key

`main` takes no direct pushes, so the workflows commit the updated feed with a deploy key, the one actor the ruleset lets push to `main`. `scripts/push-to-main.sh` uses it for that one push; unlike the job's own token, a push made with it starts the `Site` workflow, which publishes the new feed. The private half is the repository secret `MAIN_DEPLOY_KEY`. Without it the step fails after the release is published; set the key up and run `Update feed` with the version.

To set it up once, as a maintainer:

```sh
ssh-keygen -t ed25519 -N "" -C "Keyfari release workflows" -f ~/keyfari-deploy-key   # outside the repository
gh repo deploy-key add ~/keyfari-deploy-key.pub --repo hodgekou/keyfari --allow-write --title "Release workflows"
gh secret set MAIN_DEPLOY_KEY --repo hodgekou/keyfari < ~/keyfari-deploy-key
rm ~/keyfari-deploy-key ~/keyfari-deploy-key.pub
```

Then add the key as a bypass actor (Deploy keys) in the `Protect main` ruleset.

### The update key

Installed copies only accept an update that is signed with the project's EdDSA key. The public half is `SUPublicEDKey` in `Resources/Info.plist`; the private half is the repository secret `SPARKLE_PRIVATE_KEY` and must never be committed. The workflow runs `scripts/publish-feed.sh`, which signs the disk image, checks the signature against the public key, and adds the release to `site/appcast.xml`, the feed the app reads from the project's site. If a release went out while the key was missing or wrong, run the `Update feed` workflow by hand with the version to do that part again.

A build whose `Info.plist` has no public key cannot verify updates, so it does not look for any.

To set the key up once, as a maintainer:

```sh
swift build                                               # downloads Sparkle and its tools
.build/artifacts/sparkle/Sparkle/bin/generate_keys        # creates the key in your keychain and prints the public half
.build/artifacts/sparkle/Sparkle/bin/generate_keys -x ~/sparkle-private-key.txt   # exports the private half, outside the repository
gh secret set SPARKLE_PRIVATE_KEY --repo hodgekou/keyfari < ~/sparkle-private-key.txt
rm ~/sparkle-private-key.txt
```

Put the public key into `Resources/Info.plist`. Export the private half to a place outside the repository, as above, so it cannot be committed by accident; a key that was ever pushed is burnt and has to be replaced.

### The signing certificate

macOS ties the Accessibility and Screen Recording permissions to an application's code signature. Signed ad hoc, every build is a new application to the system and has to be granted them again. Signed with the same certificate every time, updates keep them.

The project has no Apple Developer ID, so the certificate is a self-signed one, which costs nothing. It does not stop macOS from blocking the first launch; only a Developer ID does that.

To set it up once, as a maintainer:

1. In Keychain Access, choose Keychain Access > Certificate Assistant > Create a Certificate. Name it `Keyfari Signing`, identity type Self Signed Root, certificate type Code Signing, and override the defaults to make it valid for ten years.
2. Export the certificate together with its private key as a `.p12` file with a password, to a place outside the repository.
3. Store the two as secrets and delete the file:

```sh
base64 -i ~/keyfari-signing.p12 | gh secret set KEYFARI_SIGNING_P12 --repo hodgekou/keyfari
gh secret set KEYFARI_SIGNING_PASSWORD --repo hodgekou/keyfari
rm ~/keyfari-signing.p12
```

The release workflow then signs with it through `scripts/import-signing-certificate.sh`. Without the secrets it signs ad hoc and says so. The certificate must stay the same from release to release: a new one makes every installed copy ask for its permissions once more.

## Windows

The Windows version lives in `windows/`, written in C# with .NET 10 and WPF. It shares no code with the macOS version, so a change to one platform does not touch the other; the pull request template asks whether the other platform needs the same change. [Its README](windows/README.md) covers installing and the project layout.

You need the .NET 10 SDK named in `windows/global.json`. Running the app needs Windows 10 22H2 or later. From the repository root, in PowerShell:

```powershell
windows/scripts/build.ps1      # build with warnings as errors
windows/scripts/test.ps1       # run the unit tests and check the formatting (-Fix applies it)
windows/scripts/package.ps1    # publish a self-contained build and pack an installer with Velopack
```

Pull requests that touch `windows/` run `.github/workflows/ci-windows.yml` instead of the macOS jobs: a build with warnings as errors and the unit tests, `dotnet format --verify-no-changes`, `scripts/check-repo.sh`, ShellCheck on the Windows scripts, and self-contained builds for x64 and arm64 kept with the run for a week.

The conventions match the macOS ones: every `.cs`, `.ps1` and project file starts with the SPDX identifier (as an XML comment in `.csproj`, `.props` and `.xaml` files), and interface text goes into `windows/src/Keyfari.Core/Settings/Localization.Table.cs` or `windows/src/Keyfari.Core/Settings/Localization.Modes.cs` with the English text as the key. `scripts/check-repo.sh` checks both, and that every translation is used.

To release, add a section for the new version to `windows/CHANGELOG.md`, set the same `<Version>` in `windows/Directory.Build.props`, get both onto `main`, then tag that commit `windows-v` plus the version: `git tag windows-v0.1.0 && git push origin windows-v0.1.0`. `.github/workflows/release-windows.yml` checks that the three agree, builds x64 and arm64, packs them with Velopack and publishes a GitHub pre-release that never becomes the latest release, so the macOS download links keep pointing at macOS. Code signing through SignPath stays off until the repository variable `SIGNPATH_ENABLED` is `true`; the workflow file lists the other variables and the secret it needs.

## Licence

By contributing you agree that your contribution is licensed under GPL-3.0, like the rest of the project.
