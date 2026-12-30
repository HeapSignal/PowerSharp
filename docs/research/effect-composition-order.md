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

No step contradicts the order of §6.12, so chapters 03 and 10 stay as they are.

## Other orders

`OtherOrders_AreNotCloserToPowerPoint` draws every shape again with two neighbouring effects swapped, one swap at a time. A pair is scored on its own shape and on the triples in which nothing is between the
two. The swapped effect gets a layer of its own; the inner shadow and the overlay still work on the fill alone where no effect of the whole shape comes before them. The switch exists only in the test
(`EffectOrderProbe`), whose usual order gives the scores of the library within 0.001.

| Pair, in the order of §6.12 | Shapes | Median SSIM | Lowest | Median swapped | Lowest swapped |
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
the same picture both ways: the scores differ by at most 0.0015 in either direction, on one or two shapes, which decides nothing. No other order is better, so §6.12 stays.

## Limits

- Orders were compared one swap at a time, not all of the permutations.
- The deck has one shape, one set of parameters and no text.
