# AVX-512 kernels: evaluation

Whether the native core should use its kernels for AVX-512 by itself (T26.11.06, FR-NAT-150, FR-NAT-151, [spec 26 section 13](../spec/26-native-core.md#13-open-questions), question 6).

**Decision for now: only when asked for.** The core has the kernels, `simd_override` 4 and `PS_NATIVE_FORCE_SIMD=avx512` choose them, and without an override it uses AVX2 on a processor that has both
(`Level::is_automatic`). Nothing has been timed yet, and some processors lower their clock while they run these instructions, which also slows down the code around the kernels. A slower default would be
worse than none.

## What exists

- `native/crates/ps-simd/src/x86/avx512.rs` has the operations for registers of 64 bytes. The kernels are the same macros as for SSE4.1 and AVX2: source-over, masks, linear gradients, sampling, blend
  modes and blur. They need F, BW and VL, the features behind `PS_CPU_AVX512`.
- They give the bytes of the scalar kernels:

| Check | Where | Processor |
|---|---|---|
| Each kernel, some lengths and values | `cargo xtask test --miri --avx512`, job `x64 kernels under Miri` | any |
| Each kernel, every length up to 257, and up to 134 at every place within a register | `cargo test -p ps-simd`, jobs `checks` and `AVX-512` | with AVX-512, otherwise the output says that they did not run |
| The golden pages and their islands through the C interface | `simd_equivalence.rs`, jobs `checks` and `AVX-512` | the same |
| The conformance scenes through the binding | `SimdEquivalenceTests`, job `parity` | the same |

- The compiled kernels have registers of 64 bytes, the filters of the blur too, and no fused multiply-add.

## What is to be measured

The job `AVX-512` of `native.yml` runs every night on linux-x64 and win-x64. When the runner has AVX-512, it renders the pages of the render suite with AVX2 and with AVX-512, twice in turn, and uploads
`avx512-<rid>` with the times, the comparison and the name of the processor. When it has none, it says so and passes. Which processor a runner has is chance.

The table is complete with two generations of processors. The times are medians in milliseconds.

| Processor | Page | AVX2 | AVX-512 | Ratio | Run |
|---|---|---:|---:|---:|---|
| not measured | | | | | |

## When the decision changes

AVX-512 becomes automatic, by taking it out of `Level::is_automatic`, when on every processor in the table

1. the geometric mean over the pages is at least 5% better than with AVX2 in both rounds, and
2. no page is slower by more than AVX2 differs from itself between the two rounds.

Then `s_kernelFeatures` in `tools/PowerSharp.Bench/NativeGate.cs` gets the bit as well, because the gate must not enable the core for processors below the level that it measured (FR-NAT-193), and the
gate has to run again.
