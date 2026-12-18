#!/usr/bin/env bash
# Point a web client's config.json at a deployed API and stamp the release version.
#
#   set-web-client-config.sh <path/to/config.json> <base_url> <version>
#
# Only base_url and version are replaced; every other key in the checked-in
# config.json is kept. The client imports config.json directly, so TypeScript
# derives the config's type from whatever keys the file holds at build time.
# The deploy workflow used to regenerate the file from a two-key heredoc, which
# silently dropped hints_enabled and broke `tsc` at release time only (3.1.0 and
# 3.2.0 both failed that way). Patching in place means a key added to the
# checked-in config.json reaches the production build with no workflow change.
#
# Used by deploy.yml, and by the web-production-build job in dotnet.yml, which
# runs this same rewrite on every PR so a mismatch fails CI instead of a release.
set -euo pipefail

if [ "$#" -ne 3 ]; then
    echo "usage: $0 <config.json> <base_url> <version>" >&2
    exit 2
fi

config="$1"
base_url="$2"
version="$3"

patched="$(jq --indent 4 --arg base_url "$base_url" --arg version "$version" \
    '.base_url = $base_url | .version = $version' "$config")"
printf '%s\n' "$patched" > "$config"
