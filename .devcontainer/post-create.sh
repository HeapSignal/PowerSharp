#!/usr/bin/env bash
# Runs once after the dev container is created (postCreateCommand in devcontainer.json).
set -euo pipefail

cd "$(dirname "$0")/.."

export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$PATH"

# 1. The SDK that global.json pins, and the .NET 10 SDK, whose runtimes and reference packs the tests and tools use: the two of the `ci` workflow. The base image has .NET 10 in another folder,
#    where the pinned SDK does not look; both go into $DOTNET_ROOT, so that the pin is honoured and every step uses the same SDK as CI.
sdk_version="$(grep -o '"version": *"[^"]*"' global.json | head -n 1 | sed 's/.*"\([^"]*\)"$/\1/')"
if [ -z "$sdk_version" ]; then
  echo "post-create: no SDK version in global.json" >&2
  exit 1
fi
installer="$(mktemp)"
curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$installer"
if [ ! -x "$DOTNET_ROOT/dotnet" ] || ! "$DOTNET_ROOT/dotnet" --list-sdks | grep -q "^${sdk_version} "; then
  bash "$installer" --version "$sdk_version" --install-dir "$DOTNET_ROOT"
fi
if ! "$DOTNET_ROOT/dotnet" --list-sdks | grep -q '^10\.0\.'; then
  bash "$installer" --channel 10.0 --install-dir "$DOTNET_ROOT"
fi
rm -f "$installer"

# 2. The Rust toolchain that native/rust-toolchain.toml pins (spec 02 section 6). rustup itself brings none.
if ! command -v rustup >/dev/null 2>&1; then
  curl --proto '=https' --tlsv1.2 -sSf https://sh.rustup.rs | sh -s -- -y --profile minimal --default-toolchain none
fi
# shellcheck disable=SC1091
. "$HOME/.cargo/env"
(cd native && rustup toolchain install && cargo --version)

# 3. The programs and fonts that the `ci` workflow installs on Linux: without a font a page has no text, and tests of exports fail.
#    The image has Python without most of its library, which a test of ZIP files calls.
sudo apt-get update
sudo apt-get install -y --no-install-recommends qpdf poppler-utils fonts-liberation python3

# 4. Restore through the same entry point as CI.
dotnet run tools/Build/Build.cs -- restore
