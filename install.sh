#!/bin/bash
# SPDX-License-Identifier: GPL-3.0-only
# Keyfari installer (macOS)
#
#   Install or update (latest macOS release):
#     curl -fsSL https://raw.githubusercontent.com/hodgekou/keyfari/main/install.sh | bash
#
#   Install a specific version:
#     curl -fsSL https://raw.githubusercontent.com/hodgekou/keyfari/main/install.sh | bash -s -- --version v0.6.1
#
#   Keyfari runs on Apple silicon only since the release after 0.6.1. On an Intel Mac this
#   installer refuses newer releases and points to 0.6.1, the last version for Intel, which
#   --version v0.6.1 installs.
#
#   Uninstall (add --purge to also remove settings and caches):
#     curl -fsSL https://raw.githubusercontent.com/hodgekou/keyfari/main/install.sh | bash -s -- --uninstall
#
# What it does: resolves the latest macOS release from GitHub Releases (ignoring Windows releases
# in the same repository) with fallback to the macOS appcast, verifies the DMG's SHA-256 checksum,
# code signature and bundle identifier, gracefully quits any running Keyfari, migrates previous or
# Homebrew installations while preserving settings, installs Keyfari.app to /Applications and opens it.

set -euo pipefail

REPO="hodgekou/keyfari"
APP_NAME="Keyfari"
BUNDLE_ID="app.keyfari.Keyfari"
APPLICATIONS_DIR="${KEYFARI_INSTALL_DIR:-/Applications}"
DEST="$APPLICATIONS_DIR/Keyfari.app"
MIN_MACOS_MAJOR=14
# The last release built for Intel as well as Apple silicon; later ones run on Apple silicon only.
LAST_INTEL_VERSION="0.6.1"
INSTALL_URL="https://raw.githubusercontent.com/$REPO/main/install.sh"
APPCAST_URL="https://hodgekou.github.io/keyfari/appcast.xml"

VERSION=""
UNINSTALL=0
PURGE=0
OPEN_APP=1
TMP=""
MOUNT=""
STAGE=""
LOCK="$APPLICATIONS_DIR/.Keyfari.install.lock"
LOCK_HELD=0
RESOLVED_VERSION=""
DMG_URL=""
SHA_URL=""
API_DIGEST=""

say()  { printf '\033[1m==>\033[0m %s\n' "$*"; }
warn() { printf '\033[33mWarning:\033[0m %s\n' "$*" >&2; }
die()  { printf '\033[31mError:\033[0m %s\n' "$*" >&2; exit 1; }

usage() {
  cat <<EOF
Usage: install.sh [--version vX.Y.Z] [--no-open]
       install.sh --uninstall [--purge]

  --version vX.Y.Z   Install a specific macOS release instead of the latest
                     (Intel Macs: v$LAST_INTEL_VERSION is the last version that runs on them)
  --no-open          Don't open Keyfari after installing
  --uninstall        Remove $DEST
  --purge            With --uninstall, also remove settings and caches
EOF
}

cleanup() {
  # Best effort: one failing step must not skip rollback, lock release, unmount or temp cleanup.
  set +e
  if [ -n "$STAGE" ]; then
    if run_privileged test -e "$STAGE/previous.app" || run_privileged test -L "$STAGE/previous.app"; then
      if [ ! -e "$DEST" ] && [ ! -L "$DEST" ]; then
        run_privileged mv "$STAGE/previous.app" "$DEST" || warn "Previous app saved in $STAGE/previous.app"
      fi
    fi
    if ! run_privileged test -e "$STAGE/previous.app" && ! run_privileged test -L "$STAGE/previous.app"; then
      run_privileged rm -rf "$STAGE"
    else
      warn "The previous copy of Keyfari is still in $STAGE/previous.app."
    fi
  fi
  if [ "$LOCK_HELD" -eq 1 ]; then
    run_privileged unlink "$LOCK"
  fi
  if [ -n "$MOUNT" ] && [ -d "$MOUNT" ]; then
    hdiutil detach "$MOUNT" -quiet >/dev/null 2>&1 || hdiutil detach "$MOUNT" -force -quiet >/dev/null 2>&1 || true
  fi
  if [ -n "$TMP" ] && [ -d "$TMP" ]; then
    rm -rf "$TMP"
  fi
}

