#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# T26.14.05, TR-NAT-006: shows that a green run of Miri means something. It puts a test with a read of one byte past the last row of a surface beside the others, runs it as `cargo xtask test --miri`
# runs them, and passes only when Miri refuses that read. The file is removed at the end. Miri has to be the toolchain in RUSTUP_TOOLCHAIN.
set -euo pipefail

cd "$(dirname "$0")/../../native"
planted=crates/ps-raster/tests/planted_read.rs
log="$(mktemp)"
trap 'rm -f "$planted" "$log"' EXIT

cat > "$planted" <<'RUST'
use ps_raster::surface::SurfaceMut;

#[test]
fn one_byte_past_the_last_row() {
    let mut pixels = vec![0_u8; 128];
    let surface = unsafe { SurfaceMut::from_raw_parts(pixels.as_mut_ptr(), 16, 2, 64) }.expect("a surface");
    let row = surface.row(1).expect("the last row");
    std::hint::black_box(unsafe { *row.as_ptr().add(row.len()) });
}
RUST

if MIRIFLAGS=-Zmiri-strict-provenance cargo miri test --locked -p ps-raster --test planted_read > "$log" 2>&1; then
  echo "::error::Miri let a read past the last row of a surface pass."
  exit 1
fi
if ! grep -m 1 'Undefined Behavior' "$log"; then
  cat "$log"
  echo "::error::The planted read was not what failed."
  exit 1
fi
echo "Miri refused the planted read."
