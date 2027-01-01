# The order in which effects compose

Study of T10.10.06 for [spec 10 §6.12](../spec/10-fill-line-effects-3d.md) (RR-FMT-032, FR-FMT-133, TR-FMT-008).

## Method

- Deck: `effect-combinations`, made by `EffectCompositionStudy` in `tests/PowerSharp.Rendering.Tests/Visual/Formatting`. It holds blur, fill overlay, glow, inner shadow, outer shadow, reflection and soft edge one by one (7), every pair of them (21) and 8 triples, all on the same rounded rectangle with a line.
- Reference: PowerPoint for macOS 16.118.1 (macOS 27.3.1) saved the deck as PDF, and pdftoppm 26.08.0 drew the pages at 1280 pixels. PowerPoint puts these effects into the PDF as images of 300 dots an inch, about three times as fine as the comparison, so their edges can be compared. The archive has the tag `feature:effect-combinations-macos-reference`.
- Measure: SSIM of each shape with the margin of its effects; the test fails below 0.95.

PowerPoint for macOS is a baseline of its own (FR-TST-170). The order in §6.12 was measured in PowerPoint 16.0 build 20625 for Windows; this study checks it on a second platform.

## Result

All 36 combinations pass the threshold of SSIM 0.95 with the order of §6.12. The lowest scores of our pages against the pictures of PowerPoint are:

| Combination | SSIM |
|---|---|
| blur, glow | 0.9793 |
| glow, soft edge | 0.9810 |
| inner shadow, soft edge, glow | 0.9833 |
| inner shadow, reflection | 0.9840 |
| reflection | 0.9856 |

What the pictures of PowerPoint show, read by eye:

| Combination | Seen | Step of §6.12 |
|---|---|---|
| inner shadow or overlay with soft edge or blur | The shadow and the overlay fade with the edge | They come before soft edge and blur |
| soft edge or blur with glow | The glow lies around the soft shape, with the size of the glow of the shape | The glow comes after them |
| glow with outer shadow | The glow lies over the shadow, and the shadow is as wide as the shape with its glow | The shadow is cast by the result with the glow |
| reflection with glow or outer shadow | Glow and shadow are mirrored too | The reflection holds everything |

No step contradicts the order that §6.12 had then: inner shadow, overlay, soft edge, blur, glow, outer shadow, reflection. The pictures of Windows below changed its first two steps.

## Other orders

`OtherOrders_AreNotCloserToPowerPoint` draws every shape again with two neighbouring effects swapped, one swap at a time. A pair is scored on its own shape and on the triples in which nothing is between the
two. The swapped effect gets a layer of its own; the inner shadow and the overlay still work on the fill alone where no effect of the whole shape comes before them. The switch exists only in the test
(`EffectOrderProbe`), whose usual order gives the scores of the library within 0.001.

| Pair, in the old order of §6.12 | Shapes | Median SSIM | Lowest | Median swapped | Lowest swapped |
|---|---|---|---|---|---|
| soft, glow | 3 | 0.9833 | 0.9810 | 0.7857 | 0.7784 |
| soft, blur | 1 | 0.9979 | 0.9979 | 0.8223 | 0.8223 |
| blur, glow | 1 | 0.9793 | 0.9793 | 0.8483 | 0.8483 |
| soft, outer | 2 | 0.9943 | 0.9940 | 0.9066 | 0.9024 |
| inner, glow | 2 | 0.9878 | 0.9857 | 0.9348 | 0.9267 |
| inner, outer | 1 | 0.9963 | 0.9963 | 0.9455 | 0.9455 |
| glow, outer | 5 | 0.9928 | 0.9876 | 0.9431 | 0.9385 |
| inner, reflection | 1 | 0.9840 | 0.9840 | 0.9497 | 0.9497 |
| inner, soft | 2 | 0.9892 | 0.9833 | 0.9553 | 0.9457 |
| outer, reflection | 4 | 0.9933 | 0.9900 | 0.9600 | 0.9502 |
| overlay, blur | 1 | 0.9932 | 0.9932 | 0.9628 | 0.9628 |
| glow, reflection | 1 | 0.9929 | 0.9929 | 0.9667 | 0.9667 |
| overlay, glow | 2 | 0.9905 | 0.9882 | 0.9651 | 0.9650 |
| overlay, soft | 2 | 0.9951 | 0.9944 | 0.9781 | 0.9735 |
| overlay, outer | 1 | 0.9970 | 0.9970 | 0.9805 | 0.9805 |
| overlay, reflection | 1 | 0.9869 | 0.9869 | 0.9777 | 0.9777 |
| inner, blur | 1 | 0.9902 | 0.9902 | 0.9834 | 0.9834 |
| soft, reflection | 1 | 0.9958 | 0.9958 | 0.9951 | 0.9951 |
| blur, outer | 2 | 0.9898 | 0.9897 | 0.9895 | 0.9894 |
| inner, overlay | 2 | 0.9950 | 0.9944 | 0.9958 | 0.9940 |
| blur, reflection | 1 | 0.9903 | 0.9903 | 0.9917 | 0.9917 |