parse_args() {
  while [ $# -gt 0 ]; do
    case "$1" in
      --version)
        [ $# -ge 2 ] || die "--version needs a value, e.g. --version v0.6.1"
        VERSION="$2"
        shift 2
        ;;
      --uninstall)
        UNINSTALL=1
        shift
        ;;
      --purge)
        PURGE=1
        shift
        ;;
      --no-open)
        OPEN_APP=0
        shift
        ;;
      -h|--help)
        usage
        exit 0
        ;;
      *)
        usage >&2
        die "Unknown option: $1"
        ;;
    esac
  done
  if [ -n "$VERSION" ]; then
    [[ "$VERSION" =~ ^v?[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "Invalid version: $VERSION (expected v1.2.3)"
    case "$VERSION" in
      v*) ;;
      *) VERSION="v$VERSION" ;;
    esac
  fi
}

check_system() {
  [ "$(uname -s)" = "Darwin" ] || die "Keyfari's install.sh only runs on macOS. For Windows, download Setup.exe from https://github.com/$REPO/releases"
  # As root, Keyfari would launch as root and --purge would target root's preferences instead of yours.
  [ "$(id -u)" -ne 0 ] || die "Run this installer as your normal user, without sudo."
  local major
  major="$(sw_vers -productVersion | cut -d. -f1)"
  [ "$major" -ge "$MIN_MACOS_MAJOR" ] 2>/dev/null || die "Keyfari needs macOS $MIN_MACOS_MAJOR or later (this Mac: $(sw_vers -productVersion))."
}

# hw.optional.arm64 is 1 on Apple silicon, also when this shell runs under Rosetta (where uname -m
# says x86_64). Intel Macs do not have it at all.
is_apple_silicon() {
  [ "$(sysctl -n hw.optional.arm64 2>/dev/null || true)" = "1" ]
}

# Succeeds when version $1 (1.2.3) is newer than version $2.
version_newer() {
  local a b i
  IFS=. read -r -a a <<< "$1"
  IFS=. read -r -a b <<< "$2"
  for i in 0 1 2; do
    if [ "$((10#${a[i]:-0}))" -ne "$((10#${b[i]:-0}))" ]; then
      [ "$((10#${a[i]:-0}))" -gt "$((10#${b[i]:-0}))" ]
      return
    fi
  done
  return 1
}

# Refuses a release that does not run on this Mac, before anything is downloaded.
check_architecture() {
  local version="${1#v}"
  if ! is_apple_silicon && version_newer "$version" "$LAST_INTEL_VERSION"; then
    die "Keyfari $version runs on Apple silicon only, and this Mac has an Intel processor.
Keyfari $LAST_INTEL_VERSION is the last version for Intel Macs. To install it, run:
  curl -fsSL $INSTALL_URL | bash -s -- --version v$LAST_INTEL_VERSION"
  fi
}

bundle_id_of() {
  /usr/libexec/PlistBuddy -c "Print :CFBundleIdentifier" "$1/Contents/Info.plist" 2>/dev/null || true
}

# Use sudo only when the target Applications folder isn't writable by the current user.
run_privileged() {
  if [ -w "$APPLICATIONS_DIR" ]; then
    "$@"
  else
    sudo "$@"
  fi
}

quit_running_app() {
  if ! pgrep -x "$APP_NAME" >/dev/null 2>&1; then
    return 0
  fi
  say "Quitting the running ${APP_NAME}…"
  osascript -e "tell application id \"$BUNDLE_ID\" to quit" >/dev/null 2>&1 || true
  local i=0
  while pgrep -x "$APP_NAME" >/dev/null 2>&1 && [ "$i" -lt 10 ]; do
    sleep 0.5
    i=$((i + 1))
  done
  if pgrep -x "$APP_NAME" >/dev/null 2>&1; then
    pkill -TERM -x "$APP_NAME" >/dev/null 2>&1 || true
    i=0
    while pgrep -x "$APP_NAME" >/dev/null 2>&1 && [ "$i" -lt 6 ]; do
      sleep 0.5
      i=$((i + 1))
    done
  fi
  if pgrep -x "$APP_NAME" >/dev/null 2>&1; then
    pkill -KILL -x "$APP_NAME" >/dev/null 2>&1 || true
    sleep 0.5
  fi
  if pgrep -x "$APP_NAME" >/dev/null 2>&1; then
    die "Could not quit $APP_NAME. Please quit it manually and run this installer again."
  fi
}

