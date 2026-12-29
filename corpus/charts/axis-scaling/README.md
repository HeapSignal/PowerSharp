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

## Known differences

390 of the 396 scales agree. Six do not: `column-0`, `column-30`, `column-90`, `percent-252`, `percent-261` and `percent-270`. All six are 160 pt high with text of 10 pt. PowerPoint takes fewer and wider intervals there than PowerSharp, because the axis is within 0.02 pt of the length where the rule changes. PowerPoint counts with a line of 11.500 pt, and the font has 11.499 pt. The test names the six, and fails when the list changes.

On date axes PowerPoint for macOS changes from days to months one day later than build 20625 for Windows was recorded to: at 15 K + 1 days instead of 15 K, for units of K = 2 to 7 days. PowerSharp follows the recorded Windows value; the cases here do not have such a span.

Author: PowerSharp team. License: CC0-1.0.
