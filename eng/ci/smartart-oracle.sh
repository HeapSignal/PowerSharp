#!/usr/bin/env bash
# Puts the reports of the SmartArt layout oracle into the job summary and beside the test results (T18.28.02, TR-SMA-005): a line for each layout, and
# the first 60 lines of the report of a layout that differs from PowerPoint. The step runs it with annotate.sh, so that a failure says what it was.
#
#   bash eng/ci/smartart-oracle.sh <folder of the reports> <folder of the test results>
#
# Environment: GITHUB_STEP_SUMMARY. The files may have the line ends of Windows. Written for bash 3.2, which macOS has.
set -euo pipefail
if [ $# -ne 2 ]; then
  echo "usage: smartart-oracle.sh <reports> <results>" >&2
  exit 2
fi

echo "### SmartArt layout oracle" >> "$GITHUB_STEP_SUMMARY"
found=0
for report in "$1"/*.txt; do
  if [ ! -f "$report" ]; then continue; fi
  found=$((found + 1))
  mkdir -p "$2"
  cp "$report" "$2/"
  awk -v name="$(basename "$report" .txt)" '
    { sub(/\r$/, "") }
    NR == 1 { print "- " name ": " $0; first = $0 }
    NR == 2 { print "```"; print first }
    NR >= 2 && NR <= 60 { print }
    END { if (NR >= 2) print "```" }
  ' "$report" >> "$GITHUB_STEP_SUMMARY"
done
if [ "$found" -eq 0 ]; then echo "No reports: the tests did not run." >> "$GITHUB_STEP_SUMMARY"; fi
echo "$found reports"