ensure_replaceable() {
  if [ -e "$DEST" ] || [ -L "$DEST" ]; then
    local existing
    existing="$(bundle_id_of "$DEST")"
    [ "$existing" = "$BUNDLE_ID" ] || die "$DEST exists but isn't $APP_NAME (bundle ID: ${existing:-unknown}). Not touching it."
  fi
}

lock_destination() {
  run_privileged /usr/bin/shlock -p "$$" -f "$LOCK" || die "Another $APP_NAME install or uninstall is in progress, or $APPLICATIONS_DIR is not writable."
  LOCK_HELD=1
}

# Resolves macOS release metadata from the GitHub Releases API JSON, filtering out Windows
# releases (windows-v*) and prereleases in the same repository.
parse_github_release_json() {
  local json_file="$1"
  local requested_tag="$2"
  /usr/bin/osascript -l JavaScript - "$json_file" "$requested_tag" <<'JXA'
ObjC.import("Foundation");

function parseVersion(tag) {
  var m = /^v([0-9]+)\.([0-9]+)\.([0-9]+)$/.exec(tag || "");
  if (!m) return null;
  return [parseInt(m[1], 10), parseInt(m[2], 10), parseInt(m[3], 10)];
}

function compareVersions(a, b) {
  for (var i = 0; i < 3; i++) {
    if (a[i] !== b[i]) return a[i] - b[i];
  }
  return 0;
}

function pickFromRelease(rel) {
  if (!rel || rel.draft) return null;
  var parsed = parseVersion(rel.tag_name);
  if (!parsed) return null;
  var version = rel.tag_name.slice(1);
  var dmgName = "Keyfari-" + version + ".dmg";
  var shaName = dmgName + ".sha256";
  var assets = rel.assets || [];
  var dmgAsset = null;
  var shaAsset = null;
  for (var i = 0; i < assets.length; i++) {
    if (assets[i].name === dmgName) dmgAsset = assets[i];
    if (assets[i].name === shaName) shaAsset = assets[i];
  }
  if (!dmgAsset || !dmgAsset.browser_download_url) return null;
  var digest = "";
  if (typeof dmgAsset.digest === "string" && /^sha256:[0-9a-f]{64}$/i.test(dmgAsset.digest)) {
    digest = dmgAsset.digest.slice(7).toLowerCase();
  }
  return {
    version: version,
    parsed: parsed,
    dmgUrl: dmgAsset.browser_download_url,
    shaUrl: shaAsset && shaAsset.browser_download_url ? shaAsset.browser_download_url : "",
    digest: digest
  };
}

function run(argv) {
  var path = argv[0];
  var requested = argv[1] || "";
  var data = $.NSData.dataWithContentsOfFile(path);
  if (!data) return "";
  var text = $.NSString.alloc.initWithDataEncoding(data, $.NSUTF8StringEncoding).js;
  var payload = JSON.parse(text);
  var best = null;
  if (Array.isArray(payload)) {
    for (var i = 0; i < payload.length; i++) {
      var rel = payload[i];
      if (rel.prerelease) continue;
      if (requested && rel.tag_name !== requested) continue;
      var candidate = pickFromRelease(rel);
      if (!candidate) continue;
      if (!best || compareVersions(candidate.parsed, best.parsed) > 0) {
        best = candidate;
      }
    }
  } else if (payload && typeof payload === "object") {
    best = pickFromRelease(payload);
  }
  if (!best) return "";
  return [best.version, best.dmgUrl, best.shaUrl, best.digest].join("|");
}
JXA
}

