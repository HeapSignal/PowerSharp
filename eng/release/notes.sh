#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Writes the notes of a release (T02.08.08, FR-PLT-075) from the release before it to this commit: `powersharp-eng release-notes`, the state of each kind of signature,
# and what the performance gate said, if it ran.
#
#   bash eng/release/notes.sh <tag> <file> <state of the packages> <state of the Windows libraries> <state of the macOS libraries> [<notes of the performance gate>]
#
# Notes that are too long for a release on GitHub are shortened; <file without .md>-full.md then has everything. It needs the history and the tags.
set -euo pipefail
if [ $# -lt 5 ]; then
  echo "usage: notes.sh <tag> <file> <packages> <windows> <macos> [<notes of the performance gate>]" >&2
  exit 2
fi

tag="$1"
file="$2"
# The release before: the newest tag of an ancestor, or the first commit when there is none.
first=()
if ! before="$(git describe --tags --abbrev=0 --match 'v[0-9]*' --exclude "$tag" HEAD 2> /dev/null)"; then
  before="$(git rev-list --max-parents=0 HEAD | tail -n 1)"
  first=(--first)
fi
arguments=(release-notes "$before" HEAD --output "$file" ${first[@]+"${first[@]}"})
if [ "$3$4$5" = "signedsignedsigned" ]; then arguments+=(--signed); fi
dotnet tools/PowerSharp.Eng/bin/Release/net10.0/powersharp-eng.dll "${arguments[@]}"
{
  echo
  echo "## Signatures"
  echo
  echo "| Files | State |"
  echo "|---|---|"
  echo "| NuGet packages | $3 |"
  echo "| Native libraries for Windows | $4 |"
  echo "| Native libraries for macOS | $5 |"
  if [ -n "${6:-}" ] && [ -f "$6" ]; then
    echo
    cat "$6"
  fi
} >> "$file"

# GitHub takes no more than 125,000 characters as the text of a release. Longer notes keep the number of changes of each part, and the whole becomes a file of the release.
if [ "$(wc -c < "$file")" -gt 120000 ]; then
  full="${file%.md}-full.md"
  mv "$file" "$full"
  awk '
    function finish() { if (counting) print count " changes, listed in release-notes.md.\n"; counting = 0 }
    /^## / { finish(); counting = /^## (E[0-9]+: |Other changes)/; count = 0; print; if (counting) print ""; next }
    counting { if (/^- /) count++; next }
    { print }
    END { finish() }' "$full" > "$file"
fi
