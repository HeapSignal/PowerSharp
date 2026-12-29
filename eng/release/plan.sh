#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Decides what a run of release.yml does (T02.08.01) and writes tag=, publish= and attest= to GITHUB_OUTPUT. From the environment: RELEASE_TAG, DRY_RUN, ATTEST,
# FAIL_VALIDATION, GITHUB_REF.
#
# A run publishes unless DRY_RUN is true. It then has to be of the tag, so that the files are those of the tagged commit; an owner decision that is open stops it
# (powersharp-eng release-gate); and the test input FAIL_VALIDATION is refused. A dry run says what a real one would refuse and goes on.
set -euo pipefail
: "${RELEASE_TAG:?the release tag}" "${GITHUB_OUTPUT:?}"
eng="tools/PowerSharp.Eng/bin/Release/net10.0/powersharp-eng.dll"
publish=true
if [ "${DRY_RUN:-}" = "true" ]; then publish=false; fi

if ! gate="$(dotnet "$eng" release-gate)"; then
  if $publish; then
    echo "$gate"
    exit 1
  fi
  echo "::notice::A real run would stop here: $(sed -n 's/^::error:://p' <<< "$gate" | paste -s -d ' ' -)"
fi

if $publish; then
  if [ "${GITHUB_REF:-}" != "refs/tags/$RELEASE_TAG" ]; then
    echo "::error::This run is of ${GITHUB_REF:-no ref} and not of the tag $RELEASE_TAG. Start the workflow from the tag to publish it."
    exit 1
  fi
  if [ "${FAIL_VALIDATION:-}" = "true" ]; then
    echo "::error::fail-validation is for a dry run."
    exit 1
  fi
elif [ "${GITHUB_REF:-}" != "refs/tags/$RELEASE_TAG" ]; then
  echo "::notice::The files are those of ${GITHUB_REF:-this commit}, with the version of $RELEASE_TAG."
fi

attest="${ATTEST:-false}"
if $publish; then attest=true; fi
{
  echo "tag=$RELEASE_TAG"
  echo "publish=$publish"
  echo "attest=$attest"
} | tee -a "$GITHUB_OUTPUT"
if ! $publish; then echo "- Dry run: nothing is published or signed" >> "${GITHUB_STEP_SUMMARY:-/dev/null}"; fi
