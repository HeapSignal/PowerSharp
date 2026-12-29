# Autofit in PowerPoint for macOS

T12.25.04, FR-LYT-263, FR-LYT-264, TR-LYT-007.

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
| `AutofitSteps` | Not measured |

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

Somebody has to edit the text. The corpus has no body with a stored `fontScale` or `lnSpcReduction` either, so the 95 % of TR-LYT-007 cannot be computed. Needed: a deck whose
bodies a person made shrink by typing in PowerPoint, with titles, content placeholders and text boxes, several fonts and line spacings, and each amount of text from one line too
many to far too much. The steps of `NormalAutofitSearch` stay a proposal until then.
