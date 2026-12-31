#!/usr/bin/env bash
# Starts the failed jobs of a finished run again when GitHub had no runner for one of them (docs/dev/ci.md, "Jobs without a runner").
#
#   RUN_ID=<id> RUN_ATTEMPT=<number> WORKFLOW_ID=<id> [RUN_EVENT=push] bash eng/ci/retry-lost-jobs.sh
#
# GitHub cancels a job that gets no runner within about 50 minutes. Such a job has no runner and no step, and an annotation says that it "was not
# acquired by Runner". A job that a person cancelled while it waited looks the same but has no such annotation, so it is left alone. GitHub can only
# start all failed jobs of a run at once, with the jobs that need them. After MAX_ATTEMPTS attempts a run stays as it is.
# So does a run that has a newer one of its workflow on main that began in the same way (RUN_EVENT: push, schedule or workflow_dispatch): only one run of a
# workflow works at a time there, so the newer one would wait for it.
#
# Environment: GH_TOKEN may read the run and its checks and write actions; GITHUB_REPOSITORY. Every text of the API is only compared, never run.
set -euo pipefail
max="${MAX_ATTEMPTS:-5}"
event="${RUN_EVENT:-push}"
if [[ ! "${RUN_ID:-}" =~ ^[0-9]+$ || ! "${RUN_ATTEMPT:-}" =~ ^[0-9]+$ || ! "${WORKFLOW_ID:-}" =~ ^[0-9]+$ || ! "$event" =~ ^(push|schedule|workflow_dispatch)$ ]]; then
  echo "usage: RUN_ID=<id> RUN_ATTEMPT=<number> WORKFLOW_ID=<id> [RUN_EVENT=push|schedule|workflow_dispatch] retry-lost-jobs.sh" >&2
  exit 2
fi
if [ "$RUN_ATTEMPT" -ge "$max" ]; then
  echo "Attempt $RUN_ATTEMPT of $max: the run stays as it is."
  exit 0
fi

newest="$(gh api "repos/$GITHUB_REPOSITORY/actions/workflows/$WORKFLOW_ID/runs?branch=main&event=$event&per_page=1" --jq '.workflow_runs[0].id')"
if [ "$newest" != "$RUN_ID" ]; then
  echo "Run $newest is newer: the run stays as it is."
  exit 0
fi

waiting="$(gh api --paginate "repos/$GITHUB_REPOSITORY/actions/runs/$RUN_ID/attempts/$RUN_ATTEMPT/jobs?per_page=100" \
  --jq '.jobs[] | select(.conclusion == "cancelled" and (.runner_id // 0) == 0 and (.steps | length) == 0) | .id')"
lost=0
for id in $waiting; do
  if [ "$(gh api "repos/$GITHUB_REPOSITORY/check-runs/$id/annotations?per_page=50" --jq 'any(.[]; .message | contains("was not acquired by Runner"))')" = "true" ]; then
    lost=$((lost + 1))
  fi
done
if [ "$lost" -eq 0 ]; then
  echo "No job was lost for want of a runner."
  exit 0
fi
echo "$lost jobs had no runner: starting the failed jobs of run $RUN_ID again, attempt $((RUN_ATTEMPT + 1)) of $max."
gh api --method POST "repos/$GITHUB_REPOSITORY/actions/runs/$RUN_ID/rerun-failed-jobs" --silent