# Fallback resolver when the GitHub API is rate-limited: reads the macOS-only Sparkle appcast.
parse_appcast_xml() {
  local xml_file="$1"
  local requested_version="$2"
  local os_version="$3"
  /usr/bin/osascript -l JavaScript - "$xml_file" "$requested_version" "$os_version" <<'JXA'
ObjC.import("Foundation");

function parseVer(s) {
  var m = /^([0-9]+)(?:\.([0-9]+))?(?:\.([0-9]+))?$/.exec((s || "").trim());
  if (!m) return null;
  return [parseInt(m[1], 10), parseInt(m[2] || "0", 10), parseInt(m[3] || "0", 10)];
}

function cmp(a, b) {
  for (var i = 0; i < 3; i++) {
    if (a[i] !== b[i]) return a[i] - b[i];
  }
  return 0;
}

function run(argv) {
  var path = argv[0];
  var req = (argv[1] || "").replace(/^v/, "");
  var osVer = parseVer(argv[2]) || [14, 0, 0];
  var data = $.NSData.dataWithContentsOfFile(path);
  if (!data) return "";
  var xml = $.NSString.alloc.initWithDataEncoding(data, $.NSUTF8StringEncoding).js;
  var itemRe = /<item>([\s\S]*?)<\/item>/g;
  var match;
  var best = null;
  while ((match = itemRe.exec(xml)) !== null) {
    var block = match[1];
    var verMatch = /<sparkle:version>([^<]+)<\/sparkle:version>/.exec(block);
    var encMatch = /<enclosure\b[^>]*\burl="([^"]+)"/.exec(block);
    if (!verMatch || !encMatch) continue;
    var ver = verMatch[1].trim();
    var parsed = parseVer(ver);
    if (!parsed) continue;
    if (req && ver !== req) continue;
    var osAttr = /sparkle:os="([^"]+)"/.exec(block);
    if (osAttr && osAttr[1].toLowerCase() !== "macos" && osAttr[1].toLowerCase() !== "osx") continue;
    var minOsMatch = /<sparkle:minimumSystemVersion>([^<]+)<\/sparkle:minimumSystemVersion>/.exec(block);
    if (minOsMatch) {
      var minOs = parseVer(minOsMatch[1]);
      if (minOs && cmp(osVer, minOs) < 0) continue;
    }
    var url = encMatch[1].trim();
    if (!best || cmp(parsed, best.parsed) > 0) {
      best = { version: ver, parsed: parsed, dmgUrl: url, shaUrl: url + ".sha256", digest: "" };
    }
  }
  if (!best) return "";
  return [best.version, best.dmgUrl, best.shaUrl, best.digest].join("|");
}
JXA
}

resolve_release() {
  local meta=""
  local api_url
  if [ -n "$VERSION" ]; then
    api_url="https://api.github.com/repos/$REPO/releases/tags/$VERSION"
  else
    api_url="https://api.github.com/repos/$REPO/releases?per_page=30"
  fi

  if curl -fsSL --proto '=https' --tlsv1.2 --retry 3 \
    -H "Accept: application/vnd.github+json" \
    -H "X-GitHub-Api-Version: 2022-11-28" \
    -o "$TMP/releases.json" "$api_url" 2>/dev/null; then
    meta="$(parse_github_release_json "$TMP/releases.json" "$VERSION" 2>/dev/null || true)"
  fi

  if [ -z "$meta" ]; then
    local os_ver
    os_ver="$(sw_vers -productVersion)"
    if curl -fsSL --proto '=https' --tlsv1.2 --retry 3 -o "$TMP/appcast.xml" "$APPCAST_URL" 2>/dev/null; then
      meta="$(parse_appcast_xml "$TMP/appcast.xml" "$VERSION" "$os_ver" 2>/dev/null || true)"
    fi
  fi

  [ -n "$meta" ] || die "Could not find a macOS release${VERSION:+ for $VERSION}. Check https://github.com/$REPO/releases"

  # Pipe delimiter is non-whitespace IFS so empty fields (such as an absent .sha256 URL) never collapse.
  IFS='|' read -r RESOLVED_VERSION DMG_URL SHA_URL API_DIGEST <<< "$meta"
  [[ "$RESOLVED_VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "Resolved an invalid release version: $RESOLVED_VERSION"
  case "$DMG_URL" in
    "https://github.com/$REPO/releases/download/"*".dmg") ;;
    *) die "Refusing unexpected download URL: $DMG_URL" ;;
  esac
  if [ -n "$SHA_URL" ]; then
    case "$SHA_URL" in
      "https://github.com/$REPO/releases/download/"*".sha256") ;;
      *) die "Refusing unexpected checksum URL: $SHA_URL" ;;
    esac
  fi
}

