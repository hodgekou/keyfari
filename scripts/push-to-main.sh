#!/bin/bash
# SPDX-License-Identifier: GPL-3.0-only
# Pushes the checked-out commit to main with the repository's deploy key. main only takes
# changes through pull requests; the deploy key is the one actor its ruleset lets push directly,
# so the release workflows can point the cask and the update feed at a new release.
# A push made with the key, unlike one made with the job's token, starts the workflows that
# watch main, such as the one that publishes the site and the update feed with it.
#
# Usage: scripts/push-to-main.sh
#
# Environment:
#   MAIN_DEPLOY_KEY    The private half of the deploy key. It is written to a file only this user
#                      can read, used for this one push and deleted; it is never printed.
#   GITHUB_REPOSITORY  owner/name of the repository, set by GitHub Actions.
#   GH_TOKEN           A token for gh, to read GitHub's SSH host keys.
set -euo pipefail

if [ -z "${MAIN_DEPLOY_KEY:-}" ]; then
  echo "error: no MAIN_DEPLOY_KEY, and main takes no push without it" >&2
  exit 78
fi
repository="${GITHUB_REPOSITORY:-}"
if ! [[ "$repository" =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ ]]; then
  echo "error: GITHUB_REPOSITORY is not of the form owner/name" >&2
  exit 64
fi

folder="$(mktemp -d)"
trap 'rm -rf "$folder"' EXIT
(umask 077 && printf '%s\n' "$MAIN_DEPLOY_KEY" > "$folder/key")
# GitHub's host keys, read over HTTPS, so the key is only ever offered to GitHub.
gh api meta --jq '.ssh_keys[] | "github.com " + .' > "$folder/known_hosts"
if ! [ -s "$folder/known_hosts" ]; then
  echo "error: GitHub listed no SSH host keys" >&2
  exit 69
fi

GIT_SSH_COMMAND="ssh -i '$folder/key' -o IdentitiesOnly=yes -o UserKnownHostsFile='$folder/known_hosts' -o StrictHostKeyChecking=yes" \
  git push "git@github.com:$repository.git" HEAD:main
