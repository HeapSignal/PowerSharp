#!/usr/bin/env bash
# Puts the sites of all releases beside the site of the main branch, in the folder that is deployed (T35.16.04).
# usage: docs-sites.sh <folder of the site>
# needs GH_TOKEN and GH_REPO. The site of the main branch is the folder next. The newest release of a minor version gives the folder v<major.minor>,
# and the newest of these is also latest, to which the first page leads. Pre-releases count only as long as there is no other release.
set -euo pipefail
site="$1"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# Newest first, so the last patch of every minor version is the one that stays.
while read -r tag; do
  rm -rf "$work/one"
  mkdir "$work/one"
  gh release download "$tag" --pattern docs-site.zip --dir "$work/one" 2> /dev/null || continue
  unzip -q "$work/one/docs-site.zip" -d "$work/one"
  for folder in "$work"/one/v*/; do
    name="$(basename "$folder")"
    if [[ ! -e "$site/$name" ]]; then mv "$folder" "$site/$name"; echo "added $name from $tag"; fi
  done
done < <(gh release list --exclude-drafts --limit 200 --json tagName,isPrerelease \
  --jq '(map(select(.isPrerelease | not))) as $stable | (if ($stable | length) > 0 then $stable else . end) | .[].tagName' | sort -rV)

versions="$(cd "$site" && find . -maxdepth 1 -type d -name 'v*' | sed 's#^./v##' | sort -rV)"
if [[ -n "$versions" ]]; then
  cp -R "$site/v$(head -1 <<< "$versions")" "$site/latest"
  sed 's#next/index.html#latest/index.html#g' "$site/index.html" > "$work/index.html"
  cp "$work/index.html" "$site/index.html"
fi

printf 'next\n%s' "$versions" | jq -Rnc '[inputs | select(. != "")]' > "$site/versions.json"
cat "$site/versions.json"
