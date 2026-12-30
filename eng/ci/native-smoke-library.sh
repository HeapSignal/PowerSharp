#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
#   bash eng/ci/native-smoke-library.sh <folder> <rid>...
#
# Builds the native core for the smoke host of a mobile system or of the browser (T26.17.05): <folder>/<rid>/native/<library>, as the package PowerSharp.Rendering.Native
# has it. The host takes it with -p:SmokeNativeRuntimes=<folder> (tests/PowerSharp.Smoke.Scenarios.NoServer/SmokeHost.props) and then runs the step "native-render" too.
# Written for bash 3.2, which macOS has.
set -euo pipefail

folder="${1:?a folder}"
shift
mkdir -p "$folder"
folder="$(cd "$folder" && pwd)"
cd "$(dirname "$0")/../../native"

channel="$(sed -n 's/^channel *= *"\(.*\)"/\1/p' rust-toolchain.toml)"
test -n "$channel"
export RUSTUP_TOOLCHAIN="$channel"
rustup toolchain install "$channel" --profile minimal --no-self-update --component llvm-tools

for rid in "$@"; do
  triple="$(sed -n "s/.*new(\"$rid\", \"\([^\"]*\)\".*/\1/p" ../tools/PowerSharp.Eng/Native/NativeRids.cs)"
  if [ -z "$triple" ]; then
    echo "The table of the RIDs has no $rid." >&2
    exit 1
  fi
  rustup target add "$triple"
  case "$rid" in
    android-*)
      ndk="$(sed -n 's/^  ANDROID_NDK_VERSION: "\(.*\)"/\1/p' ../.github/workflows/native.yml)"
      if [ ! -d "$ANDROID_HOME/ndk/$ndk" ]; then "$ANDROID_HOME/cmdline-tools/latest/bin/sdkmanager" --install "ndk;$ndk"; fi
      export ANDROID_NDK_HOME="$ANDROID_HOME/ndk/$ndk"
      ;;
  esac
  cargo xtask build --rid "$rid" --out "$folder/.build"
  mkdir -p "$folder/$rid/native"
  find "$folder/.build/$rid" -maxdepth 1 -type f \( -name '*.a' -o -name '*.so' \) -exec cp {} "$folder/$rid/native/" \;
  ls -l "$folder/$rid/native"
done
