#!/usr/bin/env bash
# Adds the site of a version to its GitHub release, and the sites of the earlier releases to the folder that is deployed (T35.16.04).
# usage: docs-sites.sh <tag> <folder of the site>
# needs GH_TOKEN and GH_REPO. A folder that is there already is never replaced: the newest release of a minor version wins.
set -euo pipefail
tag="$1"
site="$2"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

own="$(cd "$site" && ls -d v*/ | tr -d /)"
(cd "$site" && zip -qr "$work/docs-site.zip" "$own")
gh release upload "$tag" "$work/docs-site.zip" --clobber

# Newest first, so the last patch of every minor version is the one that stays.
while read -r other; do
  [[ "$other" == "$tag" ]] && continue
  rm -rf "$work/one"
  mkdir "$work/one"
  gh release download "$other" --pattern docs-site.zip --dir "$work/one" 2> /dev/null || continue
  unzip -q "$work/one/docs-site.zip" -d "$work/one"
  for folder in "$work"/one/v*/; do
    name="$(basename "$folder")"
    if [[ ! -e "$site/$name" ]]; then mv "$folder" "$site/$name"; echo "added $name from $other"; fi
  done
done < <(gh release list --limit 200 --json tagName --jq '.[].tagName' | sort -rV)

(cd "$site" && ls -d v*/ | tr -d /v | sort -rV | jq -Rnc '[inputs]') > "$site/versions.json.new"
mv "$site/versions.json.new" "$site/versions.json"
cat "$site/versions.json"
