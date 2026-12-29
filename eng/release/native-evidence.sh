#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# The evidence for the gate of the native core (T35.17.02, NFR-NFR-280), one JSON file for each part and runtime identifier (tools/PowerSharp.Bench/NativeGateEvidence.cs):
#
#   bash eng/release/native-evidence.sh local <rid> <folder>       runs the parity and fallback tests here and takes the size of the library: parity, fallback, size
#   bash eng/release/native-evidence.sh runs <folder> <rid>...     asks GitHub for the runs of native.yml: sanitizers, fuzzing. Needs GH_TOKEN.
#
# A part without a run gets no file: no evidence is no pass. Sanitizers, Miri and the fuzz targets run on linux-x64 only, and count for every identifier, because
# the sources are the same; a run counts when its commit has the /native of this one.
set -euo pipefail

run_url="${GITHUB_SERVER_URL:-local}/${GITHUB_REPOSITORY:-run}/actions/runs/${GITHUB_RUN_ID:-0}"

check() { # <file> <passed> <run>
  mkdir -p "$(dirname "$1")"
  printf '{ "passed": %s, "run": "%s" }\n' "$2" "$3" > "$1"
}

case "${1:-}" in
  local)
    rid="${2:?the runtime identifier}"
    folder="${3:?the folder}/$rid"
    passed=true
    dotnet test --project tests/PowerSharp.Rendering.Native.Tests -c Release || passed=false
    check "$folder/parity.json" "$passed" "$run_url"
    passed=true
    dotnet test --project tests/PowerSharp.Integration.Tests -c Release -- --filter FullyQualifiedName~NativeFallbackTests || passed=false
    check "$folder/fallback.json" "$passed" "$run_url"
    for library in native/target/release/libpowersharp_render.so native/target/release/libpowersharp_render.dylib native/target/release/powersharp_render.dll; do
      if [ -f "$library" ]; then printf '{ "bytes": %s }\n' "$(wc -c < "$library" | tr -d ' ')" > "$folder/size.json"; fi
    done
    cat "$folder"/*.json
    ;;
  runs)
    folder="${2:?the folder}"
    shift 2
    tree="$(git rev-parse HEAD:native)"
    repository="${GITHUB_REPOSITORY:?}"
    # The conclusions of the jobs of a run whose names begin with one of the texts: one line for each job.
    jobs_of() { # <run> <regular expression>
      gh api --paginate "repos/$repository/actions/runs/$1/jobs?per_page=100" --jq '.jobs[] | [.name, .conclusion] | @tsv' < /dev/null \
        | awk -F '\t' -v name="$2" '$1 ~ name && $1 !~ /, short$/ { print $2 }'
    }

    sanitizers=""
    sanitizers_run=""
    nights=0
    counting=true
    newest=""
    while read -r run commit event; do
      same=false
      if [ "$(git rev-parse --verify --quiet "$commit:native" || true)" = "$tree" ]; then same=true; fi
      if [ -z "$sanitizers" ] && $same; then
        conclusions="$(jobs_of "$run" '^(address sanitizer|thread sanitizer|miri)')"
        # All three have to have run. A skipped job is no evidence either.
        if [ "$(grep -c . <<< "$conclusions")" -ge 3 ]; then
          if grep -qvx success <<< "$conclusions"; then sanitizers=false; else sanitizers=true; fi
          sanitizers_run="$GITHUB_SERVER_URL/$repository/actions/runs/$run"
        fi
      fi
      # The nights count from the newest back to the first with a finding, whatever the sources were (spec 35, NFR-NFR-280).
      if $counting && [ "$event" = "schedule" ]; then
        conclusions="$(jobs_of "$run" '^fuzz [(]')"
        if [ -n "$conclusions" ]; then
          if grep -qvx success <<< "$conclusions"; then counting=false; else nights=$((nights + 1)); fi
          newest="${newest:-$GITHUB_SERVER_URL/$repository/actions/runs/$run}"
        fi
      fi
    done < <(gh run list --repo "$repository" --workflow native.yml --branch "${DEFAULT_BRANCH:-main}" --status completed --limit 60 --json databaseId,headSha,event --jq '.[] | "\(.databaseId) \(.headSha) \(.event)"')
    for rid in "$@"; do
      if [ -n "$sanitizers" ]; then check "$folder/$rid/sanitizers.json" "$sanitizers" "$sanitizers_run"; fi
      if [ -n "$newest" ]; then
        mkdir -p "$folder/$rid"
        printf '{ "cleanNights": %s, "run": "%s" }\n' "$nights" "$newest" > "$folder/$rid/fuzzing.json"
      fi
    done
    echo "sanitizers: ${sanitizers:-no run}; clean nights: $nights"
    ;;
  *)
    echo "usage: native-evidence.sh local <rid> <folder> | runs <folder> <rid>..." >&2
    exit 2
    ;;
esac
