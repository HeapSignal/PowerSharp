#!/usr/bin/env bash
# Keeps the issues of a scheduled check equal to its result: one issue for each finding, found by the label and the title.
#
#   bash eng/ci/sync-issues.sh <folder> [<color>]
#
# <folder>/issues.json is {"label": "...", "description": "...", "issues": [{"title": "...", "bodyFile": "..."}]}. A finding without an issue gets one; the text of an
# issue that is there is replaced, and one that somebody closed is opened again. An open issue with the label that has no finding any more is closed, unless its title is in the optional list
# "manual": a person closes that one.
#
# Environment: GH_TOKEN (issues: write) and GH_REPO for gh, and RUN_URL, the address of the run for the comment. Texts reach gh as arguments and files, never as part of a command.
set -euo pipefail
if [ $# -lt 1 ]; then
  echo "usage: sync-issues.sh <folder> [<color>]" >&2
  exit 2
fi
folder="$1"
color="${2:-FBCA04}"

label=$(jq -r '.label' "$folder/issues.json")
gh label create "$label" --color "$color" --description "$(jq -r '.description' "$folder/issues.json")" --force
# An open issue comes before a closed one with the same title.
known=$(gh issue list --label "$label" --state all --limit 1000 --json number,title,state | jq 'sort_by(.state != "OPEN")')

# Not inside the loops: bash goes on after an error in <( ) or in the list of a `for`.
findings=$(jq -c '.issues[]' "$folder/issues.json")
gone=$(jq -r --slurpfile now "$folder/issues.json" '(($now[0].issues | map(.title)) + ($now[0].manual // [])) as $titles | .[] | select(.state == "OPEN" and (.title as $title | $titles | index($title) | not)) | .number' <<< "$known")

while IFS= read -r issue <&3; do
  if [ -z "$issue" ]; then continue; fi
  title=$(jq -r '.title' <<< "$issue")
  body="$folder/$(jq -r '.bodyFile' <<< "$issue")"
  IFS=' ' read -r number state <<< "$(jq -r --arg title "$title" 'map(select(.title == $title)) | first | if . then "\(.number) \(.state)" else "" end' <<< "$known")"
  if [ -z "$number" ]; then
    gh issue create --title "$title" --label "$label" --body-file "$body"
  else
    if [ "$state" != "OPEN" ]; then gh issue reopen "$number"; fi
    gh issue edit "$number" --body-file "$body"
  fi
done 3<<< "$findings"

for number in $gone; do
  gh issue close "$number" --comment "The check does not report this any more: ${RUN_URL:-}"
done
