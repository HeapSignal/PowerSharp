# Autofit in PowerPoint

T12.25.04, FR-LYT-262, FR-LYT-263, FR-LYT-264, TR-LYT-007.

## The steps, in PowerPoint for Windows

Measured on 2026-12-30 with PowerPoint 16.0 build 20729 for Windows. `eng/windows/office/New-AutofitDecks.ps1` put 1 to 30 paragraphs of one line, one after the other, into text boxes of 600 by 300 pt
while a window showed them: 28 pt Arial and Times New Roman, line spacing 100 and 90 %, no space between paragraphs. PowerPoint shrank 86 of the 120 bodies (82 with a font scale, 4 with a reduction
alone). The two fonts have the same values, because their lines are 1.2 times the size high. Stored values by the number of lines:

| Font scale, reduction | Lines at 100 % | Lines at 90 % |
|---|---|---|
| none | 1 to 8 | 1 to 9 |
| 100, 10 | 9 | 10 |
| 92.5, 10 | 10 | 11 |
| 92.5, 20 | 11 | 12, 13 |
| 85, 20 | 12 | 14 |
| 77.5, 20 | 13 | 15 |
| 70, 20 | 14, 15 | 16, 17 |
| 62.5, 20 | 16 | 18, 19 |
| 55, 20 | 17 to 20 | 20 to 23 |
| 47.5, 20 | 21 to 23 | 24 to 26 |
| 40, 20 | 24 to 27 | 27 to 30 |
| 32.5, 20 | 28 to 30 | - |

That is `AutofitSteps`, with 25 % and 20 % as the last step, which no body reached. The first step at which the text fits gives all 120 stored values, so TR-LYT-007 is met with 100 %. The steps that were
proposed before (each scale with 0, 10 and 20 %) gave 100 of the 120, and 66 of the 86 that shrank. The values contradict each other nowhere.

Other rules for the same steps, by the number of bodies that they get right:

| Scaled size | Reduction taken away (100 % - 20 %) | Reduction multiplied |
|---|---|---|
| Whole points, half up (`AutofitSizeRounding`) | 120 | 114 |
| Whole points, down | 100 | 104 |
| Half points | 106 | 106 |
| Not rounded | 108 | 108 |

The height of the box without its insets is 292.8 pt; with the rules above every height from 289.8 to 293.7 pt gives the 120 values, so PowerPoint adds no tolerance of a line's size.

What these decks cannot tell:

- Whether 92.5 % with no reduction, or 85 to 62.5 % with 10 %, is tried: with 28 pt no number of lines fits there that did not fit a step before. At 55, 40 and 32.5 % it did, and PowerPoint took 20 %.
- Whether the search starts from the beginning or from the scale that the text has already. The lines came one after the other, so the text only ever shrank.
- Placeholders. All bodies are text boxes; titles may have steps of their own.
- `AutofitScalesSpacing` for space between paragraphs and for line spacing in points, and `ShapeAutofitFixedEdge`. No body has them, so for these the measurements below and those of T12.10.01 and T12.10.03
  (build 20625 for Windows) stand alone.

## Sizes and spacing, in PowerPoint for macOS

Measured on 2026-12-28 with PowerPoint 16.118.1 for macOS on macOS 27.3: decks written by us, opened and exported to PDF by PowerPoint, positions read from the
operators of the PDF. `pdffonts` shows that PowerPoint used the fonts that the decks name. These are no measurements of PowerPoint for Windows (D-010, FR-TST-170); a value
that was measured on Windows (PowerPoint 16.0 build 20625) keeps precedence. The numbers that the tests compare are in
`tests/PowerSharp.Conformance/Text/Calibration/powerpoint-macos.json`, those of shrunk text under `autofit`; `AutofitReproductionTests` holds them.

PowerPoint for macOS writes text on a grid of 0.96 pt and decorations and pictures on whole points. A difference of up to half a step is the grid.

| Constant | Result |
|---|---|
| `AutofitSizeRounding` | Whole points, half up. 9 sizes from 11 to 32 pt with 12 pairs of `fontScale` and `lnSpcReduction` (25 to 92.5 %): all 108 sizes are ours |
| `AutofitScalesSpacing` | Space before of 10 pt does not shrink; space of 50 % is that of the scaled line and is not reduced. Of the 324 baselines 292 (90 %) are within 0.5 pt of ours. The rest is the grid: the distances between lines are off by at most a step, and by 0.02 pt on average. With points that scale or shrink, or a percentage that is reduced, the average is 0.5 to 2.4 pt |
| `ShapeAutofitFixedEdge` | Not measurable here: PowerPoint does not resize the shapes of a file when it opens it |
| `AutofitSteps` | Not measurable here either; measured on Windows, see above |

PowerPoint computes neither `normAutofit` nor `spAutoFit` when it opens a deck, also on macOS. What it saves is what was stored, and its PDF shows the same: text without a stored
scale has its full size and runs out of its box, and a shape keeps its height. This was tried on 2026-12-28 and 2026-12-29 with:

| Bodies | Saved as PPTX, and drawn |
|---|---|
| Too much text and a bare `normAutofit`, in text boxes and in title and content placeholders | Unchanged, full size |
| Placeholders without an autofit element of their own | Unchanged, full size |
| A stored scale far too small or too large for the text (25 to 92.5 %) | Unchanged, drawn with the stored scale |
| Text with a slide number and a date whose stored text was old, so that PowerPoint replaces it | Unchanged, full size |
| A font that the computer does not have, so that the lines change | Unchanged, full size |
| `spAutoFit` with a wrong height, with each anchor, with `wrap="none"`, with the fields and with the missing font | Height unchanged |
| All but the shapes with an anchor again, saved as PPT by PowerPoint and opened from there | Stored scales and heights kept; a bare `normAutofit` is gone |

Somebody has to edit the text, or a program that drives PowerPoint while a window shows the slide, as on Windows.
