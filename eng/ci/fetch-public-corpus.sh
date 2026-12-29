#!/usr/bin/env bash
# Fetches the corpus files that may be passed on into corpus/.cache, for a job whose pictures and reports everybody can download (FR-TST-483, D-093).
#
# The store is not public. POWERSHARP_CORPUS_STORE is its address (the variable CORPUS_STORE of the repository) and POWERSHARP_CORPUS_STORE_QUERY the signature for reading (the secret
# CORPUS_STORE_QUERY). Without a store the job goes on with what is in the repository, and the summary says that no corpus file was compared: the tests of those files are then inconclusive.
set -euo pipefail
if [ -n "${POWERSHARP_CORPUS_STORE:-}" ]; then
  bash "$(dirname "$0")/annotate.sh" dotnet run --project tools/corpus -c Release -- fetch --redistributable-only
  exit
fi
message="The repository has no corpus store (variable CORPUS_STORE), so no file of the corpus was compared."
echo "::notice title=Corpus::$message"
printf '%s\n\n' "$message" >> "${GITHUB_STEP_SUMMARY:-/dev/stdout}"
