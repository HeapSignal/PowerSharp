# Profile of the managed rasterizer

Where the time of a page goes, what was done about it, and what is still to be measured (T25.16.03, T25.17.04, NFR-RAS-001 to 003 and NFR-RAS-009). The method and the commands are in
[the methodology](../perf/methodology.md) and in [traces](../perf/tracing.md). The benchmarks are those of the category `raster`; their pages are display lists, so that the construction of the
scene is not part of the times.

## Budgets on Arm64

Quiet Apple M2 Max, .NET 10.0.16, 2026-12-28, medians of the benchmarks that render a slide, the construction of its scene included. They were measured before the change below.

| Slide | Benchmark | Median | Budget |
|---|---|---:|---:|
| Typical, 1920 x 1080 | `render.1080p` | 24.0 ms | 40 ms |
| Typical, 3840 x 2160 | `render.4k` | 44.2 ms | 90 ms |
| Ten shapes with shadow, glow and soft edge | `render.effects.1080p` | 43.7 ms | 60 ms |

The budgets of x64 (25 ms for the typical slide) have not been measured: there is no x64 reference computer yet.

## Hot paths

CPU samples of `powersharp-bench --trace`, 2026-12-28, Arm64, before the change below. The runtime takes a sample only where a thread can stop, so the time of a loop without calls is counted for
the next call after it. That is why clearing a row of 2 KB seems to need 40% of the typical slide; it is the composition of the layers around it. The inclusive shares do not have this fault.

| Part | `raster.typical.1080p` |
|---|---:|
| Composition of the effect layers of a shape, row by row (`EffectPipeline.Compose16` without the blur) | 51% |
| Blur of the alpha of shadows (`BlurPasses`) | 18% |
| Everything else: coverage, gradients, pictures, glyphs, conversion | 31% |

After the change `raster.effects.1080p`, ten shapes with a glow and a shadow, spends 58% in the glow (its distance transform 23%, its blur the rest) and 20% in the composition of the rows.

## What was changed

- **Shadows below opaque content are not drawn.** Each row of an effect surface was composed in 16 bits from the shadow, the glow and the content. Where 16 or more pixels of the content are opaque,
  the content is now copied and the layers below are not sampled there. A filled shape is opaque nearly everywhere, so what is left are its edges and the shadow around it. The bytes are the
  same: widening an 8-bit value to 16 bits and narrowing it gives the value back, and opaque source-over does not read what is below.

Work of one render before and after, counted by the processor on one core, so that other programs do not matter (the difference between 140 and 40 renders, divided by 100):

| Page | Instructions before | After | Cycles before | After |
|---|---:|---:|---:|---:|
| Ten shapes with shadow and glow, 1920 x 1080 | 1,352 M | 926 M (-31%) | 213 M | 149 M (-30%) |
| Typical, 1920 x 1080 | 886 M | 838 M (-5%) | 146 M | 141 M (-3%) |
| Typical, 3840 x 2160 | 3,176 M | 2,958 M (-7%) | 570 M | 588 M (+3%) |

The cycles of the last row are within the noise of a busy computer: memory is shared with the other programs.

## Kernels and tiles

Smallest times of 1,000 rows on Arm64, measured on a busy computer (`raster.kernel.*`); the ratios are what counts.

| Kernel | Scalar | 128 bits | Ratio |
|---|---:|---:|---:|
| Coverage times color | 7.52 ms | 0.52 ms | 14.3 |
| Source-over of a color | 5.48 ms | 0.82 ms | 6.6 |
| Source-over of a row | 8.62 ms | 1.40 ms | 6.2 |
| Mask times row | 3.80 ms | 0.71 ms | 5.3 |
| Linear gradient | 6.25 ms | 2.91 ms | 2.2 |
| Radial gradient | 14.19 ms | 13.28 ms | 1.1 |

The gradients gain least. The radial gradient needs only 2% of the typical slide, so it is not worth a kernel of its own yet.

The passes of the effects run in tiles of 256 x 256 pixels. `raster.effects.1080p.tiles` and `.whole` compare that with one piece. On one core of the Arm64 processor, whose caches are large, the
tiles do not help: 153 M cycles against 141 M at 1920 x 1080 (+8%) and 654 M against 627 M at 3840 x 2160 (+4%). What they give is a bounded buffer and work for several cores. Whether they help
on x64 with smaller caches is open.

## Still to be measured

- `raster.*` on a quiet computer: the category was added after the last quiet run.
- `raster.kernel.*.256` against the scalar kernels on x64 (NFR-RAS-009 asks for 2.5 times), and `raster.kernel.*.512` on a processor with AVX-512. Arm64 has vectors of 128 bits only.
  The nightly job `benchmarks` measures both on a runner of GitHub with x64 (`RasterBenchmarkTests.TheKernels_AreMeasured`), fails when a kernel of 256 bits is less than 2.5 times as fast, and writes the
  ratios to its summary; the radial gradient is the one most likely to miss it, see the table above.
- The profile on x64. The weekly job `raster profile (x64)` takes it on a runner of GitHub: its artifact `raster-profile-linux-x64` has the medians of the category `raster` and of the three slides above
  (`results.md`), the hot methods of `raster.typical.1080p`, `raster.typical.4k` and `raster.effects.1080p` as tables (`<page>.hot.md`), their traces, and what the processor is (`cpu.txt`). The shares
  belong into the table of the hot paths. The budget of 25 ms holds for the reference computer R1 only, so a runner can show where the time goes but not that the budget is kept.
