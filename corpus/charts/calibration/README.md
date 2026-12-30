# Calibration of automatic chart formatting

Charts without formatting of their own, what PowerPoint draws for them, and where to look (T16.16.06, TR-CHM-008, TR-CHM-009, TR-CHM-010). `ChartCalibrationTests` of PowerSharp.Conformance compares the effective formatting with them.

| File | What |
|---|---|
| `calibration.py` | Writes the decks `calibration-1` to `calibration-6` and `manifest.json`, and reads the fonts from PowerPoint's PDF files |
| `manifest.json` | 181 charts: 1,301 places with the element that is there, and 77 texts with font, size, weight and color |
| `extended.json` | 7 extended charts with 49 places, chosen by hand in the pictures |

The decks and the pictures are in the corpus store: `team-authored/chart-calibration` and `team-authored/chart-calibration-reference`. Both are archives, one with the decks and one with their pictures from PowerPoint for macOS, so the second has the tag `feature:chart-calibration-pictures`: a tag that ends with `-reference` is for the pictures of one deck from PowerPoint for Windows, which the visual tests compare. The deck `calibration-extended` is what the test `TheDeckOfExtendedCharts_CanBeMade` writes.

## How it was measured

On 2026-12-29 with PowerPoint 16.118.1 for macOS 27.3.1. PowerPoint opened every deck without a question and wrote it as PDF; Poppler 26.08.0 drew the pages 1920 pixels wide, 2 pixels per point. These are not pictures of PowerPoint for Windows, whose build 20625 gave the rules of [the notes](../../../docs/notes/chart-observations.md).

- The plot area of each classic chart has a declared inner layout, and the axes have declared ends. The places follow from these numbers, not from a renderer.
- The theme has colors that a chart cannot have by accident, the slide is cyan, and the theme has no effects. In `marked` decks the three fills of the theme differ, which shows the fill that a row takes.
- Colors have to agree within 2 of 255 per channel, widths of lines within 0.25 pt.
- Where an element draws nothing, the place has the color of what is behind it.
- Fonts, weights and colors of text come from `pdftohtml`, sizes from the height of the words in `pdftotext -bbox`.

What the charts cover: the 48 styles; no style; `c14:style`; 1, 2, 3, 4, 5, 7, 56 and 60 series; points of 7 and 60 colors; the structure, lines, markers, up and down bars, drop and high-low lines, trendlines and error bars; charts with a style part and a color part that ask for red and large text, which PowerPoint ignores for classic charts; text with chart sizes and weights.

## Where the two systems differ

A place with `macOS` has the color that PowerPoint for macOS draws and PowerPoint for Windows does not. PowerSharp follows Windows there, and the test fails when a picture has any other color or when PowerSharp starts to agree.

| Element | Styles | Windows | macOS |
|---|---|---|---|
| Axis lines, major gridlines | 41 to 43 | `bg1` | `tx1`, on a chart area in `tx1` |
| The same, with `c14:style` 142 | 42 | `bg1` in PowerSharp; not measured on Windows | `tx1 tint 75` |
| Plot area | 35, 36 | the accent with `tint 20` | the accent itself, so that bars of that color do not show |
| Error bars | 35 | `tx1 shade 25` | `tx1` |
| Value axis of extended charts | | no line, as the style part says | the line of the category axis |

Two more things are only drawn differently, and are not formats:

- PowerPoint for macOS draws the text of classic charts in whole points: 8.4 pt as 8 pt, 14.4 pt as 14 pt and 7.5 pt as 8 pt.
- It draws the labels in sunburst and funnel charts in `FBFE08`, although the style part says `tx1` with 75 percent luminance. Labels in a treemap have the color of the style part.

Region maps are missing: they ask a server for their shapes, and no script opens them here.

Author: PowerSharp team. License: CC0-1.0.
