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

## PowerPoint for Windows (T19.21.01)

The pictures of 2026-12-30 (`team-authored/math-windows-reference`, PowerPoint 16.0 build 20729, `Slide.Export` at 7680 pixels averaged to 1920) have smaller delimiters than ours in some equations, and six of the 226 were
below SSIM 0.95: `dv-sum` 0.8946, `br-ff` 0.9299, `d-asym` and `d-asym-match` 0.9334, `int-grow` 0.9385, `dv-parsub2` 0.9410. The size of the export was taken for the reason. It is not. PowerPoint
draws something else today. Measured on 2026-12-31 on the same computer with the same build:

- Each deck was opened anew and exported at 7680, 1920 or 3840 pixels only, at 7680 and then smaller, after a PDF export, and at eight sizes from 640 to 7680 pixels. The delimiters have the same height in every picture that
  was measured and in the PDF, and it is ours: the parenthesis of `d-asym` is 60.5 to 61 pt high (47 in the old picture), that of `dv-sum` 88.5 to 89 pt (71) and that of `dv-parsub2` 60.5 to 61 pt (47).
- The step that had made the old pictures ran twice, alone and after five other decks in the same PowerPoint. All 20 pictures of the two runs are equal byte by byte. 11 of them are equal to the old ones too; the other 9 differ.
- Against the new pictures all 226 equations are above 0.95. The lowest are `sum-nolim` 0.9556 and `prod-emptysup` 0.9619; the six have 0.9982, 0.9997, 0.9703, 0.9703, 0.9983 and 0.9991.

- The PDF that PowerPoint for macOS makes of the same decks has the heights of the old pictures within 0.3 pixels.

So PowerPoint draws both heights, and what decides between them is not known. Until it is, the old pictures stay the reference, the new ones are `team-authored/math-windows-2-reference`, and the calibration stays as it is.
Pictures of equations should be made twice and compared.
