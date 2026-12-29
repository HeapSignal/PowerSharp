#!/usr/bin/env bash
# Compares the pinned version of the Unicode Character Database with the newest release (T12.27.05, FR-LYT-115).
#
#   bash eng/ci/check-unicode.sh <folder>
#
# Writes <folder>/issues.json for sync-issues.sh: one issue when Unicode has a newer release than eng/unicode/versions.json, none when the pinned one is the newest. The newest version is in the
# first line of a file in the folder that Unicode keeps for it ("# Blocks-17.0.0.txt"). That line is data: only a version of three numbers is taken from it. Exit code 1 when there is none,
# so that a change at unicode.org is seen and does not look like "nothing new".
set -euo pipefail
if [ $# -ne 1 ]; then
  echo "usage: check-unicode.sh <folder>" >&2
  exit 2
fi
folder="$1"
source="https://www.unicode.org/Public/UCD/latest/ucd/Blocks.txt"

pinned=$(jq -r '.current' eng/unicode/versions.json)
mkdir -p "$folder"
curl --fail --silent --show-error --location --proto '=https' --retry 5 --max-time 120 --output "$folder/Blocks.txt" "$source"
latest=$(sed -n -E '1s/^# Blocks-([0-9]+\.[0-9]+\.[0-9]+)\.txt[[:space:]]*$/\1/p' "$folder/Blocks.txt")
if [ -z "$latest" ]; then
  echo "::error title=Unicode::$source does not begin with the name and the version of the file."
  exit 1
fi

issues='[]'
if [ "$latest" != "$pinned" ] && [ "$(printf '%s\n%s\n' "$pinned" "$latest" | sort -t . -k 1,1n -k 2,2n -k 3,3n | tail -n 1)" = "$latest" ]; then
  verdict="Unicode $latest is out; the tables are those of $pinned."
  cat > "$folder/adopt.md" <<EOF
Unicode $latest is published, and \`eng/unicode/versions.json\` pins $pinned. FR-LYT-115 wants it in the next release of PowerSharp.

The steps are in [eng/unicode/README.md](https://github.com/${GITHUB_REPOSITORY:-}/blob/main/eng/unicode/README.md#adopting-a-new-unicode-version). In short:

1. Read the notes: https://www.unicode.org/versions/Unicode$latest/
2. \`dotnet run tools/UnicodeGen/UnicodeGen.cs -- fetch --version $latest --pin --current\`, then \`parse\` and \`generate\`.
3. Run the conformance tests of the new version again.
4. Update the standards index and the version that spec 12, spec 36 and ADR-0008 name.

This issue closes by itself when the pinned version is the newest.
EOF
  issues=$(jq -n --arg title "Adopt Unicode $latest" '[{title: $title, bodyFile: "adopt.md"}]')
else
  verdict="Unicode $pinned is pinned; the newest release is $latest."
fi
jq -n --argjson issues "$issues" '{label: "unicode-update", description: "A new Unicode release has to be adopted (FR-LYT-115)", issues: $issues}' > "$folder/issues.json"
echo "$verdict"
if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then printf '### Unicode version\n\n%s\n' "$verdict" >> "$GITHUB_STEP_SUMMARY"; fi
