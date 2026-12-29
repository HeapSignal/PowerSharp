#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Puts the Developer ID certificate of the release into a keychain of its own, for `powersharp-eng sign macos` (T02.08.03, FR-PLT-073). It takes from the
# environment APPLE_CERTIFICATE (PKCS#12 in Base64), APPLE_CERTIFICATE_PASSWORD, APPLE_NOTARY_KEY (an App Store Connect key, the text of the .p8 file),
# APPLE_NOTARY_KEY_ID and APPLE_NOTARY_ISSUER. Without the first it does nothing, and the files stay unsigned. For the runner of a workflow only: the
# keychain gets the default one, and it goes with the machine.
set -euo pipefail

if [ -z "${APPLE_CERTIFICATE:-}" ]; then
  echo "::notice::There is no Apple certificate. Nothing is imported."
  exit 0
fi

if [ "${CI:-}" != "true" ]; then
  echo "import-apple-certificate.sh changes the default keychain and runs in CI only." >&2
  exit 2
fi

for name in APPLE_CERTIFICATE_PASSWORD APPLE_NOTARY_KEY APPLE_NOTARY_KEY_ID APPLE_NOTARY_ISSUER; do
  if [ -z "${!name:-}" ]; then
    echo "::error::$name is not set, but APPLE_CERTIFICATE is." >&2
    exit 1
  fi
done

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
umask 077
keychain="${RUNNER_TEMP:-$work}/powersharp-release.keychain-db"
password="$(openssl rand -hex 24)"
printf '%s' "$APPLE_CERTIFICATE" | base64 --decode > "$work/certificate.p12"
printf '%s\n' "$APPLE_NOTARY_KEY" > "$work/notary.p8"

security create-keychain -p "$password" "$keychain"
security set-keychain-settings -lut 21600 "$keychain"
security unlock-keychain -p "$password" "$keychain"
security import "$work/certificate.p12" -k "$keychain" -P "$APPLE_CERTIFICATE_PASSWORD" -T /usr/bin/codesign
security set-key-partition-list -S apple-tool:,apple: -s -k "$password" "$keychain" > /dev/null
security list-keychains -d user -s "$keychain" login.keychain-db
security default-keychain -d user -s "$keychain"
xcrun notarytool store-credentials powersharp-notary --key "$work/notary.p8" --key-id "$APPLE_NOTARY_KEY_ID" --issuer "$APPLE_NOTARY_ISSUER" --keychain "$keychain"
echo "The certificate and the profile powersharp-notary are in $keychain."
