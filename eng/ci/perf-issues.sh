#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Opens an issue for each benchmark that got slower for three nights (T35.09.03, FR-NFR-071). `powersharp-bench regressions` writes the file; a benchmark whose issue
# is open already gets no second one. Needs GH_TOKEN with the right to write issues.
#
#   bash eng/ci/perf-issues.sh <issues.json>
set -euo pipefail
issues="${1:?the file of powersharp-bench regressions}"
count="$(jq length "$issues")"
if [ "$count" = 0 ]; then
  echo "No benchmark got slower."
  exit 0
fi

open="$(gh issue list --repo "$GITHUB_REPOSITORY" --state open --search '"[perf]" in:title' --limit 1000 --json title)"
for ((i = 0; i < count; i++)); do
  title="$(jq -r ".[$i].title" "$issues")"
  if jq -e --arg title "$title" 'any(.[]; .title == $title)' <<< "$open" > /dev/null; then
    echo "open already: $title"
    continue
  fi
  jq -r ".[$i].body" "$issues" | gh issue create --repo "$GITHUB_REPOSITORY" --title "$title" --body-file -
done
