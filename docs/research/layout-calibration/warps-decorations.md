# Text warps and decorations in PowerPoint for macOS

T12.25.06, FR-LYT-291, chapter 12 sections 6.14 and 6.15. Tests: `CalibrationDecorationTests`, and `WarpVisualTests` against pictures of PowerPoint for Windows.

Measured on 2026-12-28 with PowerPoint 16.118.1 for macOS on macOS 27.3: decks written by us, opened and exported to PDF by PowerPoint, positions read from the
operators of the PDF. `pdffonts` shows that PowerPoint used the fonts that the decks name. These are no measurements of PowerPoint for Windows (D-010, FR-TST-170); a value
that was measured on Windows (PowerPoint 16.0 build 20625) keeps precedence. The numbers that the tests compare are in
`tests/PowerSharp.Conformance/Text/Calibration/powerpoint-macos.json`.

PowerPoint for macOS writes text on a grid of 0.96 pt and decorations and pictures on whole points. A difference of up to half a step is the grid.

## Warps

First deck: the 41 presets with their default adjustments on a box of 700 by 400 pt, Arial 60 pt, `wrap="square"`, with one, two and three lines. Second deck
(`tools/LayoutCalibration -- decks`): a box of 400 by 240 pt, embedded Noto Sans 60 pt, `wrap="none"`, "Sample", with one and two lines. The boxes of all contours of the PDF outlines are compared with ours.

- `WarpParameterization`: normalized arc length. In 31 of the 40 presets that bend, the largest difference is below 0.6 pt with one line, and 0.7 to 1.6 pt in `textCircle`, `textCanUp`,
  `textWave1`, `textWave2`, `textDeflateTop` and `textRingInside`.
- Presets with four and six paths (`textButtonPour`, `textDeflateInflate`, `textDeflateInflateDeflate`): the lines are dealt to the bands as section 6.14 says, 0.3 pt.
- In the second deck 21 of the 40 presets agree within 1 pt.

Differences on 700 by 400 pt. PowerPoint for Windows agrees with us there as well as in the other presets, as far as its picture shows (a cell of 240 pixels), so nothing is changed:

| Preset | Largest difference | |
|---|---|---|
| `textRingOutside` | 27 pt | The two paths are not parameterized alike on macOS |
| `textCirclePour` | 13 pt | The same |
| `textCanDown` | 11 pt | The same; `textCanUp`, its mirror image, agrees within 1.1 pt |
| `textArchDown`, `textCircle`, second and third line | 7 pt | Along the path only: the letters of the outer lines are spread by 1 % more |

In the second deck the text of `textFadeLeft`, `textFadeRight`, `textInflate`, `textDeflate`, `textCanUp`, `textCanDown` and the four `Pour` presets ends 1 to 2 % before the end of the paths (up to 8 pt). In
`textFadeRight` and `textInflate` the factor is 0.98, the width of the box divided by the length of the path, as if the text were as long as the box is wide and laid along the path
without being stretched to it. In the first deck these presets fill the paths. What decides is not known: a deck that varies wrap, box, text and size one by one is still to be measured. The picture of
PowerPoint for Windows shows it neither in `textInflate` nor in `textCanDown`; `textFadeRight` and `textFadeLeft` end about 1 pt early there.

## Underlines and strikes

The 17 underlines and two strikes in Arial and Times New Roman at 24, 60 and 200 pt. The geometry of section 6.15.1 holds: number and order of the lines, thickness, distances, patterns, height and period of
the waves. Noto Sans was measured at 24 and 60 pt too. PowerPoint for macOS rounds each edge, and the unit of the pattern, to whole points (Arial at 200 pt: 14.65 becomes 15, at 60 pt 4.39 becomes 4), so that
long patterns run ahead of ours or fall behind.

| | PowerPoint for macOS | Default (Windows) |
|---|---|---|
| `words` | Also under the spaces, like `sng` | Not under the spaces |
| `wavy`, `wavyDbl` | Filled bands | Hairlines |
| Sizes of 20 and 60 pt in one underlined text | One line, 3 pt thick at 5 pt | The same |
| Strike of Noto Sans (`yStrikeoutPosition` 322, `yStrikeoutSize` 50 of 1000) | Top at 0.25 em, 1.8 pt lower at 24 pt and 4.4 pt at 60 pt than the font says | From `OS/2` (FR-LYT-292) |

Arial and Times New Roman both have 530 of 2048 (0.26 em), so they cannot tell a constant from the value of the font; more fonts have to be measured, best on Windows.
