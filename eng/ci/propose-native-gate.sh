#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# T26.15.06, TR-NAT-012: one open pull request with the report and the table that the gate of the native core has decided (.github/workflows/propose-native-gate.yml). A person reads and merges it: the
# table is where the core is on by default. A run whose files are those of BASE_BRANCH opens nothing and closes a request that is still open.
#
# A repository can forbid workflows to open pull requests (Settings, Actions, General, "Allow GitHub Actions to create and approve pull requests"). Then the branch is pushed all the same, and the
# summary of the job has the address where a person opens the request.
#
#   propose-native-gate.sh <folder>    native-gate.md and NativeDefaults.g.cs of the job `decide`
#
# Environment: GH_TOKEN and GH_REPO for gh, BASE_BRANCH, and GITHUB_SERVER_URL, GITHUB_RUN_ID and GITHUB_STEP_SUMMARY as every job has them. The checkout is of BASE_BRANCH.
set -euo pipefail

folder="$1"
branch=native-gate/update
title="E26: Gate of the native core"
report=docs/perf/native-gate.md
table=src/PowerSharp.Rendering.Native/NativeDefaults.g.cs
server="${GITHUB_SERVER_URL:-https://github.com}"

request=$(gh pr list --head "$branch" --state open --json number --jq '.[0].number // empty')
git switch --quiet -C "$branch"
cp "$folder/native-gate.md" "$report"
cp "$folder/NativeDefaults.g.cs" "$table"
if git diff --quiet -- "$report" "$table"; then
  if [ -n "$request" ]; then gh pr close "$request" --comment "The newest run has decided what the main branch already has."; fi
  echo "The gate stays as it is."
  exit 0
fi

body="$folder/pull-request.md"
{
  echo "The report and the table that [this run]($server/$GH_REPO/actions/runs/${GITHUB_RUN_ID:-0}) of the gate has written (spec 35 section 6.4). Both files are generated; do not edit them."
  echo
  if git diff --quiet -- "$table"; then
    echo "The core stays on or off by default on every system as it was."
  else
    echo "**The default changes** on at least one system; the report says where and why."
  fi
  echo
  echo "GitHub starts no checks for a branch that a workflow has pushed: close and open this request again to start them."
} > "$body"

git -c user.name="github-actions[bot]" -c user.email="41898282+github-actions[bot]@users.noreply.github.com" commit --quiet -m "$title" -- "$report" "$table"
# Each run builds the branch anew on the base branch; nobody else writes to it.
git push --quiet --force origin "$branch"
if [ -n "$request" ]; then
  gh pr edit "$request" --body-file "$body"
  exit 0
fi

status=0
answer=$(gh pr create --head "$branch" --base "$BASE_BRANCH" --title "$title" --body-file "$body" 2>&1) || status=$?
printf '%s\n' "$answer"
if [ "$status" -ne 0 ]; then
  case "$answer" in
    *"not permitted to create or approve pull requests"*) ;;
    *) exit "$status" ;;
  esac
  {
    echo "### The pull request of the gate has to be opened by hand"
    echo
    echo "This repository does not let workflows open pull requests. The files are on the branch \`$branch\`:"
    echo "[open the pull request]($server/$GH_REPO/compare/$BASE_BRANCH...$branch?expand=1)."
    echo
    cat "$body"
  } >> "${GITHUB_STEP_SUMMARY:-/dev/stdout}"
  echo "::warning title=Native gate::Workflows may not open pull requests here. The summary of this job has the address to open it by hand."
fi
