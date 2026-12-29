#!/usr/bin/env bash
# Checks that the packed .NET tools do what the built ones do (T35.08.05). The libraries in a tool package went through the linker (eng/ToolPackage.props), which can
# take out something that only a run misses, and "--version" (powersharp-eng verify-tools) reaches none of it.
#
#   bash eng/ci/check-tool-packages.sh <folder of the packages> <work folder>
#
# powersharp: the same exit codes, messages and files as the program of src/PowerSharp.Cli over generated decks of three formats. powersharp-mcp: the smoke client of
# tests/PowerSharp.Mcp.Smoke. Needs the Release build. Ends with 1 when something differs.
# Written for bash 3.2, which macOS has.
set -u
if [ $# -ne 2 ]; then
  echo "usage: check-tool-packages.sh <package folder> <work folder>" >&2
  exit 2
fi
root="$(cd "$(dirname "$0")/../.." && pwd)"
packages="$(cd "$1" && pwd)"
rm -rf "$2"
mkdir -p "$2/cli" "$2/mcp" "$2/built" "$2/packed"
work="$(cd "$2" && pwd)"
export SOURCE_DATE_EPOCH=1700000000 DOTNET_NOLOGO=1

unzip -q "$packages"/PowerSharp.Cli.[0-9]*.nupkg -d "$work/cli" || exit 1
unzip -q "$packages"/PowerSharp.Mcp.Tool.[0-9]*.nupkg -d "$work/mcp" || exit 1
dotnet run --project "$root/tools/PowerSharp.CorpusGen" -c Release -- --size S --format pptx,ppt,odp --out "$work/decks" || exit 1

# Every command that reads or writes a presentation, over the decks: $1 is the folder of the results, $2 the program. Paths are relative, so both write the same messages.
run() {
  cd "$work/$1" || exit 1
  powersharp() {
    local name="$1"
    shift
    dotnet "$program" "$@" > "$name.txt" 2>&1
    echo "$name $?" >> exit-codes.txt
  }
  local program="$2" deck name target command
  for deck in ../decks/*.*; do
    name="$(basename "$deck")"
    for target in pdf svg; do
      powersharp "$name-to-$target" convert "$deck" --to "$target" --output "$name.$target"
    done
    for command in describe lint validate inspect scan; do
      powersharp "$name-$command" "$command" "$deck" --json
    done
  done
  deck="$(ls ../decks/*.pptx | head -n 1)"
  for target in xps html png jpeg tiff gif ppt odp md; do
    powersharp "to-$target" convert "$deck" --to "$target" --output "deck.$target"
  done
  powersharp merge merge "$deck" "$deck" -o merged.pptx
  powersharp compress compress "$deck" -o compressed.pptx
  powersharp diff diff "$deck" merged.pptx
  powersharp code-export code export "$deck" code
  powersharp code-import code import code from-code.pptx
}
(run built "$root/src/PowerSharp.Cli/bin/Release/net10.0/PowerSharp.Cli.dll")
(run packed "$work/cli/tools/net10.0/any/PowerSharp.Cli.dll")

result=0
if diff -r "$work/built" "$work/packed" > "$work/differences.txt"; then
  echo "powersharp: $(find "$work/built" -type f | wc -l | tr -d ' ') files are the same, exit codes $(awk '{ print $2 }' "$work/built/exit-codes.txt" | sort | uniq -c | awk '{ printf "%s%s times %s", s, $1, $2; s = ", " }')"
else
  echo "powersharp: error: the packed tool does not do what the built one does"
  head -n 20 "$work/differences.txt" | cut -c1-300
  result=1
fi

printf '#!/usr/bin/env bash\nexec dotnet "%s" "$@"\n' "$work/mcp/tools/net10.0/any/PowerSharp.Mcp.Tool.dll" > "$work/powersharp-mcp"
chmod +x "$work/powersharp-mcp"
if ! dotnet run --project "$root/tests/PowerSharp.Mcp.Smoke" -c Release -- --binary "$work/powersharp-mcp"; then
  echo "powersharp-mcp: error: the packed server failed its smoke test"
  result=1
fi
exit "$result"
