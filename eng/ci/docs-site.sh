#!/usr/bin/env bash
# Writes the documentation site (T02.08.07): the program of the playground, the content, the pages of the Angular app, and both together with the checks.
# usage: docs-site.sh <folder of the site> [version]
# The packages of apps/docs have to be installed (npm ci --ignore-scripts). The version is <major.minor>, or next for the main branch.
set -euo pipefail
cd "$(dirname "$0")/../.."
site="$1"
version="${2:-next}"
if [[ "$version" == next ]]; then folder=next; else folder="v$version"; fi
# The results of a release on the reference computer, for the pages about speed. They are published with the site and not committed.
if [[ "$version" != next && -s artifacts/perf/results.json ]]; then
  dotnet run --project tools/PowerSharp.Bench -c Release -- publish-run artifacts/perf/results.json --branch main
fi
dotnet publish tools/DocsPlayground -c Release -o artifacts/docs-playground
dotnet run --project tools/DocsSite -c Release -- content . "$site" "$version"
DOCS_CONTENT="$(cd "$site/$folder/content" && pwd)"
export DOCS_CONTENT NG_CLI_ANALYTICS=false
npm run --prefix apps/docs build
dotnet run --project tools/DocsSite -c Release --no-build -- finish . "$site" "$version"
