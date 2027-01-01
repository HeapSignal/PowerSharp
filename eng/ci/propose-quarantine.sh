#!/usr/bin/env bash
# T36.12.02, FR-TST-461: what the nightly workflow does with the output of `powersharp-flaky quarantine`. One issue for each flaky test, found by its
# label and its title and opened again when somebody closed it too early, and one open pull request that changes tests/quarantine.json. A person merges the
# request and closes the issues.
#
# A repository can forbid workflows to open pull requests (Settings, Actions, General, "Allow GitHub Actions to create and approve pull requests"). Then the
# branch is pushed all the same, and the summary of the job says so and has the address where a person opens the request. That is a choice of the owner and not
# a failure of the night; every other error of gh fails the job.
#
#   propose-quarantine.sh <folder>    issues.json, issues/, pull-request.md and quarantine.json of the command
#
# Environment: GH_TOKEN and GH_REPO for gh, BASE_BRANCH, and GITHUB_SERVER_URL and GITHUB_STEP_SUMMARY as every job has them. The checkout is of BASE_BRANCH. Texts reach gh as arguments and files, never as part of a command.
set -euo pipefail

folder="$1"
branch=quarantine/update
title="E36: Quarantine of flaky tests"

label=$(jq -r '.label' "$folder/issues.json")
if [ "$(jq '.issues | length' "$folder/issues.json")" != "0" ]; then
  gh label create "$label" --color FBCA04 --description "A test that fails now and then (tests/quarantine.json)" --force
  # An open issue comes before a closed one with the same title.
  known=$(gh issue list --label "$label" --state all --limit 1000 --json number,title,state | jq 'sort_by(.state != "OPEN")')
  jq -c '.issues[]' "$folder/issues.json" | while IFS= read -r issue; do
    name=$(jq -r '.title' <<< "$issue")
    body="$folder/$(jq -r '.bodyFile' <<< "$issue")"
    IFS=' ' read -r number state <<< "$(jq -r --arg title "$name" 'map(select(.title == $title)) | first | if . then "\(.number) \(.state)" else "" end' <<< "$known")"
    if [ -z "$number" ]; then
      gh issue create --title "$name" --label "$label" --body-file "$body" < /dev/null
    else
      if [ "$state" != "OPEN" ]; then gh issue reopen "$number" < /dev/null; fi
      gh issue edit "$number" --body-file "$body" < /dev/null
    fi
  done
fi

request=$(gh pr list --head "$branch" --state open --json number --jq '.[0].number // empty')
if [ ! -s "$folder/pull-request.md" ]; then
  if [ -n "$request" ]; then
    gh pr close "$request" --comment "The rules of spec 36 section 6.8 ask for no change any more."
  fi
  echo "tests/quarantine.json stays as it is."
  exit 0
fi

# The night began hours ago, and GitHub refuses the branch when the base branch has got other workflows since. So the branch starts at the base branch of now.
git fetch --quiet --depth=1 origin "refs/heads/$BASE_BRANCH"
newest=$(git rev-parse FETCH_HEAD)
if ! git diff --quiet HEAD "$newest" -- tests/quarantine.json; then
  echo "tests/quarantine.json has changed on $BASE_BRANCH since the night began. The next night looks at it again."
  exit 0
fi
git switch --quiet -C "$branch" "$newest"
cp "$folder/quarantine.json" tests/quarantine.json
git -c user.name="github-actions[bot]" -c user.email="41898282+github-actions[bot]@users.noreply.github.com" commit --quiet -m "$title" -- tests/quarantine.json
# With the token of a workflow GitHub refuses to move a branch when the files in .github/workflows change with it, and since the night before the base branch
# has often changed some. A new branch may have them, because the base branch has that commit. So the old branch goes first, and GitHub closes its request.
if git fetch --quiet --depth=1 origin "refs/heads/$branch" 2> /dev/null && ! git diff --quiet FETCH_HEAD HEAD -- .github/workflows; then
  git push --quiet origin --delete "$branch"
  request=""
fi
# Each night builds the branch anew on the base branch; nobody else writes to it.
git push --quiet --force origin "$branch"
if [ -n "$request" ]; then
  gh pr edit "$request" --body-file "$folder/pull-request.md"
else
  status=0
  answer=$(gh pr create --head "$branch" --base "$BASE_BRANCH" --title "$title" --body-file "$folder/pull-request.md" 2>&1) || status=$?
  printf '%s\n' "$answer"
  if [ "$status" -ne 0 ]; then
    case "$answer" in
      *"not permitted to create or approve pull requests"*) ;;
      *) exit "$status" ;;
    esac
    {
      echo "### The pull request of the quarantine has to be opened by hand"
      echo
      echo "This repository does not let workflows open pull requests. The change of \`tests/quarantine.json\` is on the branch \`$branch\`:"
      echo "[open the pull request](${GITHUB_SERVER_URL:-https://github.com}/$GH_REPO/compare/$BASE_BRANCH...$branch?expand=1)."
      echo
      cat "$folder/pull-request.md"
    } >> "${GITHUB_STEP_SUMMARY:-/dev/stdout}"
    echo "::warning title=Quarantine::Workflows may not open pull requests here. The summary of this job has the address to open it by hand."
  fi
fi