verify_checksum() {
  local dmg_file="$1"
  local expected_from_file=""
  local expected=""

  if [ -n "$SHA_URL" ]; then
    if curl -fsSL --proto '=https' --tlsv1.2 --retry 3 -o "$TMP/release.dmg.sha256" "$SHA_URL" 2>/dev/null; then
      expected_from_file="$(awk '{print tolower($1); exit}' "$TMP/release.dmg.sha256")"
      [[ "$expected_from_file" =~ ^[0-9a-f]{64}$ ]] || die "The checksum file is malformed."
    fi
  fi

  if [ -n "$expected_from_file" ] && [ -n "$API_DIGEST" ]; then
    [ "$expected_from_file" = "$API_DIGEST" ] || die "Checksum file disagrees with the GitHub release digest. Aborting."
    expected="$expected_from_file"
  elif [ -n "$expected_from_file" ]; then
    expected="$expected_from_file"
  elif [ -n "$API_DIGEST" ]; then
    expected="$API_DIGEST"
  else
    die "Could not obtain a verified SHA-256 checksum for Keyfari $RESOLVED_VERSION. Please try again later."
  fi

  local actual
  actual="$(shasum -a 256 "$dmg_file" | awk '{print tolower($1)}')"
  [ "$expected" = "$actual" ] || die "Checksum mismatch. The download may be corrupted; please try again."
}

migrate_old_installations() {
  # Remove any stale user-local copy so LaunchServices opens the /Applications bundle.
  local user_app="$HOME/Applications/Keyfari.app"
  if [ "$user_app" != "$DEST" ] && { [ -e "$user_app" ] || [ -L "$user_app" ]; }; then
    if [ "$(bundle_id_of "$user_app")" = "$BUNDLE_ID" ]; then
      say "Removing duplicate copy in $user_app (keeping your settings)…"
      rm -rf "$user_app"
    fi
  fi

  # Retire any legacy Homebrew cask record without touching user preferences (never --zap).
  if [ "$APPLICATIONS_DIR" = "/Applications" ] && { [ -d "/opt/homebrew/Caskroom/keyfari" ] || [ -d "/usr/local/Caskroom/keyfari" ]; }; then
    say "Migrating from the retired Homebrew cask (your settings are kept)…"
    if command -v brew >/dev/null 2>&1; then
      HOMEBREW_NO_AUTO_UPDATE=1 HOMEBREW_NO_INSTALL_CLEANUP=1 brew uninstall --cask keyfari >/dev/null 2>&1 || true
    fi
  fi

  # Drop stale staged update caches so an older cached DMG is not offered after a fresh install.
  rm -rf "$HOME/Library/Caches/$BUNDLE_ID/Updates" "$HOME/Library/Caches/$BUNDLE_ID/org.sparkle-project.Sparkle" 2>/dev/null || true
}

uninstall() {
  if [ -e "$DEST" ] || [ -L "$DEST" ]; then
    lock_destination
  fi
  ensure_replaceable
  quit_running_app
  local removed=0
  if [ -e "$DEST" ] || [ -L "$DEST" ]; then
    say "Removing $DEST"
    run_privileged rm -rf "$DEST"
    removed=1
  else
    warn "$DEST wasn't found, so there was no app to remove."
  fi
  if [ "$PURGE" -eq 1 ]; then
    say "Removing settings and caches"
    defaults delete "$BUNDLE_ID" >/dev/null 2>&1 || true
    rm -rf "$HOME/Library/Caches/$BUNDLE_ID" "$HOME/Library/Application Support/Keyfari"
  fi
  if [ "$removed" -eq 1 ]; then
    say "$APP_NAME has been uninstalled."
  elif [ "$PURGE" -eq 1 ]; then
    say "Settings and caches have been removed."
  else
    say "Nothing to uninstall."
  fi
}

