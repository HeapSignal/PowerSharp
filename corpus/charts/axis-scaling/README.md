# Axis scales of PowerPoint

The minimum, the maximum and the major unit that PowerPoint gives to the automatic axes of 351 charts (T17.07.01, TR-CHR-020). `AxisScalingCorpusTests` of PowerSharp.Rendering.Tests compares the scales of PowerSharp with them.

| File | What |
|---|---|
| `axis_scales.py` | Writes the decks `axis-1` to `axis-9` and the cases, and reads the scales from PowerPoint's PDF files |
| `cases.json` | The data, the size and the font of each chart, and the 396 scales |

| Kind | Charts | What varies |
|---|---|---|
| Columns | 135 | sign, magnitude from 1e-6 to 1e12, height from 120 to 540 pt |
| Bars, scatter | 45 each | the same with lying axes; a scatter chart has two scales |
| Stacked, 100 percent | 27 each | sign and height |
| Logarithmic | 36 | the span of the values |
| Dates | 36 | the span in days, months and years |

The decks are in the corpus store: `team-authored/axis-scaling`.

## How it was recorded

On 2026-12-29 with **PowerPoint 16.118.1 for macOS 27.3.1**. No macro ran, and nothing was read through automation. PowerPoint opened the decks and wrote them as PDF, and Poppler 26.08.0 read the files.

- **Major unit, minimum and maximum** come from the labels of the axis (`pdftotext`) and their places. The labels have a number format that shows every digit.
- **Ends of the axis** come from its line, which has a color of its own (`pdftocairo -svg`). The scale at the ends follows from the places of the labels, so that an end without a label is found too.
- **Months** are not all equally long. The maximum of a date axis with a unit of months is the first day of the month within three days of the place that was read.
- A unit of 12 months and a unit of one year look alike in the file, and count as equal.

What the file cannot tell: the minor unit, and whether a value is automatic or fixed. All values in the charts are automatic.

## Results

All 396 scales of PowerSharp are those of PowerPoint. The test fails when one of them changes.

On 2026-12-29 **PowerPoint 16.0 build 20729 for Windows** opened the same decks, and its object model (`Axis.MinimumScale`, `MaximumScale`, `MajorUnit`, `MajorUnitScale`) gave the same 396 scales. It names the unit of six date axes years where the file has 12 months or a multiple of them. Two more things were measured with it:

- **Height of a line.** The height of a chart was changed until the major unit changed, for 15 sizes of Arial from 8 to 28 pt. The line with which PowerPoint counts is the ascent, the descent and the line gap of the font, each to the nearest 1/200 pt: 11.5 pt for 10 pt, 13.805 pt for 12 pt. This gives all 15 heights to 0.0001 pt. Twelve lines of 11.5 pt do not fit into 138 pt: lines that fill the axis exactly are one too many.
- **Units of dates.** A date axis with room for K labels changes from days to months at 15 K + 1 days (K = 2 to 7), and from months to years at 181 K + 1 days (K = 2 to 7).

Author: PowerSharp team. License: CC0-1.0.
