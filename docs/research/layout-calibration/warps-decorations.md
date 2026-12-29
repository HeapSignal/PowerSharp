# Text warps and decorations in PowerPoint for macOS

T12.25.06, FR-LYT-291, chapter 12 sections 6.14 and 6.15. Tests: `CalibrationDecorationTests`, and `WarpVisualTests` against pictures of PowerPoint for Windows.

Measured on 2026-12-28 with PowerPoint 16.118.1 for macOS on macOS 27.3: decks written by us, opened and exported to PDF by PowerPoint, positions read from the
operators of the PDF. `pdffonts` shows that PowerPoint used the fonts that the decks name. These are no measurements of PowerPoint for Windows (D-010, FR-TST-170); a value
that was measured on Windows (PowerPoint 16.0 build 20625) keeps precedence. The numbers that the tests compare are in
`tests/PowerSharp.Conformance/Text/Calibration/powerpoint-macos.json`.

PowerPoint for macOS writes text on a grid of 0.96 pt and decorations and pictures on whole points. A difference of up to half a step is the grid.

## Warps

Three decks, all drawn by PowerPoint for macOS. The boxes of all contours of the PDF outlines are compared with ours.

1. The 41 presets with their default adjustments on a box of 700 by 400 pt, Arial 60 pt, `wrap="square"`, with one, two and three lines.
2. Seven presets, two texts, sizes of 60 and 30 pt, `wrap` `none` and `square`, on boxes of 400 by 240 and 700 by 400 pt (84 slides).
3. Four presets on boxes of 38 widths from 60 to 874 pt, 110 pt high.

- `WarpParameterization`: normalized arc length.
- Presets with four and six paths (`textButtonPour`, `textDeflateInflate`, `textDeflateInflateDeflate`): the lines are dealt to the bands as section 6.14 says, 0.3 pt.
- `textArchUp`, `textArchDown` and `textCircle`: the other lines follow the ellipse whose radii are longer or shorter by the distance of the lines, and count their length on it. We used the curve that is
  everywhere as far from the path, which differed by up to 2.1 pt in the box of 700 by 400 pt. This is repaired: `textArchUp` now agrees within 0.7 pt with two and three lines.

### Text that ends before the path

On some boxes PowerPoint for macOS draws text between paths up to 2 % shorter than the paths (up to 8 pt at 400 pt, 27 pt in `textRingOutside`), on others not. The second deck shows that neither the text nor its size
nor `wrap` has a part in it, only the box. The third deck shows on which boxes it happens:

| Preset | Widths with the shorter text, of 38 |
|---|---|
| `textSlantUp` | 82 |
| `textFadeRight` | 434 |
| `textInflate` | 104, 192, 236, 786, 852 |
| `textCanUp` | 610, 632 |

The text then ends at 48/49 of the path: at 391.84 of 400 pt in `textFadeRight`. PowerPoint seems to walk a path in 49 equal steps and to lose the last one when the sum of the steps, a floating-point number, comes out
a little too long. When we leave out 1/49 of the upper path, the lower path or both, the same way for all glyphs of a line, the largest differences become:

| Preset, box | As we draw it | With 48/49 of | Then |
|---|---|---|---|
| `textRingOutside`, 700 by 400 | 27.0 pt | the upper path | 1.6 pt |
| `textCirclePour`, 700 by 400 | 12.8 pt | the lower path | 0.5 pt |
| `textCanDown`, 700 by 400 | 10.0 pt | the lower path | 1.0 pt |
| `textCanUp`, `textCanDown`, 400 by 240 | 5.7 pt | the lower path | 0.6 pt |
| `textFadeRight`, `textInflate`, 400 by 240 | 8.2 and 7.8 pt | both | 0.3 and 0.2 pt |
| `textArchDownPour`, 400 by 240 | 7.2 pt | both | 0.1 pt |

Text along one path shows it line by line. Each letter of the second line of `textArchDown`, and of one line of `textCircle`, lies at 0.978 to 0.983 of its distance from the start, and each letter of all other lines
at 1.000 to 1.003 (48/49 is 0.980).

This is an accident of the arithmetic and no rule, and PowerPoint for Windows does not show it in the same presets as far as its picture can tell (a cell of 240 pixels). PowerSharp fills the paths on every box.
With it left aside, the largest difference between two paths is 1.6 pt (`textRingInside`, `textRingOutside`), and 0.7 pt in most presets.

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
