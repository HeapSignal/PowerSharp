#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# The two NativeAOT programs of a release for one runtime identifier (T02.08.04, T34.14.01): powersharp-mcp and powersharp.
#
#   bash eng/release/binaries.sh <rid> <version> <folder for the archives> [windows|macos]
#
# publishes both with eng/McpBinaries.targets, starts each (the MCP smoke client of T02.04.07; `powersharp --version` and `inspect`), and writes
# <program>-<version>-<rid>.zip or .tar.gz with its .spdx.json and .cdx.json. The last argument signs the programs before their SBOMs are made, if there is a
# certificate (powersharp-eng sign). The computer has to be able to run a program of the RID.
set -euo pipefail
if [ $# -lt 3 ]; then
  echo "usage: binaries.sh <rid> <version> <folder for the archives> [windows|macos]" >&2
  exit 2
fi

rid="$1"
version="$2"
out="$3"
sign="${4:-}"
eng="$PWD/tools/PowerSharp.Eng/bin/Release/net10.0/powersharp-eng.dll"
extension=""
case "$rid" in win-*) extension=".exe" ;; esac

dotnet build tools/PowerSharp.Eng -c Release
properties=(-p:Configuration=Release "-p:McpRuntimeIdentifier=$rid")
if [ -n "$sign" ]; then
  if command -v cygpath > /dev/null; then eng="$(cygpath -m "$eng")"; fi
  properties+=("-p:ToolBinarySignCommand=dotnet $eng sign $sign")
fi

publish() { # <project> <folder below artifacts> <program>
  bash eng/ci/annotate.sh dotnet msbuild "$1" -t:PublishMcpBinary "${properties[@]}"
  program="artifacts/$2/$rid/$3$extension"
}

archive() { # <folder below artifacts> <program>
  local drop="artifacts/release-drop/$2-$rid"
  rm -rf "$drop"
  mkdir -p "$drop"
  cp "artifacts/$1/$rid/$2$extension" "artifacts/$1/$rid/LICENSE" "artifacts/$1/$rid/THIRD-PARTY-NOTICES.md" "$drop/"
  cp -R "artifacts/$1/$rid/licenses" "$drop/"
  dotnet "$eng" release-archive "$drop" --name "$2" --version "$version" --rid "$rid" --out "$out" --sbom "artifacts/$1/$rid/$2.spdx.json"
}

publish src/PowerSharp.Mcp.Tool mcp-binaries powersharp-mcp
dotnet run --project tests/PowerSharp.Mcp.Smoke -c Release -- --binary "$program" | tee artifacts/mcp-smoke.log
grep -qx 'SMOKE DONE PASS' <(tr -d '\r' < artifacts/mcp-smoke.log)
archive mcp-binaries powersharp-mcp

publish src/PowerSharp.Cli cli-binaries powersharp
written="$("$program" --version | tr -d '\r')"
echo "powersharp --version: $written"
case "$written" in
  *"$version"*) ;;
  *) echo "::error::powersharp says '$written' and not $version."; exit 1 ;;
esac
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
cat > "$work/deck.fodp" <<'DECK'
<?xml version="1.0" encoding="UTF-8"?>
<office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0" xmlns:draw="urn:oasis:names:tc:opendocument:xmlns:drawing:1.0"
  xmlns:svg="urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0" xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"
  office:version="1.4" office:mimetype="application/vnd.oasis.opendocument.presentation">
  <office:body><office:presentation><draw:page draw:name="One">
    <draw:frame svg:x="2cm" svg:y="2cm" svg:width="10cm" svg:height="2cm"><draw:text-box><text:p>Release check</text:p></draw:text-box></draw:frame>
  </draw:page></office:presentation></office:body>
</office:document>
DECK
# `inspect` does not read OpenDocument files yet, so it gets the deck as PPTX.
"$program" convert "$work/deck.fodp" -o "$work/deck.pptx"
"$program" inspect "$work/deck.pptx" --text | tee "$work/inspect.txt"
grep -q 'Release check' "$work/inspect.txt"
"$program" convert "$work/deck.pptx" -o "$work/deck.pdf"
archive cli-binaries powersharp
