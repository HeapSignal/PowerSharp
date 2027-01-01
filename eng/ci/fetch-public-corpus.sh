#!/usr/bin/env bash
# Fetches the corpus files that may be passed on into corpus/.cache, for a job whose pictures and reports everybody can download (FR-TST-483, D-093).
#
# The store is not public. POWERSHARP_CORPUS_STORE (the variable CORPUS_STORE of the repository) says where it is:
#   git@github.com:owner/store.git  a private Git repository with the files below the first two digits of their hash. CORPUS_STORE_KEY (the secret of this name) is a deploy key that can only read it.
#   https://...                     an object storage. POWERSHARP_CORPUS_STORE_QUERY (the secret CORPUS_STORE_QUERY) is the signature for reading.
# Of a Git repository only the files with "redistributable": true are downloaded, so nothing else is ever on the runner. Never put corpus/.cache or the copy into actions/cache: a pull request of
# anybody can read the caches of main.
#
# With --whole it takes all files but the group hostile, which belongs into jobs without a network and without secrets (FR-TST-500). That is only for a job that makes nothing public but the names of
# its tests: see test-with-whole-corpus.sh.
#
# Without a store, as in a fork, the job goes on with what is in the repository, and the summary says that no corpus file was compared: the tests of those files are then inconclusive.
set -euo pipefail

# The Ed25519 key of github.com, as https://api.github.com/meta has it.
github_host_key="github.com ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIOMqqnkVzrm0SdG6UOoqKLsabgH5C9okWi0dh2l9GKJl"

case "${1:-}" in
  "") files='.entries[] | select(.redistributable)'; selection=(--redistributable-only) ;;
  --whole) files='select(.group != "hostile") | .entries[]'; selection=(--exclude-group hostile) ;;
  *) echo "usage: fetch-public-corpus.sh [--whole]" >&2; exit 2 ;;
esac

without_store() {
  echo "::notice title=Corpus::$1"
  printf '%s\n\n' "$1" >> "${GITHUB_STEP_SUMMARY:-/dev/stdout}"
  exit 0
}

clone_store() {
  local work="$1"
  if [ -n "${CORPUS_STORE_KEY:-}" ]; then
    (umask 077 && printf '%s\n' "$CORPUS_STORE_KEY" > "$work/key")
    printf '%s\n' "$github_host_key" > "$work/known_hosts"
    export GIT_SSH_COMMAND="ssh -i $work/key -o IdentitiesOnly=yes -o StrictHostKeyChecking=yes -o UserKnownHostsFile=$work/known_hosts"
  fi
  jq -r "$files"' | "/" + .sha256[0:2] + "/" + .sha256' corpus/manifest/*.json | tr -d '\r' | sort -u > "$work/files"
  git clone --quiet --depth 1 --filter=blob:none --no-checkout "$POWERSHARP_CORPUS_STORE" "$work/store"
  git -C "$work/store" sparse-checkout set --no-cone --stdin < "$work/files"
  git -C "$work/store" -c core.autocrlf=false checkout --quiet
}

case "${POWERSHARP_CORPUS_STORE:-}" in
  "")
    without_store "The repository has no corpus store (variable CORPUS_STORE), so no file of the corpus was compared." ;;
  git@*|file://*)
    if [[ "$POWERSHARP_CORPUS_STORE" == git@* && -z "${CORPUS_STORE_KEY:-}" ]]; then
      without_store "The key of the corpus store (secret CORPUS_STORE_KEY) is missing, so no file of the corpus was compared."
    fi
    work="$(mktemp -d)"
    trap 'rm -rf "$work"' EXIT
    clone_store "$work"
    rm -f "$work/key"
    unset CORPUS_STORE_KEY GIT_SSH_COMMAND
    export POWERSHARP_CORPUS_STORE="$work/store" ;;
esac

bash "$(dirname "$0")/annotate.sh" dotnet run --project tools/corpus -c Release -- fetch "${selection[@]}"
