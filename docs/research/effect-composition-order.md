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

## Limits

- Other orders were not drawn and scored. The study shows that the order in use passes for every combination, not that each other order scores lower.
- The deck has one shape, one set of parameters and no text.
