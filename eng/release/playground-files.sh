#!/usr/bin/env bash
# Moves the large files of the playground (.NET as WebAssembly, the C# compiler) out of the site into a bucket of Cloudflare R2 (T35.16.09, FR-PLT-079, ADR-0014).
# usage: playground-files.sh <folder with the sites of all versions>
#
# The bucket has next, which is what main has, and a folder for each major version, v1. Nothing else is kept: a new build overwrites the one before. Each folder has two places, a and b, and a build goes
# into the place that the site does not use, because the pages of the build before are on the web until the new ones are deployed, and may be open in a browser after that. So
#   playground/<next or v1>/<a or b>/...     the files
#   playground/<next or v1>/current          the place that the site uses, and the hash of what is in it
# A build that did not change uploads nothing. The address of a file ends with ?v= and a part of its hash, so browsers and Cloudflare can keep it for a year.
# The scripts stay in the site. playground/app/program.json says where the rest is, and has the hash of each file.
# The site is changed only after every upload succeeded and one file could be loaded as a visitor loads it.
#
# needs FILES_URL, the address of the bucket; R2_ACCOUNT_ID, R2_BUCKET, AWS_ACCESS_KEY_ID and AWS_SECRET_ACCESS_KEY; SITE_ORIGIN, the origin of the site.
# Without a key, as in a fork, the files stay in the site.
# What was overwritten or removed also leaves the cache of Cloudflare. That needs CLOUDFLARE_API_TOKEN, a token that may only purge the cache of the zone CLOUDFLARE_ZONE_ID.
set -euo pipefail
site="$1"

if [[ -z "${AWS_ACCESS_KEY_ID:-}" ]]; then
  echo "::notice::The files of the playground stay in the site: there is no key for the bucket."
  exit 0
fi

export AWS_DEFAULT_REGION=auto AWS_REQUEST_CHECKSUM_CALCULATION=when_required AWS_RESPONSE_CHECKSUM_VALIDATION=when_required
s3() { aws --endpoint-url "https://$R2_ACCOUNT_ID.r2.cloudflarestorage.com" "$@"; }
bucket="s3://$R2_BUCKET/playground"
forever='public, max-age=31536000, immutable'

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
changed=()
s3 s3api list-objects-v2 --bucket "$R2_BUCKET" --prefix playground/ --query 'Contents[].[Key]' --output text > "$work/keys"

for app in "$site"/*/playground/app; do
  # A site from before this script loads everything from its own folder.
  [[ -e "$app/program.json" ]] || continue
  name="$(basename "${app%/playground/app}")"
  # The site latest is that of the newest major version, which comes after next in the list.
  if [[ "$name" == latest ]]; then name="v$(jq -r 'map(select(. != "next"))[0]' "$site/versions.json")"; fi
  version="$(cd "$app" && find . -type f ! -name program.json ! -name worker.js -print0 | sort -z | xargs -0 sha256sum | sha256sum | cut -c1-16)"

  place=""
  before=""
  if grep -qxF "playground/$name/current" "$work/keys"; then
    s3 s3 cp "$bucket/$name/current" "$work/current" --only-show-errors
    read -r place before < "$work/current"
  fi

  if [[ "$before" != "$version" ]]; then
    if [[ "$place" == a ]]; then place=b; else place=a; fi
    s3 s3 rm "$bucket/$name/$place/" --recursive --only-show-errors
    s3 s3 cp "$app/_framework" "$bucket/$name/$place/_framework" --recursive --only-show-errors --exclude '*' --include '*.wasm' --content-type application/wasm --cache-control "$forever"
    s3 s3 cp "$app/references.zip" "$bucket/$name/$place/references.zip" --only-show-errors --content-type application/zip --cache-control "$forever"
    changed+=("$name/$place")
    echo "uploaded $name/$place: $(du -scm "$app"/_framework/*.wasm "$app/references.zip" | tail -1 | cut -f1) MB"
  fi

  node -e '
    const { createHash } = require("node:crypto"), { readdirSync, readFileSync, writeFileSync } = require("node:fs");
    const [folder, from, version, target] = process.argv.slice(1);
    const names = [...readdirSync(`${folder}/_framework`).filter((name) => name.endsWith(".wasm")).sort().map((name) => `_framework/${name}`), "references.zip"];
    const integrity = Object.fromEntries(names.map((name) => [name, `sha256-${createHash("sha256").update(readFileSync(`${folder}/${name}`)).digest("base64")}`]));
    writeFileSync(target, JSON.stringify({ from, version, integrity }));
  ' "$app" "$FILES_URL/playground/$name/$place/" "$version" "$work/program.json"

  # As worker.js asks for it.
  hash="$(sha256sum "$app/references.zip" | cut -c1-16)"
  curl --fail --silent --show-error --retry 3 --header "Origin: $SITE_ORIGIN" --dump-header "$work/headers" --output "$work/answer" "$FILES_URL/playground/$name/$place/references.zip?v=$hash"
  cmp "$work/answer" "$app/references.zip"
  if ! grep -qi '^access-control-allow-origin:' "$work/headers"; then echo "::error::$FILES_URL does not let pages of $SITE_ORIGIN read its files (CORS)."; exit 1; fi

  if [[ "$before" != "$version" ]]; then
    printf '%s %s\n' "$place" "$version" > "$work/current"
    s3 s3 cp "$work/current" "$bucket/$name/current" --only-show-errors --content-type text/plain --cache-control no-store
  fi

  cp "$work/program.json" "$app/program.json"
  rm -f "$app"/_framework/*.wasm "$app/references.zip"
  echo "$app loads $name/$place from $FILES_URL"
done

# Only next and the major versions stay. Until 2027-01-01 every build had a folder of its own, with its hash as the name. The pages on the web may use the last of them until this site is deployed, so
# they go with the deployment after it.
if grep -qxF playground/next/current "$work/keys"; then
  while read -r folder; do
    s3 s3 rm "$bucket/$folder/" --recursive --only-show-errors
    changed+=("$folder")
    echo "removed $folder"
  done < <(sed -nE 's#^playground/([^/]+)/.*#\1#p' "$work/keys" | sort -u | grep -vxE 'next|v[0-9]+' || true)
fi

[[ ${#changed[@]} -gt 0 ]] || exit 0
if [[ -z "${CLOUDFLARE_API_TOKEN:-}" || -z "${CLOUDFLARE_ZONE_ID:-}" ]]; then
  echo "::warning::The cache of Cloudflare was not purged: the secret CLOUDFLARE_API_TOKEN or the variable CLOUDFLARE_ZONE_ID is missing."
  exit 0
fi

# At most 100 prefixes in a request. The token is not an argument, which every process could read.
for ((i = 0; i < ${#changed[@]}; i += 100)); do
  part=("${changed[@]:i:100}")
  body="$(printf "\"${FILES_URL#https://}/playground/%s/\"," "${part[@]}")"
  if curl --fail-with-body --silent --show-error --retry 3 --output "$work/purged" --header @- --header 'Content-Type: application/json' --data "{\"prefixes\":[${body%,}]}" \
    "https://api.cloudflare.com/client/v4/zones/$CLOUDFLARE_ZONE_ID/purge_cache" <<< "Authorization: Bearer $CLOUDFLARE_API_TOKEN"; then
    echo "purged from the cache of Cloudflare: ${part[*]}"
  else
    echo "::warning::The cache of Cloudflare was not purged: $(head -c 300 "$work/purged" 2> /dev/null | tr '\n' ' ')"
  fi
done
