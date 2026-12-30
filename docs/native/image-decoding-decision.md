# Decoding pictures in the native core

Whether the native core should decode PNG and JPEG files itself (T26.08.06, FR-NAT-071, [spec 26 section 13](../spec/26-native-core.md#13-open-questions), question 3, D-063).

**State: open, the owner decides.** Until then the default of D-063 holds: no native decoding in 1.0. The core gets decoded pixels from .NET through the image callback, and no follow-up task exists.

## What is measured

`DecodeShareBenchmarks` (`native.decodeshare.<format>.<page>`) draws the pages of the render suite, whose two pictures of 816 x 612 pixels are JPEG files, and the same slide with PNG files.

| Figure | Meaning |
|---|---|
| `decodeMs` | The managed decoder for both pictures, one after the other, at the size that the page asks for |
| `picturesMs` | Everything that .NET does with them: decoding, scaling and premultiplying |
| `managedRenderMs`, `nativeRenderMs` | A whole render with each backend |
| `managedDecodeShare`, `nativeDecodeShare` | `decodeMs` divided by the render |

The core lets .NET decode the pictures of a page at the same time (D-199), so `nativeDecodeShare` can be above 1. A share is not what could be saved: a native decoder has to do the same work, and saves only
the difference between the two decoders.

The numbers come from the job `harness benchmarks` every night (linux-x64) and from `native-gate` for each identifier of Tier 1: artifact `native-gate-<rid>`, file `results/<rid>/results.md`.

| RID | Page | JPEG: decoding, ms | Share, managed | Share, native | PNG: decoding, ms | Share, managed | Share, native |
|---|---|---:|---:|---:|---:|---:|---:|
| not measured | | | | | | | |

## What is known already

[native-render-time.md](../perf/native-render-time.md) has the parts of a render on an Apple processor that also did other work, on 2026-12-29. At 1920 x 1080 the pictures took 4.5 ms of a native render of
6.0 ms, after the JPEG decoder had been made about three times as fast. So pictures are the largest part of what is left, and it was .NET code that made the difference.

## For and against

| For native decoding | Against |
|---|---|
| Pictures are the largest part of a native render of the typical slide | The managed decoders have vector paths and can still become faster, which helps both backends and every export |
| No pixels cross the interface | The pixels have to be exactly those of the managed decoders, for every damaged and rare file |
| | Two parsers for files from strangers instead of one, in the language without the managed limits and budgets, with fuzz targets of their own |
| | No crate: the policy of the core allows none for this, so both decoders would be written again |
| | A new minor version of the interface |

**Recommendation: no for 1.0**, as D-063 has it. Look at it again when the decoders need more than half of a native render on x64 and a prototype is at least twice as fast as the managed one.

## If the owner says yes

The interface 1.1 would get a function that decodes from memory into a buffer of the caller, and story S26.08 the tasks for it: the function with its limits, the PNG decoder, the JPEG decoder, a fuzz target
for each, and the comparison with the managed decoders on every picture of the corpus.

## Sign-off

| Date | Decision | By |
|---|---|---|
| open | | owner |