In 17 of the 21 pairs the order of §6.12 is closer to PowerPoint, by 0.007 to 0.20. The other four (soft edge with reflection, blur with outer shadow, inner shadow with overlay, blur with reflection) give nearly
the same picture both ways: the scores differ by at most 0.0015 in either direction, on one or two shapes, which decides nothing. No other order is better by more than that. The table has the order of §6.12 before the change below, which put the overlay before the inner shadow.

## The same study with PowerPoint for Windows

PowerPoint 16.0 build 20729 exported the deck at 7680 pixels, and the pictures were averaged over 6 by 6 pixels (tag `feature:effect-combinations-windows-reference`). `OtherOrders_AreNotCloserToPowerPoint` uses these
pictures now and draws both orders in the same way, 6 times as large and averaged. It did not at first, and then the swapped order of overlay and soft edge was closer (0.9951 to 0.9914). That said nothing about the order: a
soft edge starts at a whole pixel, at 1280 pixels half a pixel away from where it is in the average of the large picture, and an overlay that darkens the line too hid a part of that difference.

| Pair, in the order of §6.12 | Shapes | Median SSIM | Lowest | Median swapped | Lowest swapped |
|---|---|---|---|---|---|
| soft, glow | 3 | 0.9980 | 0.9978 | 0.8053 | 0.7952 |
| soft, blur | 1 | 0.9995 | 0.9995 | 0.8232 | 0.8232 |
| blur, glow | 1 | 0.9994 | 0.9994 | 0.8697 | 0.8697 |
| soft, outer | 2 | 0.9993 | 0.9992 | 0.9059 | 0.9011 |
| glow, outer | 5 | 0.9990 | 0.9978 | 0.9272 | 0.9269 |
| inner, glow | 2 | 0.9991 | 0.9990 | 0.9334 | 0.9267 |
| inner, outer | 1 | 0.9998 | 0.9998 | 0.9406 | 0.9406 |
| inner, reflection | 1 | 0.9997 | 0.9997 | 0.9498 | 0.9498 |
| inner, soft | 3 | 0.9998 | 0.9980 | 0.9698 | 0.9556 |
| outer, reflection | 4 | 0.9993 | 0.9991 | 0.9712 | 0.9537 |
| glow, reflection | 1 | 0.9991 | 0.9991 | 0.9723 | 0.9723 |
| overlay, blur | 1 | 0.9998 | 0.9998 | 0.9844 | 0.9844 |
| inner, blur | 1 | 0.9998 | 0.9998 | 0.9844 | 0.9844 |
| overlay, soft | 1 | 0.9998 | 0.9998 | 0.9851 | 0.9851 |
| overlay, glow | 2 | 0.9991 | 0.9990 | 0.9865 | 0.9826 |
| overlay, outer | 1 | 0.9998 | 0.9998 | 0.9890 | 0.9890 |
| overlay, reflection | 1 | 0.9997 | 0.9997 | 0.9927 | 0.9927 |
| soft, reflection | 1 | 0.9996 | 0.9996 | 0.9988 | 0.9988 |
| overlay, inner | 2 | 0.9998 | 0.9998 | 0.9995 | 0.9993 |
| blur, reflection | 1 | 0.9993 | 0.9993 | 0.9992 | 0.9992 |
| blur, outer | 2 | 0.9996 | 0.9995 | 0.9996 | 0.9995 |

