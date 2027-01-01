#!/usr/bin/env bash
# Lists the paths that a written documentation site must have (T02.08.07) and fails when one is missing.
# usage: docs-site-paths.sh <folder of the site>
set -euo pipefail
site="$1"
missing=0
# A release has its version and the same as latest; the main branch has only next.
if [[ -d "$site/next" ]]; then folders=(next); else folders=(latest "$(cd "$site" && ls -d v*/ | sort -V | tail -1 | tr -d /)"); fi
for folder in "${folders[@]}"; do
  for path in index.html llms.txt llms-full.txt licenses.txt api/PowerSharp/Presentation/index.html guides/getting-started/index.html codes/index.html schemas/index.html schemas/deck-operation.schema.json performance/index.html performance/benchmarks/index.html content/search.json files/gallery.pptx files/house.pptx files/mix.pptx files/meeting.pptx files/meeting.html slides/house/0.svg playground/index.html playground/start/flower-0.svg playground/start/paper-0.svg playground/csharp/index.html playground/operations/index.html playground/app/worker.js; do
    if [[ -s "$site/$folder/$path" ]]; then echo "ok      $folder/$path"; else echo "missing $folder/$path"; missing=1; fi
  done
done
for path in index.html 404.html versions.json schemas/agent/operations/setText/*/setText.schema.json; do
  if compgen -G "$site/$path" > /dev/null && [[ -s "$(compgen -G "$site/$path" | head -1)" ]]; then echo "ok      $path"; else echo "missing $path"; missing=1; fi
done
exit "$missing"
