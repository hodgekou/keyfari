#!/bin/bash
# SPDX-License-Identifier: GPL-3.0-only
# Prints the release notes for one Windows version: its section of windows/CHANGELOG.md, then
# how to install. With --changes-only it prints just the section, which the installer and the
# in-app update dialog show.
#
# Usage: windows/scripts/release-notes.sh <version> [--changes-only]
set -euo pipefail

version="${1:?usage: $0 <version> [--changes-only]}"
cd "$(dirname "$0")/.."

# The lines between this version's heading and the next one.
changes="$(awk -v heading="## [$version]" '
  index($0, heading) == 1 { printing = 1; next }
  printing && /^## \[/ { exit }
  printing { print }
' CHANGELOG.md)"

if [ -z "${changes//[[:space:]]/}" ]; then
  echo "error: windows/CHANGELOG.md has no section for $version" >&2
  exit 1
fi

echo "$changes"
[ "${2:-}" = "--changes-only" ] && exit 0

cat <<NOTES

## Install

This is a preview of Keyfari for Windows 10 22H2 or later and Windows 11. Download the installer for your PC under **Assets**:

- \`Keyfari-win-x64-Setup.exe\` for most PCs (Intel or AMD)
- \`Keyfari-win-arm64-Setup.exe\` for PCs with an Arm processor, such as Snapdragon

The installer needs no administrator rights and installs Keyfari for your account only. If Windows SmartScreen says it protected your PC, choose **More info**, then **Run anyway**. Keyfari then updates itself.

[First launch, shortcuts and known limitations](https://github.com/hodgekou/keyfari/blob/main/windows/README.md) · [Code signing policy](https://github.com/hodgekou/keyfari/blob/main/windows/README.md#code-signing-policy) · [Privacy](https://github.com/hodgekou/keyfari/blob/main/windows/README.md#privacy)
NOTES
