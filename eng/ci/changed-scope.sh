#!/usr/bin/env bash
# Says whether a run of `ci` may leave out the systems that a change cannot reach (docs/dev/ci.md, "Changes of documentation and npm packages").
#
#   GH_TOKEN=<token> GH_REPO=<owner/name> DEFAULT_BRANCH=main EVENT=<event> REF=<ref> bash eng/ci/changed-scope.sh
#
# Writes code=true or code=false to GITHUB_OUTPUT. It is false only when every file that differs from the last push to the default branch whose run of `ci`
# passed is documentation or belongs to the npm projects: no assembly is made from these, so the systems and the NativeAOT programs of that run are those of
# this commit too. The comparison is not with the commit before: when its run failed or was stopped, nobody has seen its code pass, and this run has to.
# Without such a run or commit, for every event but a pull request and a push to a branch, and when anything goes wrong, it is true.
#
# The tests read many of these files, so linux-x64 runs every test and check in both cases.
#
# web.yml asks the same of its own runs: WORKFLOW names it, and NEEDED is the expression of the files that its jobs are for. Then every other file counts as documentation.
set -euo pipefail

# Files that no assembly, package or NativeAOT program is made from. A file that is not named here is code, like THIRD-PARTY-NOTICES.md, which is in every package.
readonly documents='^(docs/|apps/(web|docs)/|(AGENTS|CHANGELOG|README|SECURITY)\.md$)'

decide() {
  echo "$2"
  echo "code=$1" >> "${GITHUB_OUTPUT:-/dev/stdout}"
  exit 0
}

case "${EVENT:-}:${REF:-}" in
  pull_request:* | push:refs/heads/*) ;;
  *) decide true "A run for '${EVENT:-}' of '${REF:-}' has everything." ;;
esac

# Only pushes: a run of a pull request can come from a branch that has the name of the default branch too.
base="$(gh run list --workflow "${WORKFLOW:-ci.yml}" --branch "$DEFAULT_BRANCH" --event push --status success --limit 1 --json headSha --jq '.[0].headSha // empty')" || base=""
if [[ ! "$base" =~ ^[0-9a-f]{40}$ ]] || ! git cat-file -e "$base^{commit}" 2> /dev/null; then
  decide true "There is no commit of $DEFAULT_BRANCH with a run that passed to compare with: everything runs."
fi

# --no-renames: a file that moves out of the code is a change of the code.
changed="$(git -c core.quotePath=false diff --no-renames --name-only "$base" HEAD)" || decide true "The comparison with $base failed: everything runs."
if [ -z "$changed" ]; then decide true "Nothing differs from $base: everything runs."; fi
if [ -n "${NEEDED:-}" ]; then code="$(grep -E "$NEEDED" <<< "$changed" || true)"; else code="$(grep -Ev "$documents" <<< "$changed" || true)"; fi
if [ -n "$code" ]; then
  echo "$(wc -l <<< "$code" | tr -d ' ') files that need a run differ from $base, whose run passed:"
  head -n 20 <<< "$code"
  decide true "Everything runs."
fi
decide false "No file that needs the jobs behind this decision differs from $base, whose run passed."
