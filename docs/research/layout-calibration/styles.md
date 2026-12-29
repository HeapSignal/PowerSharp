# Raised, reduced, bold and italic text in PowerPoint for macOS

T12.25.03. Test: `CalibrationStyleTests`.

Measured on 2026-12-28 with PowerPoint 16.118.1 for macOS on macOS 27.3: decks written by us, opened and exported to PDF by PowerPoint, positions read from the
operators of the PDF. `pdffonts` shows that PowerPoint used the fonts that the decks name. These are no measurements of PowerPoint for Windows (D-010, FR-TST-170); a value
that was measured on Windows (PowerPoint 16.0 build 20625) keeps precedence. The numbers that the tests compare are in
`tests/PowerSharp.Conformance/Text/Calibration/powerpoint-macos.json`.

PowerPoint for macOS writes text on a grid of 0.96 pt and decorations and pictures on whole points. A difference of up to half a step is the grid.

| Constant | Measured | PowerSharp |
|---|---|---|
| `SuperSubScale` | 2/3 of the size (32 of 48 pt) at every shift from -50 % to 50 %; the shift is the percentage of the full size | The same |
| `SmallCapsScale` | 0.8, rounded to whole points: 38 of 48, 17 of 21. PowerPoint for Windows does not round (22.4 of 28) | 0.8, not rounded |
| `SyntheticBoldStrength` | The outline is filled and stroked with 0.02 em + 0.12 pt | 0.025 em, the value at 24 pt (was 1/24) |
| `SyntheticObliqueAngle` | A slope of 0.3398: 18.77° | 18.77° (was 12°) |

## Synthetic bold

Impact, Stencil, Comic Sans MS, Wide Latin and Batang (fonts without a bold face on that machine) gave the same numbers:

| Size | Stroke | In em |
|---|---|---|
| 12 | 0.36 | 0.0300 |
| 18 | 0.48 | 0.0267 |
| 24 | 0.60 | 0.0250 |
| 40 | 0.92 | 0.0230 |
| 66 | 1.44 | 0.0218 |
| 96 | 2.04 | 0.0213 |

PowerPoint also shrinks the glyph to 1/1.02 of its height. **It does not widen the advance**: bold text is as wide as regular text (10 letters: less than 0.001 em each; Batang
is 0.01 em narrower). FR-LYT-295 widens it by the strength. That is left as it is, because the requirement says so and Windows was not measured.

## Synthetic italic

The slope is 0.3398 in Impact, Stencil, Tahoma, Comic Sans MS, Wide Latin and Batang at six sizes; bold and italic together 0.3332, because of the 1/1.02.

## Kerning without `kern` (open question 5 of chapter 12)

A deck in which no level, neither the presentation nor the master, declares `kern`: the text is as wide as with `kern="0"` and wider than with `kern="1200"` (Arial 475.1,
475.1 and 440.4 pt; Calibri 399.3, 399.3 and 369.6; Times New Roman 465.2, 465.2 and 425.0, at 48 pt). So there is no kerning, the proposed default. The kerned pairs agree with ours
to 0.002 em.
