#!/usr/bin/env bash
# What made the NativeAOT programs larger in a day (T02.09.06, NFR-PLT-002, NFR-PLT-004).
#
#   bash eng/ci/compare-aot-size.sh <output folder>
#
# The workflow `ci` keeps the size statistics of the compiler for three programs as the artifact aot-mstat-linux-x64. This compares those of the newest push to main with those of the newest one
# that is at least 20 hours older, with `powersharp-eng size-diff`. The summary has a line for each program, and the whole table for one whose code and data grew by more than 2 %, which is a warning
# too. It never fails because of a size: the budgets are checked in `ci` (tools/SizeCheck). Needs gh with GH_TOKEN and GH_REPO, jq, and tools/PowerSharp.Eng built in Release.
set -euo pipefail
if [ $# -ne 1 ]; then
  echo "usage: compare-aot-size.sh <output folder>" >&2
  exit 2
fi

out="$1"
artifact=aot-mstat-linux-x64
summary="${GITHUB_STEP_SUMMARY:-/dev/null}"
mkdir -p "$out"

say() {
  echo "$1"
  echo "$1" >> "$summary"
}

# Only pushes: a run of a pull request can come from a branch that is called main too.
runs="$(gh run list --workflow ci.yml --branch main --event push --limit 60 --json databaseId,createdAt,headSha)"
lines="$(jq -r 'sort_by(.createdAt) | reverse | .[] | "\(.databaseId) \(.createdAt | fromdateiso8601) \(.headSha[0:12])"' <<< "$runs")"
now=""
now_time=0
before=""
while read -r id time commit; do
  if [ -z "$id" ]; then continue; fi
  if [ -z "$now" ]; then
    if gh run download "$id" --name "$artifact" --dir "$out/now" 2> /dev/null; then
      now="$commit"
      now_time="$time"
    fi
  elif [ $((now_time - time)) -ge 72000 ] && gh run download "$id" --name "$artifact" --dir "$out/before" 2> /dev/null; then
    before="$commit"
    break
  fi
done <<< "$lines"

if [ -z "$before" ]; then
  say "The sizes of the NativeAOT programs are not compared: there are no two runs of \`ci\` on main, a day apart, with the artifact \`$artifact\`."
  exit 0
fi

say "### Size of the NativeAOT programs, $before to $now"
say ""
compared=0
for file in "$out"/now/*.mstat; do
  name="$(basename "$file" .mstat)"
  if [ ! -f "$out/before/$name.mstat" ]; then
    say "- $name: new"
    continue
  fi

  dotnet tools/PowerSharp.Eng/bin/Release/net10.0/powersharp-eng.dll size-diff "$out/before/$name.mstat" "$file" > "$out/$name.md"
  # The first line is "Code and data: 1,234 bytes before, 1,250 now (+16)."
  read -r old new <<< "$(sed -nE '1s/^Code and data: ([0-9,]+) bytes before, ([0-9,]+) now .*/\1 \2/p' "$out/$name.md" | tr -d ',')"
  if [ -z "${old:-}" ] || [ -z "${new:-}" ]; then
    echo "::error::The report of size-diff for $name does not begin with the two sizes."
    exit 1
  fi

  compared=$((compared + 1))
  say "- $name: $(head -n 1 "$out/$name.md")"
  if [ $((new * 100)) -gt $((old * 102)) ]; then
    echo "::warning title=NativeAOT size::$name grew by more than 2 % from $before to $now: $old to $new bytes of code and data. The summary shows what grew."
    { echo; echo "<details open><summary>What grew in $name</summary>"; echo; cat "$out/$name.md"; echo; echo "</details>"; echo; } >> "$summary"
  fi
done
if [ "$compared" -eq 0 ]; then echo "::warning::No program is in both runs, so no size was compared."; fi
