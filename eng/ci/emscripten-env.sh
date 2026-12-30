#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
#   bash eng/ci/emscripten-env.sh <folder>
#
# Makes the Emscripten of the .NET workload ready for `cargo xtask test --rid browser-wasm` (T26.12.05, T26.11.07). An app links the library with
# this Emscripten, and its version comes with the pinned SDK (global.json), so nothing else has to be downloaded. Install the workload first:
#
#   dotnet workload install wasm-tools-net10 --skip-manifest-update
#
# <folder> receives the libraries of the system, which Emscripten builds from the sources in the workload. Prints the variables as NAME=value, for
# $GITHUB_ENV, and at last PATH=<folder of emcc>:<path>.
# Written for bash 3.2, which macOS has.
set -euo pipefail

cache="${1:?the folder for the libraries of the system}"
mkdir -p "$cache"
cache="$(cd "$cache" && pwd)"
sdk="$(dotnet --list-sdks | sed -n 's/.*\[\(.*\)\]$/\1/p' | head -n 1)"
packs="$(dirname "$sdk")/packs"

# The folder `tools` of a pack of the workload, or nothing.
pack() {
  find "$packs" -maxdepth 3 -type d -path "*/Microsoft.NET.Runtime.Emscripten.*.$1.*/tools" | sort | tail -n 1
}

tools="$(pack Sdk)"
node="$(pack Node)"
python="$(pack Python)"
libraries="$(pack Cache)"
if [ -z "$tools" ] || [ -z "$node" ]; then
  echo "There is no Emscripten in $packs. Run: dotnet workload install wasm-tools-net10 --skip-manifest-update" >&2
  exit 1
fi

# The pack cannot be written to, and Emscripten adds what it builds.
if [ -n "$libraries" ] && [ ! -d "$cache/sysroot" ]; then
  cp -R "$libraries/emscripten/cache/." "$cache/"
  chmod -R u+w "$cache"
fi

echo "DOTNET_EMSCRIPTEN_LLVM_ROOT=$tools/bin"
echo "DOTNET_EMSCRIPTEN_BINARYEN_ROOT=$tools"
echo "DOTNET_EMSCRIPTEN_NODE_JS=$node/bin/node"
# Linux has no such pack, and Emscripten takes the python3 of the system.
if [ -n "$python" ]; then echo "EMSDK_PYTHON=$python/bin/python3"; fi
echo "EM_CACHE=$cache"
# Empty means "not frozen" to the configuration of the pack.
echo "FROZEN_CACHE="
echo "PATH=$tools/emscripten:$PATH"
