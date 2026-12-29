#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Opens the binary presentations that the conformance suites write in a headless LibreOffice, and fails when one does not open (T22.26.03, FR-PPT-404, TR-PPT-003).
#
#   eng/interop/open-in-libreoffice.sh <file or folder>...
#
# In a folder it takes the .ppt, .pps and .pot files; a file that is named may have any format that LibreOffice opens as a presentation.
# The suites write their files when POWERSHARP_POWERPOINT_DECKS names a folder. SOFFICE names the program when it is not on the path.
set -euo pipefail

soffice="${SOFFICE:-}"
if [ -z "$soffice" ]; then
  for candidate in /Applications/LibreOffice.app/Contents/MacOS/soffice "$(command -v soffice || true)" "$(command -v libreoffice || true)" /usr/bin/soffice; do
    if [ -n "$candidate" ] && [ -x "$candidate" ]; then soffice="$candidate"; break; fi
  done
fi

if [ -z "$soffice" ]; then echo "LibreOffice was not found; set SOFFICE." >&2; exit 2; fi

files=()
for item in "$@"; do
  if [ -d "$item" ]; then
    while IFS= read -r -d '' file; do files+=("$file"); done < <(find "$item" -type f \( -name '*.ppt' -o -name '*.pps' -o -name '*.pot' \) -print0 | sort -z)
  else
    files+=("$item")
  fi
done

if [ ${#files[@]} -eq 0 ]; then echo "There is no .ppt, .pps or .pot file to open." >&2; exit 2; fi
echo "${#files[@]} files"
exec python3 "$(dirname "$0")/libreoffice-odf.py" --soffice "$soffice" open "${files[@]}"