Overlay and soft edge give 0.9998 in the order of §6.12 and 0.9851 in the other one.

A second deck shows the same without a score: rectangles with a red line of 0, 4 and 12 points, an overlay (`over` and `mult`) and soft edges of 1, 4, 7 and 12 points or a blur of 5. In PowerPoint the line keeps its color
in all of them, as it does without the soft edge. An overlay that came after the soft edge would color it.

A third deck decides between the overlay and the inner shadow, whose scores are too close: 30 rectangles with an opaque overlay, 5 blends, 3 colors of the shadow and 2 alphas. Where the inner shadow is opaque, PowerPoint shows exactly
its color, whatever the overlay is. With `mult` a shadow of E04040 is E04040 at 100 % and 9C4442 at 60 %; with the shadow below the overlay, as PowerSharp drew it before, they were D32818 and 95362A. So the overlay comes first and
the inner shadow lies over it. `InnerShadow_LiesOverTheOverlay` holds these colors.

## The width of the soft edge

Measured on 60 rectangles with radii of 0.5 to 30 points, exported at 960, 1920, 3840 and 7680 pixels: the edge is half opaque a whole number of pixels inside of the shape, and the blur around that place has σ = radius ÷ 3
at every size. The place depends on the radius in pixels alone. It is the radius itself up to 6 pixels, 1 less up to 17, 2 less up to 24 and 3 less up to 35; above, it jumps between 0.86 and 0.95 of the radius from one radius
to the next. No simple formula gives these steps. The mean of 117 measurements at 1920 and 7680 pixels, with radii of 4 to 240 pixels, is 0.905 of the radius, which the rasterizers and the SVG export use now (0.885 before, from T24.02.08: 2 % too narrow in the
mean).

## Limits

- Orders were compared one swap at a time, not all of the permutations.
- The deck has one shape, one set of parameters and no text.
- An overlay with the blend `over` is the W3C mode only when it and the fill are opaque. Measured again with PowerPoint 16.0 build 20729: two fills at alphas of 100, 50 and 25 % under two overlays at 100, 75, 50 and 25 %, over a
  white and a black slide. The formula that the overlay of a picture has ([spec 10](../spec/10-fill-line-effects-3d.md) §6.14, P5) holds for shapes too, within 2 levels of 255 for opaque fills and 4 for the others, and so does its alpha:
  the overlay shows where the fill is transparent. The scene computes it for an overlay of one color over a solid fill or a pattern. Gradients and pictures, as the fill or as the overlay, still have the W3C mode.

## PowerPoint for Windows (2026-12-31)

The same deck exported by PowerPoint 16.0 build 20729 for Windows at 7680 pixels and averaged over 6 by 6 pixels (`feature:effect-combinations-windows-reference`), which the tests use now, showed two things.

- **The inner shadow lies over the overlay.** Where both are on a shape, the shadow keeps its own color in the pictures of both platforms; the overlay does not multiply it. At the right edge of `overlay inner` the darkest pixel is
  1b242f on Windows and 1b272e on macOS; PowerSharp drew 1a2115, the shadow multiplied with the overlay. The similarity of whole shapes did not tell the two orders apart (0.9950 and 0.9956). The renderer and §6.12 had them the other way round.
- **Overlay before soft edge is right.** At 1280 pixels the swapped order scored higher (0.9959 against 0.9921), but not because of the order. A soft edge counts every pixel that the shape touches as content, so its edge
  depends on the size of the pixels: ours lay up to one pixel further out than that of the picture, which was made six times as large. Drawn at 7680 pixels and reduced in the same way, the order of §6.12 scores 0.9994
  and the swapped one 0.9885, and the soft edge alone agrees too. `VisualFixture.Oversampling` does this for the study.

With both, the median of every pair is 0.9978 or more, and no swapped order scores higher.
