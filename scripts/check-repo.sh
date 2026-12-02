#!/bin/bash
# SPDX-License-Identifier: GPL-3.0-only
# Checks the things about the repository that neither the compiler nor the tests see:
# licence headers, translations nobody uses, paths in the documentation that do not exist,
# and version numbers that disagree.
#
# Usage: scripts/check-repo.sh
set -euo pipefail

cd "$(dirname "$0")/.."
failures=0

# The files Git knows about or would add: tracked ones, and new ones that are not ignored, so
# the checks also see a file before its first commit.
repo_files() {
  git ls-files --cached --others --exclude-standard -- "$@" | while IFS= read -r path; do
    [ -e "$path" ] && printf '%s\n' "$path"
  done
}

fail() {
  echo "error: $*" >&2
  failures=$((failures + 1))
}

# Every source file and script carries the licence identifier in its first lines. XML files
# such as .csproj and .xaml carry it as an XML comment, which this finds just the same.
while IFS= read -r file; do
  if ! head -n 3 "$file" | grep -q "SPDX-License-Identifier: GPL-3.0-only"; then
    fail "$file has no SPDX licence identifier in its first three lines"
  fi
done < <(
  repo_files 'Sources/*.swift' 'Tests/*.swift' 'scripts/*' install.sh Package.swift \
    'windows/*.cs' 'windows/*.csproj' 'windows/*.props' 'windows/*.ps1' 'windows/*.xaml' 'windows/*.sh'
)

# Every script can be run directly.
while IFS= read -r file; do
  [ -x "$file" ] || fail "$file is not executable"
done < <(repo_files install.sh 'scripts/*.sh' 'windows/*.sh')

# Every translated text is used somewhere. The English text is the key, so it appears
# as a string literal wherever it is shown.
table="Sources/KeyfariCore/Settings/Localization.swift"
while IFS= read -r key; do
  if ! grep -rqF --include='*.swift' --exclude="$(basename "$table")" -- "\"$key\"" Sources; then
    fail "translation \"$key\" in $table is not used"
  fi
done < <(sed -n '/static let table/,$p' "$table" | sed -nE 's/^ {8}"(([^"\\]|\\.)+)" *:.*$/\1/p')

# The same for the Windows version, whose tables are dictionaries with entries such as
#         ["English text"] = new("中文", "日本語"),
windows_tables=(windows/src/Keyfari.Core/Settings/Localization.Table.cs windows/src/Keyfari.Core/Settings/Localization.Modes.cs)
for table in "${windows_tables[@]}"; do
  [ -f "$table" ] || continue
  while IFS= read -r key; do
    if ! grep -rqF --include='*.cs' --exclude-dir=bin --exclude-dir=obj \
      --exclude="$(basename "${windows_tables[0]}")" --exclude="$(basename "${windows_tables[1]}")" \
      -- "\"$key\"" windows/src; then
      fail "translation \"$key\" in $table is not used"
    fi
  done < <(sed -nE 's/^ {8}\["(([^"\\]|\\.)+)"\] *=.*$/\1/p' "$table")
done

# Paths named in the documentation exist.
for document in README.md CONTRIBUTING.md windows/README.md; do
  [ -f "$document" ] || continue
  while IFS= read -r path; do
    [ -e "$path" ] || fail "$document mentions $path, which does not exist"
  done < <(
    # shellcheck disable=SC2016 # The backticks are the ones Markdown puts around code.
    grep -oE '`[^` ]+`' "$document" | tr -d '`' \
      | grep -E '^(Sources|Tests|Resources|scripts|docs|site|Casks|windows|\.github)/[A-Za-z0-9_./-]+$|^[A-Z_]+\.md$|^\.swift-format$|^Package\.swift$' \
      | sort -u
  )
done

# The update feed, once there is one, is well-formed. CI runs these checks on Linux, which may
# not have xmllint, so Python's parser stands in for it there.
well_formed_xml() {
  if command -v xmllint >/dev/null 2>&1; then
    xmllint --noout "$1" 2>/dev/null
  else
    python3 -I -c 'import sys, xml.etree.ElementTree as tree; tree.parse(sys.argv[1])' "$1" 2>/dev/null
  fi
}
if [ -f site/appcast.xml ] && ! well_formed_xml site/appcast.xml; then
  fail "site/appcast.xml is not well-formed XML"
fi

# The bundle's version is the newest one in the changelog.
plist_version="$(/usr/bin/sed -n '/CFBundleShortVersionString/{n;s/.*<string>\(.*\)<\/string>.*/\1/p;}' Resources/Info.plist)"
changelog_version="$(sed -nE 's/^## \[([0-9]+\.[0-9]+\.[0-9]+)\].*/\1/p' CHANGELOG.md | head -n 1)"
bundle_version="$(/usr/bin/sed -n '/CFBundleVersion/{n;s/.*<string>\(.*\)<\/string>.*/\1/p;}' Resources/Info.plist)"
if [ "$bundle_version" != "$plist_version" ]; then
  # The updater compares CFBundleVersion, so it has to say the same as the version people see.
  fail "Resources/Info.plist has CFBundleVersion $bundle_version but CFBundleShortVersionString $plist_version"
fi
if [ "$plist_version" != "$changelog_version" ]; then
  fail "Resources/Info.plist says version $plist_version, but the newest version in CHANGELOG.md is $changelog_version"
fi

# The Windows version is numbered on its own: its project version is the newest one in its
# changelog. The release workflow checks the tag against both.
if [ -d windows ]; then
  windows_project_version="$(sed -nE 's/.*<Version>([^<]+)<\/Version>.*/\1/p' windows/Directory.Build.props | head -n 1)"
  windows_changelog_version="$(sed -nE 's/^## \[([0-9]+\.[0-9]+\.[0-9]+)\].*/\1/p' windows/CHANGELOG.md | head -n 1)"
  if [ "$windows_project_version" != "$windows_changelog_version" ]; then
    fail "windows/Directory.Build.props says version $windows_project_version, but the newest version in windows/CHANGELOG.md is $windows_changelog_version"
  fi
fi

if [ "$failures" -gt 0 ]; then
  echo "$failures problem(s) found" >&2
  exit 1
fi
echo "Repository checks passed"
