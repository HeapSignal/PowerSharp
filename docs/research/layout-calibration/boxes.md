# Anchors, overflow, columns, tabs and bullets in PowerPoint for macOS

T12.25.05. Test: `CalibrationBoxTests`. Arial.

Measured on 2026-12-28 with PowerPoint 16.118.1 for macOS on macOS 27.3: decks written by us, opened and exported to PDF by PowerPoint, positions read from the
operators of the PDF. `pdffonts` shows that PowerPoint used the fonts that the decks name. These are no measurements of PowerPoint for Windows (D-010, FR-TST-170); a value
that was measured on Windows (PowerPoint 16.0 build 20625) keeps precedence. The numbers that the tests compare are in
`tests/PowerSharp.Conformance/Text/Calibration/powerpoint-macos.json`.

PowerPoint for macOS writes text on a grid of 0.96 pt and decorations and pictures on whole points. A difference of up to half a step is the grid.

| Constant | Result | Cases |
|---|---|---|
| `AnchorJustDist` | `just` and `dist` are the bottom | 5 anchors |
| `ClipRectangle` | The text rectangle before the insets (box of 70 pt with insets of 6 pt: clipped from 0 to 70). Lines that do not fit are left out whole; `ellipsis` shows the same lines and "…" after the last | 3 kinds of overflow, 3 anchors |
| `ColumnAnchoring` | The columns hang together, at the height of the tallest | 2 and 3 columns, 3 anchors |
| `TabBeyondLine` | A left tab beyond the line breaks before its text. Right, centered and decimal tabs beyond the line, or whose text would pass its end, put the text at the end of the line | 10 tabs |
| `BulletOverlapRule` | The text starts at the end of a bullet that is wider than the hanging indent | 6 bullets |
| `PictureBulletAlignment` | The bottom of the picture is on the baseline. It is 0.6875 em high at 100 % and as wide as its ratio says (28 pt at 40 pt, 14 at 20, 50 at 72) | 7 pictures, 50 to 200 %, ratios 0.5 to 2 |

Every position is within the grid of ours, also that of the text after a left tab beyond the line: it stands two lines lower, with the tab alone on the line between.
