#!/usr/bin/env bash
# Runs tests against the whole corpus, also against the files that must not be passed on, in a job whose log everybody can read (FR-TST-483, D-093).
#
#   bash eng/ci/test-with-whole-corpus.sh <folder of the built test project> <filter> <fewest>
#
# The messages of a test can quote a file: its text, its XML, its names. So what the tests write goes into a file that is deleted at the end, and the log has only how many tests passed and the names of
# those that failed, which name a file by its ID. To see why one failed, run it on a computer that has the corpus. The job must not upload anything either.
# With fewer than <fewest> passed tests the job fails: a test without its file is inconclusive, which fails nothing.
set -euo pipefail

if [ $# -ne 3 ]; then
  echo "usage: test-with-whole-corpus.sh <project> <filter> <fewest>" >&2
  exit 2
fi

log="$(mktemp)"
trap 'rm -f "$log"' EXIT
unset POWERSHARP_HARNESS_LOGS

status=0
"$1/bin/Release/net10.0/$(basename "$1")" --progress off --no-ansi --filter "$2" > "$log" 2>&1 || status=$?

count() {
  sed -nE "s/^ *$1: ([0-9]+).*/\1/p" "$log" | tail -n 1
}

passed="$(count succeeded)"
if [ -z "$passed" ]; then
  echo "::error::The test program ended with $status before it had a result."
  exit 1
fi

failed="$(count failed)"
echo "$passed tests passed, ${failed:-0} failed, $(count skipped) had nothing to compare." | tee -a "${GITHUB_STEP_SUMMARY:-/dev/null}"
while IFS= read -r name; do
  echo "::error title=Whole corpus::$name"
done < <(sed -nE 's/^failed (.*) \([0-9a-z ]+\)$/\1/p' "$log" | tr -cd '[:print:]\n' | cut -c1-200 | sort -u | head -n 50)
if [ "$passed" -lt "$3" ]; then
  echo "::error::Only $passed tests passed; with the corpus there are at least $3."
  exit 1
fi

exit "$status"
