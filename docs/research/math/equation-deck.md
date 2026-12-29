# Equations in PowerPoint for macOS

For T19.20.01 and T19.21.01. Measured on 2026-12-28 with PowerPoint 16.118.1 for macOS on macOS 27.3: the decks opened and exported to PDF by PowerPoint, the positions of the
glyphs read from the operators of the PDF. These are no measurements of PowerPoint for Windows (D-010, FR-TST-170).

There is no deck authored in PowerPoint yet, which T19.20.01 asks for. The measurement uses the three decks `team-authored/math-structures-1` to `-3` of the corpus: 226 equations
in Cambria Math at 24 pt, written by hand from the standard and saved by PowerPoint 16.0 for Windows. They have no tables and notes with math.

## Result

The glyphs of 150 of the 226 equations are within 1 pt of ours, sizes included, once the equation is moved to our baseline; four are not. The other 72 cannot be compared glyph by glyph, because
PowerPoint for macOS writes delimiters and radical signs as outlines in the PDF.

- Script sizes are rounded to whole points: 18 for 17.52, 14 for 14.4.
- **The first baseline was wrong in PowerSharp** and is repaired: a line with an equation is at least as high as a line of the math font *at the size of the equation*. We took the size of the
  paragraph around it, so that equations of 24 pt in a paragraph of 18 pt stood 3 to 6 pt too high in 40 of the 226. Now the baselines agree within 1.1 pt in all but two.

## Open differences

| Equation | PowerPoint for macOS | PowerSharp |
|---|---|---|
| `sum-nolim`, `prod-emptysup` (n-ary operator with limits above and below, both hidden) | Baseline at 39.0 pt | 33.3 pt |
| `box-opemu` (a box, without `opEmu`, that begins with a relation) | A thick space (6.7 pt) before the box and another after it | No space |
| `run-nor` (`m:nor` with `i="1"` in Cambria Math) | Upright letters, slanted by 0.34 | The letters of math italic, which are wider |
| `k-ff` (scripts of an italic f) | The subscript 1.5 pt further right | |

Each of them was seen in one or two equations on one platform. A picture from Windows has to confirm them before the layout changes.
