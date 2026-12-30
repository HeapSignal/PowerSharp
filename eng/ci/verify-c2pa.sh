#!/usr/bin/env bash
# Checks the signed files that C2paToolTests writes with the reference tool of C2PA (T40.22.06, TR-ENH-007).
#
#   bash eng/ci/verify-c2pa.sh <folder with the files> <c2patool> [<argument of a prefix>...]
#
# The arguments after the folder are the command, so that it can stand behind another one, for example one that takes the network away:
#   bash eng/ci/verify-c2pa.sh artifacts/c2pa sudo unshare --net c2patool
#
# A file passes when the tool calls it trusted with the test root as its only anchor and names no failure, neither of the file nor of an ingredient.
# Every file is checked, also after one that fails. The exit code is 1 when one fails or is missing. Written for bash 3.2, which macOS has.
set -euo pipefail
if [ $# -lt 2 ]; then
  echo "usage: verify-c2pa.sh <folder> <command>..." >&2
  exit 2
fi

folder="$(cd "$1" && pwd)"
shift
status=0

# check <name> <arguments of the tool>...
check() {
  local name="$1" report state failures
  shift
  if [ ! -s "$folder/$name" ]; then
    echo "error: $name was not written"
    status=1
    return
  fi

  if ! report="$("${tool[@]}" "$folder/$name" "$@" --detailed trust --trust_anchors "$folder/root.pem")"; then
    echo "error: the tool cannot read $name"
    status=1
    return
  fi

  state="$(jq -r '.validation_state // "none"' <<< "$report")"
  failures="$(jq -c '[.validation_results | .. | objects | .failure? // empty | .[]]' <<< "$report")"
  if [ "$state" = Trusted ] && [ "$failures" = '[]' ]; then
    echo "$name is valid and trusted"
  else
    echo "error: $name is $state: $failures"
    status=1
  fi
}

tool=("$@")
for name in signed.png signed-twice.png signed.jpg signed.pdf; do
  check "$name"
done

check beside.svg --external-manifest "$folder/beside.c2pa"
exit "$status"
