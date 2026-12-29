#!/usr/bin/env bash
# Lists the paths that a written documentation site must have (T02.08.07) and fails when one is missing.
# usage: docs-site-paths.sh <folder of the site>
set -euo pipefail
site="$1"
missing=0
for folder in latest "$(cd "$site" && ls -d v*/ | sort -V | tail -1 | tr -d /)"; do
  for path in index.html 404.html llms.txt llms-full.txt api/PowerSharp/Presentation.html guides/getting-started.html codes/index.html schemas/deck-operation.schema.json assets/search.json; do
    if [[ -s "$site/$folder/$path" ]]; then echo "ok      $folder/$path"; else echo "missing $folder/$path"; missing=1; fi
  done
done
for path in index.html 404.html versions.json; do
  if [[ -s "$site/$path" ]]; then echo "ok      $path"; else echo "missing $path"; missing=1; fi
done
exit "$missing"
