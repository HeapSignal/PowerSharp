# Where the time of a native render goes

Measured on 2026-12-29 for `render.thumbnail`, `render.1080p` and `render.4k` of the benchmarks: `RenderToImage` of the typical slide, which has 446 commands and two JPEG pictures of 816 × 612 pixels.

These numbers are no evidence for the [gate](native-gate.md). They come from an Apple computer with 12 cores that did other work at the same time, so each is the smallest of many runs (60 to 450) in which the versions and the two backends took turns. A run on a quiet reference computer is still needed.

## The parts

Milliseconds, with four threads for the core. "Before" is the code before the changes of that day. The pictures are decoded one after the other here; [below](#the-pictures) they are also decoded at the same time.

| Part | Whose | 320 × 180 | 1920 × 1080 | 3840 × 2160 |
|---|---|---|---|---|
| Session, scene and text | both | 0.8 | 1.0 | 1.1 |
| Pictures: decoding, premultiplying, scaling in .NET, before | both | 5.8 | 15.7 | 15.4 |
| Pictures, now | both | 2.4 | 4.5 | 4.6 |
| Pixels of the result | both | 0.04 | 0.9 | 5.8 |
| Encoding the display list (82 KB) | core | 0.08 | 0.08 | 0.08 |
| Decoding and validating it | core | 0.03 | 0.04 | 0.04 |
| Rasterizing, compositing and the call, before | core | 1.0 | 4.8 | 9.7 |
| Rasterizing, compositing and the call, now | core | 0.3 | 1.4 | 3.9 |
| The same work of the managed backend | managed | 1.2 | 5.4 | 17.8 |

The core draws into the buffer of the surface, so no pixels are copied back. The page has no effects. The managed backend reads its pixels faster at 4K: 4.2 ms.

| Whole render | 320 × 180 | 1920 × 1080 | 3840 × 2160 | Geometric mean |
|---|---|---|---|---|
| Managed, before | 8.20 | 22.83 | 44.46 | |
| Native, before | 7.50 | 19.02 | 27.70 | |
| Managed, one thread for pictures | 4.51 | 12.60 | 32.59 | |
| Native, one thread for pictures | 4.00 | 8.33 | 15.80 | |
| Managed, now | 3.51 | 10.17 | 28.89 | |
| Native, now | 2.96 | 5.97 | 13.13 | |
| Speed-up before | 1.09 | 1.20 | 1.61 | 1.28 |
| Speed-up, one thread for pictures | 1.13 | 1.51 | 2.06 | 1.52 |
| Speed-up now | 1.19 | 1.70 | 2.20 | 1.64 |

"Before" has the faster core and the old decoder. The runs of one version differ by up to a tenth, so the last mean is good to about 0.1. Memory did not change by more than 50 KB for a render, and every surface has the same hash
as before, in both backends and with every number of threads.

A process that has just started draws its first slides with code that the JIT has not optimized yet. The second to the tenth thumbnail took 22 ms instead of 35, so the decoder helps there as well.

## The pictures

One picture of 816 × 612 pixels (4:2:0, 130 KB), in milliseconds. The thumbnail decodes at an eighth of the size, where only the first coefficient of a block counts, but all of them have to be read.

| Step | 102 × 77, before | now | 816 × 612, before | now |
|---|---|---|---|---|
| Reading the coefficients, dequantizing and the inverse DCT | 2.97 | 1.12 | 5.51 | 1.69 |
| Of it the inverse DCT | – | – | 1.72 | 0.51 |
| Upsampling of the chroma | 0.02 | 0.01 | 1.22 | 0.10 |
| Conversion to RGB | 0.02 | 0.01 | 1.04 | 0.28 |
| Premultiplying | 0.02 | 0.02 | 0.20 | 0.17 |
| One copy of the pixels | 0.00 | 0.00 | 0.05 | 0.05 |

At 1080p the picture is also scaled from 816 × 612 to 816 × 512, because the cache asks for powers of two. Looking in the cache costs less than can be measured here.

- A code and the bits of its value are read with one look into a table, and eight bytes of the file are loaded at once when none of them is 0xFF.
- The vector paths of the inverse DCT use the symmetry of its matrix, which halves the multiplications, and write the samples without a loop over 64 values.
- Upsampling and color conversion have vector paths, which they did not have.
- The pixels are premultiplied on the way to their last buffer. Before, they went through a cleared image and a copy.
- In the core, the pictures of a page that `DrawImage` commands draw are decoded at the same time, on as many threads as `RenderOptions.MaxDegreeOfParallelism` leaves to a page, at most four and at most `MaxThreads`. The managed renderer decodes them one after the other, because it draws a page on one thread (D-199). Two pictures at once
  took 1.2, 2.3 and 2.4 ms. Pictures that fill shapes, tiles or masks are still decoded when they are drawn.

## The upper limit

If the core drew in no time at all, the shared parts would remain: 2.6, 4.5 and 9.1 ms. So the speed-up can be at most about 1.4, 2.3 and 3.2, with a geometric mean of about 2.1. It was 1.4 before, which is below the 1.5 of the gate. **The gate is
within reach now, but these numbers do not pass it:** they are of three pages and a busy computer, and the gate measures all pages of the render suite on each system.

At a thumbnail most of a native render is still shared work: about 1.2 ms for the pictures and 0.8 ms for the scene.

## Drawing alone

`IRasterEngine.Draw` with the pictures at hand, best of three seconds, in milliseconds. The pixels of the native and the managed drawing, before and now, have the same hash.

| | 320 × 180 | 1920 × 1080 | 3840 × 2160 |
|---|---|---|---|
| Managed | 0.44 | 4.55 | 15.0 |
| Native before, one thread | 0.89 | 4.93 | 15.5 |
| Native now, one thread | 0.29 | 1.61 | 4.56 |
| Native before, four threads | 0.89 | 3.83 | 8.38 |
| Native now, four threads | 0.29 | 1.46 | 3.46 |

Four threads are only 1.3 times as fast as one at 4K; NFR-NAT-002 asks for 2.8. The core shares the rows of one fill between its threads. What is left on one thread is the coverage of glyphs, building the cells of each outline, and the many fills that are too small to share. More would need another design, in which each thread draws all commands for its own part of the page.

## What was changed

- The texels of a picture that is neither turned nor skewed are found once for each column instead of once for each pixel.
- The coverage of a glyph is drawn a row at a time through the SIMD kernels, instead of one run at a time.
- A path in a small box adds its cells up in an array instead of linked lists.
- A context keeps the coverage of glyphs from page to page, by the content of their outlines, and the contexts of one deck serve the next, with their threads.
- The binding remembers the colour that the surface was filled with, instead of reading all pixels before a page.
- The pictures are decoded faster, for both backends, and in the core at the same time ([above](#the-pictures)).
