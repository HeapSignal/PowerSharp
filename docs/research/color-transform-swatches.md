# Color transforms sampled from swatches

For T04.09.02 and FR-CORE-198. Measured on 2026-12-28 with `tools/calibration/SampleSwatches.cs` on slide 1 of the corpus deck `team-authored/color-transforms` (2,196 swatches with one
transform each, 18 base colors) and its picture from **PowerPoint 16.0 for Windows**, build 20625. The tool takes the median of 3 by 3 pixels at the middle of each swatch, resolves the color
with each candidate space and tie rule, and writes the errors of each channel as CSV:

```bash
dotnet run -c Release tools/calibration/SampleSwatches.cs -- deck.pptx 1 slide1.png errors.csv
```

| Transforms | Space that agrees | Largest error, other space |
|---|---|---|
| `tint`, `shade`, `inv`, and the `red`, `green` and `blue` families | Linear, exact in every swatch | 73 to 120 |
| `gray` | Encoded, exact in every swatch | 73 |
| `comp`, `gamma`, `invGamma` | One space only, exact in every swatch | |
| The `hue`, `sat` and `lum` families | One space only, within 1 | |

The tie rule decides only in the `hue`, `sat` and `lum` families. Swatches that are exactly equal:

| Transform | Swatches | Ties up | Ties down | Ties to even |
|---|---|---|---|---|
| `hue` | 72 | 58 | 72 | 58 |
| `hueOff` | 72 | 58 | 72 | 60 |
| `hueMod` | 90 | 82 | 88 | 81 |
| `sat` | 126 | 111 | 116 | 105 |
| `satOff` | 90 | 74 | 84 | 74 |
| `satMod` | 198 | 183 | 193 | 184 |
| `lum` | 126 | 106 | 126 | 106 |
| `lumOff` | 90 | 81 | 86 | 84 |
| `lumMod` | 198 | 171 | 196 | 172 |
| Together | 1,062 | 924 | 1,033 | 924 |

Ties down is the best of the three rules and is not the whole answer: 29 swatches differ by 1 with it. The spaces are the ones PowerSharp uses. The tie rule is left as it is (ties up); T04.09.03 decides it.
