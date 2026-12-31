#!/usr/bin/env bash
# Moves the large files of the playground (.NET as WebAssembly, the C# compiler) out of the site into a bucket of Cloudflare R2 (T35.16.09, FR-PLT-079, ADR-0014).
# usage: playground-files.sh <folder with the sites of all versions> [--local <folder>]
#
# Every version of the site gets a folder in the bucket whose name comes from the content: playground/<hash>/. It never changes, so browsers and Cloudflare keep it for a year, and a site that did not
# change uploads nothing. The scripts stay in the site. playground/app/program.json says where the rest is, and has the hash of each file.
# The site is changed only after every upload succeeded and one file could be loaded as a visitor loads it.
#
# needs FILES_URL, the address of the bucket; R2_ACCOUNT_ID, R2_BUCKET, AWS_ACCESS_KEY_ID and AWS_SECRET_ACCESS_KEY; SITE_ORIGIN, the origin of the site.
# Without a key, as in a fork, the files stay in the site. --local puts the files into a folder instead of the bucket, for a test.
set -euo pipefail
site="$1"
local_folder=""
if [[ "${2:-}" == --local ]]; then local_folder="$3"; fi
days_to_keep=30

if [[ -z "$local_folder" && -z "${AWS_ACCESS_KEY_ID:-}" ]]; then
  echo "::notice::The files of the playground stay in the site: there is no key for the bucket."
  exit 0
fi

export AWS_DEFAULT_REGION=auto AWS_REQUEST_CHECKSUM_CALCULATION=when_required AWS_RESPONSE_CHECKSUM_VALIDATION=when_required
s3() { aws --endpoint-url "https://$R2_ACCOUNT_ID.r2.cloudflarestorage.com" "$@"; }

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
used=()
for app in "$site"/*/playground/app; do
  # A site from before this script loads everything from its own folder.
  [[ -e "$app/program.json" ]] || continue
  version="$(cd "$app" && find . -type f ! -name program.json ! -name worker.js -print0 | sort -z | xargs -0 sha256sum | sha256sum | cut -c1-16)"
  files="$work/$version"
  if [[ ! -d "$files" ]]; then
    mkdir -p "$files/_framework"
    cp "$app"/_framework/*.wasm "$files/_framework/"
    cp "$app/references.zip" "$files/"
    if [[ -n "$local_folder" ]]; then
      mkdir -p "$local_folder/playground"
      cp -R "$files" "$local_folder/playground/$version"
    else
      # The mark is written last, so a folder with it is complete.
      if ! s3 s3api head-object --bucket "$R2_BUCKET" --key "playground/$version/complete" > /dev/null 2>&1; then
        s3 s3 cp "$files" "s3://$R2_BUCKET/playground/$version" --recursive --only-show-errors --exclude '*' --include '*.wasm' --content-type application/wasm --cache-control 'public, max-age=31536000, immutable'
        s3 s3 cp "$files/references.zip" "s3://$R2_BUCKET/playground/$version/references.zip" --only-show-errors --content-type application/zip --cache-control 'public, max-age=31536000, immutable'
        echo "uploaded $version: $(du -sm "$files" | cut -f1) MB"
      fi
      # Written again by every deployment: its date says when the folder was last in use.
      printf 'complete\n' > "$work/complete"
      s3 s3 cp "$work/complete" "s3://$R2_BUCKET/playground/$version/complete" --only-show-errors --content-type text/plain
      curl --fail --silent --show-error --retry 3 --header "Origin: $SITE_ORIGIN" --dump-header "$work/headers" --output "$work/answer" "$FILES_URL/playground/$version/references.zip"
      cmp "$work/answer" "$files/references.zip"
      if ! grep -qi '^access-control-allow-origin:' "$work/headers"; then echo "::error::$FILES_URL does not let pages of $SITE_ORIGIN read its files (CORS)."; exit 1; fi
    fi
    used+=("$version")
  fi
  node -e '
    const { createHash } = require("node:crypto"), { readdirSync, readFileSync, writeFileSync } = require("node:fs");
    const [folder, url, version, target] = process.argv.slice(1);
    const names = [...readdirSync(`${folder}/_framework`).sort().map((name) => `_framework/${name}`), "references.zip"];
    const integrity = Object.fromEntries(names.map((name) => [name, `sha256-${createHash("sha256").update(readFileSync(`${folder}/${name}`)).digest("base64")}`]));
    writeFileSync(target, JSON.stringify({ from: `${url}/playground/${version}/`, version, integrity }));
  ' "$files" "$FILES_URL" "$version" "$work/program.json"
  cp "$work/program.json" "$app/program.json"
  rm -f "$app"/_framework/*.wasm "$app/references.zip"
  echo "$app loads $version from $FILES_URL"
done
[[ -z "$local_folder" && ${#used[@]} -gt 0 ]] || exit 0

# A page that somebody has open still asks for the folder of its version. So a folder goes only when no site has used it for a while.
limit="$(date -u -d "$days_to_keep days ago" +%s)"
while read -r key modified; do
  [[ "$key" =~ ^playground/([0-9a-f]{16})/complete$ ]] || continue
  version="${BASH_REMATCH[1]}"
  if [[ " ${used[*]} " == *" $version "* || "$(date -u -d "$modified" +%s)" -ge "$limit" ]]; then continue; fi
  s3 s3 rm "s3://$R2_BUCKET/playground/$version/" --recursive --only-show-errors
  echo "removed $version, which no site used for $days_to_keep days"
done < <(s3 s3api list-objects-v2 --bucket "$R2_BUCKET" --prefix playground/ --query 'Contents[].[Key,LastModified]' --output text)