install() {
  TMP="$(mktemp -d)"

  if [ -n "$VERSION" ]; then
    check_architecture "$VERSION"
  fi
  say "Checking the latest macOS $APP_NAME release…"
  resolve_release
  check_architecture "$RESOLVED_VERSION"

  say "Downloading $APP_NAME ${RESOLVED_VERSION}…"
  curl -fL --proto '=https' --tlsv1.2 --retry 3 --progress-bar -o "$TMP/Keyfari.dmg" "$DMG_URL" \
    || die "Download failed. Check your network, or download the DMG from https://github.com/$REPO/releases"

  say "Verifying SHA-256 checksum…"
  verify_checksum "$TMP/Keyfari.dmg"

  MOUNT="$TMP/mount"
  mkdir -p "$MOUNT"
  hdiutil attach "$TMP/Keyfari.dmg" -nobrowse -readonly -noautoopen -mountpoint "$MOUNT" -quiet </dev/null \
    || die "Couldn't open the disk image."

  local src="$MOUNT/Keyfari.app"
  [ -d "$src" ] && [ ! -L "$src" ] || die "Keyfari.app wasn't found in the disk image."
  [ "$(bundle_id_of "$src")" = "$BUNDLE_ID" ] || die "Unexpected app in the disk image."
  codesign --verify --deep --strict "$src" >/dev/null 2>&1 || die "The app's code signature is invalid."
  # The version check above relies on LAST_INTEL_VERSION; the binary itself has the last word.
  if ! is_apple_silicon; then
    local binary_kind
    binary_kind="$(file -b "$src/Contents/MacOS/Keyfari" 2>/dev/null || true)"
    case "$binary_kind" in
      *x86_64*) ;;
      *) die "This Keyfari runs on Apple silicon only, and this Mac has an Intel processor. Install Keyfari $LAST_INTEL_VERSION with --version v$LAST_INTEL_VERSION." ;;
    esac
  fi

  local installed_version
  installed_version="$(/usr/libexec/PlistBuddy -c "Print :CFBundleShortVersionString" "$src/Contents/Info.plist" 2>/dev/null || echo "$RESOLVED_VERSION")"

  ensure_replaceable

  if [ ! -w "$APPLICATIONS_DIR" ]; then
    say "Administrator password needed to write to $APPLICATIONS_DIR."
  fi
  say "Installing $APP_NAME $installed_version to ${APPLICATIONS_DIR}…"
  lock_destination
  STAGE="$(run_privileged mktemp -d "$APPLICATIONS_DIR/.Keyfari.XXXXXXXX")"
  run_privileged ditto "$src" "$STAGE/Keyfari.app"
  run_privileged codesign --verify --deep --strict "$STAGE/Keyfari.app" >/dev/null 2>&1 \
    || die "The staged app's code signature is invalid."
  # Keyfari is signed with a self-signed certificate rather than an Apple Developer ID.
  # Removing quarantine after verifying SHA-256 and code signature lets it open cleanly.
  run_privileged xattr -dr com.apple.quarantine "$STAGE/Keyfari.app" >/dev/null 2>&1 || true

  ensure_replaceable
  quit_running_app
  if [ -e "$DEST" ] || [ -L "$DEST" ]; then
    run_privileged mv "$DEST" "$STAGE/previous.app"
  fi
  migrate_old_installations
  run_privileged mv "$STAGE/Keyfari.app" "$DEST"
  run_privileged rm -rf "$STAGE/previous.app"

  hdiutil detach "$MOUNT" -quiet >/dev/null 2>&1 || true
  MOUNT=""

  say "$APP_NAME $installed_version is installed. Your settings were preserved."
  if [ "$OPEN_APP" -eq 1 ]; then
    open "$DEST"
  fi
}

main() {
  parse_args "$@"
  check_system
  trap cleanup EXIT
  trap 'exit 1' HUP INT TERM
  if [ "$UNINSTALL" -eq 1 ]; then
    uninstall
  else
    install
  fi
}

# Everything runs from main, so a partially downloaded script never executes.
main "$@"
