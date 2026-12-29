#!/usr/bin/env bash
# Runs the PDF samples that show a conformance and validates their files with veraPDF (T27.26.02, IR-PDF-001).
#
#   bash eng/ci/validate-pdf-samples.sh <veraPDF command> <folder for the files>
#
# Every file is checked, also after one that does not conform. The exit code is 1 when one does not conform, or was not written.
# Written for bash 3.2, which macOS has.
set -euo pipefail
if [ $# -ne 2 ]; then
  echo "usage: validate-pdf-samples.sh <veraPDF command> <folder>" >&2
  exit 2
fi

verapdf="$1"
mkdir -p "$2"
folder="$(cd "$2" && pwd)"
rm -f "$folder"/*.pdf
dotnet run --project samples/PdfExport/Archival -c Release -- "$folder"
dotnet run --project samples/PdfExport/Accessible -c Release -- "$folder"
dotnet run --project samples/Compliance/ArchivalPdf -c Release -- "$folder/pdfa-2a.pdf"

status=0
for item in pdfa-2a:2a pdfa-2b:2b pdfa-4:4 pdfua-1:ua1 pdfua-2:ua2; do
  file="$folder/${item%%:*}.pdf"
  profile="${item##*:}"
  if [ ! -s "$file" ]; then
    echo "error: the samples did not write ${item%%:*}.pdf"
    status=1
  elif report="$("$verapdf" --format text --verbose --flavour "$profile" "$file")"; then
    echo "${item%%:*}.pdf conforms to $profile"
  else
    echo "error: ${item%%:*}.pdf does not conform to $profile"
    printf '%s\n' "$report"
    status=1
  fi
done
exit "$status"
