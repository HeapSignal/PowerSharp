# Autofit in PowerPoint for macOS

T12.25.04, FR-LYT-263, FR-LYT-264, TR-LYT-007.

Measured on 2026-12-28 with PowerPoint 16.118.1 for macOS on macOS 27.3: decks written by us, opened and exported to PDF by PowerPoint, positions read from the
operators of the PDF. `pdffonts` shows that PowerPoint used the fonts that the decks name. These are no measurements of PowerPoint for Windows (D-010, FR-TST-170); a value
that was measured on Windows (PowerPoint 16.0 build 20625) keeps precedence. The numbers that the tests compare are in
`tests/PowerSharp.Conformance/Text/Calibration/powerpoint-macos.json`.

PowerPoint for macOS writes text on a grid of 0.96 pt and decorations and pictures on whole points. A difference of up to half a step is the grid.

| Constant | Result |
|---|---|
| `AutofitSizeRounding` | Whole points, half up. 9 sizes from 11 to 32 pt with 12 pairs of `fontScale` and `lnSpcReduction` (25 to 92.5 %): all 108 sizes are ours |
| `AutofitScalesSpacing` | Space before of 10 pt does not shrink, space of 50 % follows the reduced line. The 324 baselines are within 0.6 pt of ours, the grid |
| `ShapeAutofitFixedEdge` | Not measurable here: PowerPoint does not resize the shapes of a file when it opens it |
| `AutofitSteps` | Not measured |

PowerPoint computes neither `normAutofit` nor `spAutoFit` when it opens a deck, also on macOS: four bodies with too much text and a bare `normAutofit`, and nine shapes with a
wrong height and `spAutoFit`, came back from open and save as they were. Somebody has to edit the text. The corpus has no body with a stored `fontScale` or `lnSpcReduction`
either, so the 95 % of TR-LYT-007 cannot be computed. Needed: a deck whose bodies a person made shrink by typing.
