#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Encryption of PPTX files between PowerSharp and the installed LibreOffice, in both directions (T32.15.02, TR-SEC-002):
#
#   eng/interop/office-encryption-both-ways.sh <folder for the files> <command that runs tests/PowerSharp.Conformance and takes --filter>...
#
#   1. PowerSharp encrypts, and LibreOffice opens each file with the password and none with another one.
#   2. LibreOffice encrypts, and PowerSharp opens the file with the password only.
#
# SOFFICE names LibreOffice and PYTHON names Python when they are not on the path. The password is that of the test files and protects nothing.
set -euo pipefail

if [ $# -lt 2 ]; then sed -n '4,12p' "$0" >&2; exit 2; fi
here="$(cd "$(dirname "$0")" && pwd)"
mkdir -p "$1"
folder="$(cd "$1" && pwd)"
shift
password=powersharp
python="${PYTHON:-python3}"
tests='FullyQualifiedName~Conformance.Security.OfficeEncryptionInteropTests'
if [ -z "${SOFFICE:-}" ] && [ -x /Applications/LibreOffice.app/Contents/MacOS/soffice ]; then export SOFFICE=/Applications/LibreOffice.app/Contents/MacOS/soffice; fi

echo "PowerSharp to LibreOffice"
rm -rf "$folder/powersharp" "$folder/libreoffice"
POWERSHARP_ENCRYPTED_OUTPUT="$folder/powersharp" "$@" --filter "$tests.FileOfPowerSharp"
"$python" "$here/libreoffice-odf.py" open --password "$password" "$folder"/powersharp/encrypted/*.pptx
if "$python" "$here/libreoffice-odf.py" open --password other "$folder"/powersharp/encrypted/*.pptx > "$folder/other-password.txt" || grep -q '^ok' "$folder/other-password.txt"; then
  echo "LibreOffice opened a file with a wrong password:" >&2
  cat "$folder/other-password.txt" >&2
  exit 1
fi

echo "LibreOffice to PowerSharp"
mkdir -p "$folder/libreoffice"
"$python" "$here/libreoffice-odf.py" save --as pptx --password "$password" "$folder/powersharp/plain/deck.pptx" "$folder/libreoffice/deck.pptx"
POWERSHARP_LIBREOFFICE_ENCRYPTED="$folder/libreoffice" "$@" --filter "$tests.FilesOfTheInstalledLibreOffice"
