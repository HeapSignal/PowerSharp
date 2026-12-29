# Line metrics in PowerPoint for macOS

T12.25.02, FR-LYT-200, FR-LYT-201, TR-LYT-006. Test: `CalibrationLineMetricTests`.

Measured on 2026-12-28 with PowerPoint 16.118.1 for macOS on macOS 27.3: decks written by us, opened and exported to PDF by PowerPoint, positions read from the
operators of the PDF. `pdffonts` shows that PowerPoint used the fonts that the decks name. These are no measurements of PowerPoint for Windows (D-010, FR-TST-170); a value
that was measured on Windows (PowerPoint 16.0 build 20625) keeps precedence. The numbers that the tests compare are in
`tests/PowerSharp.Conformance/Text/Calibration/powerpoint-macos.json`.

PowerPoint for macOS writes text on a grid of 0.96 pt and decorations and pictures on whole points. A difference of up to half a step is the grid.

## Deck

30 fonts, each at 24 pt in a box of 500 pt, anchored at the top and at the bottom, three paragraphs of one line, eight rules: single, 80 %, 150 %, exactly 20 pt, exactly
50 pt, 50 % before and 25 % after, 11 pt before and 6 pt after, the same with `spcFirstLastPara`. The deck is drawn at four times the size and the positions are divided by
four, so that the grid is 0.24 pt.

## Result

1,356 of 1,440 baselines are within 0.5 pt of PowerSharp. In 28 of the 30 fonts all are, and the largest difference is 0.15 pt.

| Constant | Result |
|---|---|
| `LineMetricsSource` (`LineMetrics`) | `NormalizedFontHeight`, as on Windows: a line of 1.2 times the size, shared by the ascent and the descent of the font |
| `PercentSpacingPlacement` | As on Windows, at 80 % and 150 % |
| `ExactSpacingBaseline` | 0.75 of the line, as on Windows, at 20 and 50 pt |
| `SpacePercentBase` | The single line height, as on Windows |
| `HonorSpaceFirstLastParagraph` | true, as on Windows |

## Which table the ascent comes from

PowerPoint for macOS does not take `hhea`: it takes `usWinAscent` and `usWinDescent`, as PowerPoint for Windows. Share of the ascent in fonts whose tables differ:

| Font | Measured | `OS/2` win | `hhea` |
|---|---|---|---|
| Yu Gothic | 0.764 | 0.765 | 0.798 |
| Consolas | 0.789 | 0.786 | 0.743 |
| Candara | 0.781 | 0.780 | 0.725 |
| Constantia | 0.781 | 0.780 | 0.751 |
| Corbel | 0.781 | 0.780 | 0.744 |

## The platforms differ: `USE_TYPO_METRICS` with a line gap

| Font | Typographic ascender, descender, gap | Measured | Without the gap | With the gap (Windows, our default) |
|---|---|---|---|---|
| Gabriola | 2800, -1296, 2867 of 4096 | 0.685 | 0.684 | 0.814 |
| Cambria Math | 1593, -455, 353 of 2048 | 0.781 | 0.778 | 0.810 |
| Aptos | 1923, -577, 0 of 2048 | 0.772 | 0.769 | 0.769 |

PowerPoint for macOS leaves the line gap out of the ascent; section 6.11.2 of chapter 12 adds it, as measured on Windows. At 24 pt our baseline is 3.7 pt lower in Gabriola
and 0.9 pt in Cambria Math. The default stays; the test states that the gap is the whole difference.
