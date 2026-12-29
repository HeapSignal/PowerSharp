#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Trusted publishing (T02.08.06, FR-PLT-077): exchanges the identity token of the CI host for a key of nuget.org that is valid for an hour, and writes
# NUGET_API_KEY for the steps after it. nuget.org needs a policy for this repository, the workflow release.yml and the environment `release`.
#
# From the environment: NUGET_USER, the name of the account that owns the policy; ACTIONS_ID_TOKEN_REQUEST_URL and ACTIONS_ID_TOKEN_REQUEST_TOKEN,
# which a job with `id-token: write` has; and NUGET_API_KEY_FALLBACK, a key limited to new versions of PowerSharp.*, for a repository without a policy.
set -euo pipefail

write_key() {
  echo "::add-mask::$1"
  echo "NUGET_API_KEY=$1" >> "$GITHUB_ENV"
}

if [ -z "${NUGET_USER:-}" ]; then
  if [ -z "${NUGET_API_KEY_FALLBACK:-}" ]; then
    echo "::error::Neither the variable NUGET_USER (trusted publishing) nor the secret NUGET_API_KEY is set." >&2
    exit 1
  fi
  echo "::notice::NUGET_USER is not set: the key of the secret is used instead of a short-lived one."
  write_key "$NUGET_API_KEY_FALLBACK"
  exit 0
fi

# The tokens go through a file of settings and not through the command line, which other processes can read.
identity="$(printf 'header = "Authorization: Bearer %s"\n' "$ACTIONS_ID_TOKEN_REQUEST_TOKEN" \
  | curl -fsS --retry 3 --config - "$ACTIONS_ID_TOKEN_REQUEST_URL&audience=https%3A%2F%2Fwww.nuget.org" | jq -er .value)"
echo "::add-mask::$identity"
answer="$(printf 'header = "Authorization: Bearer %s"\n' "$identity" \
  | curl -fsS --config - --header 'Content-Type: application/json' \
    --data "$(jq -cn --arg user "$NUGET_USER" '{username: $user, tokenType: "ApiKey"}')" "${NUGET_TOKEN_SERVICE:-https://www.nuget.org/api/v2/token}")"
key="$(jq -er .apiKey <<< "$answer")"
write_key "$key"
echo "nuget.org gave a key for $NUGET_USER."
