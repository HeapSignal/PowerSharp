# Sanitizers and Miri

What checks the memory safety of the core at run time, and which tool satisfies which part of the requirements (T26.14.04, T26.14.05, T26.14.07).

| Requirement | Part | Tool | Job of `.github/workflows/native.yml` |
|---|---|---|---|
| TR-NAT-006 | Unit tests and replays of the fuzz inputs under AddressSanitizer and LeakSanitizer | `cargo xtask test --sanitize address` | `address-sanitizer` |
| TR-NAT-006 | Crates with `unsafe` code under Miri | `cargo xtask test --miri` | `miri`, in eight parts |
| NFR-NFR-178 | ABI tests under AddressSanitizer | `cargo xtask test --sanitize address` for `ps-abi-tests`, its C harness and the ABI tests of `powersharp-render`; then the tests of the binding with a library that has the checks | `address-sanitizer` |
| NFR-NFR-178 | Undefined behaviour | Miri. rustc has no UndefinedBehaviorSanitizer, and Miri finds more in Rust code: broken aliasing and provenance, races, and values that were never written | `miri` |

ThreadSanitizer has a job of its own, `thread-sanitizer` (T26.10.05).

## Running them

Both need the nightly toolchain that `RUST_NIGHTLY` names in the workflow. xtask installs nothing.

```bash
rustup toolchain install nightly-2026-12-01 --profile minimal --component rust-src --component miri
```

```bash
cd native
RUSTUP_TOOLCHAIN=nightly-2026-12-01 cargo xtask test --sanitize address
```

```bash
cd native
RUSTUP_TOOLCHAIN=nightly-2026-12-01 cargo xtask test --miri
```

- AddressSanitizer runs on linux-x64 with clang, because LeakSanitizer does not work on the other systems of the core. The library is in
  `target/asan`, apart from the regular one.
- The replays run every file of `fuzz/seeds/<target>` once, for `decode` also the golden and the malformed display lists, and the files of
  `fuzz/corpus/<target>` when a corpus of the nightly campaign was put there. Then every target runs 5,000 new inputs, which are the same in
  every run: a target without a finding has no seeds.
- A report ends only the program that made it. The command runs the others too and fails at the end, so one run shows all reports.
- The functions and lines in a report come from `llvm-symbolizer`, which is taken from the LLVM of the clang on the path, or from
  `ASAN_SYMBOLIZER_PATH`.
- On GitHub `eng/ci/annotate.sh` repeats the reports as annotations, without the frames of the standard library. The summary of the job has
  what does not fit there.
- Miri runs the scalar kernels: `ps_simd::detect` finds no instruction set there. Its list of crates is checked against the sources, so a crate
  that gets its first `unsafe` has to be added to `xtask/src/miri.rs`.
- Miri takes hours for all tests, so each job of the workflow runs one share of them with `--part 1/8` to `--part 8/8`. The shares are divided
  by the seconds in `xtask/src/miri.rs`. The log has the time of each test; a new one that takes much longer than the others gets a line there.
- Each test runs in a process of its own, because Miri keeps records of all the memory that a process uses: whole test files in one process
  used up the memory of a runner. As many run at the same time as there are processors, four at most; `--jobs 1` runs one after the other.
- Tests with large pictures or thousands of rounds are smaller under Miri (`cfg!(miri)`), with a comment that says why the same code still
  runs. No test is left out.
- Miri skips `ps-abi-tests`, which calls the C harness.

## Where the kernels are checked

The tests above run the scalar kernels under Miri. AddressSanitizer runs those of the processor, and their tests compare them with the scalar
ones on rows of every length up to 257 at every place.

The kernels for x86-64 have a run of their own, `cargo xtask test --miri --avx512`, the job `miri-kernels` (T26.11.06). It builds the tests of
`ps-simd` for a processor with AVX-512, where `ps_simd::detect` finds SSE4.1, AVX2 and AVX-512 under Miri too, and compares each of them with the
scalar kernels for some lengths and values. It works on every computer, also on one with an Arm processor.

- Miri does not know six instructions of AVX-512: three comparisons, rounding down, the conversion to integers and the high half of a product of
  16 bits. `x86/avx512.rs` does them in another way for Miri, so only a processor checks these six.
- The filters of the blur are the scalar source, compiled for each instruction set. Miri interprets the source, so it says nothing about the
  vectors that the compiler makes of them. The filters of 25 and 49 weights are left out there, because they only cost time.

## Before a release

`.github/workflows/_native-gate.yml` refuses a release unless `address-sanitizer` and every part of `miri` passed for the same tree of `/native`.
