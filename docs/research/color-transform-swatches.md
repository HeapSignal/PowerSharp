# How PowerPoint rounds colors

For T04.09.01 to T04.09.04 and FR-CORE-198. Measured on 2026-12-28.

**The rule.** PowerPoint keeps a color as whole units of 1/100,000 of linear light, the unit of `scrgbClr`. It rounds the base color to units, applies the whole list of transforms without rounding
between them, rounds the result to units again, encodes it and rounds it to 8 bits. No unit lies on the border between two 8-bit values, so the rule for exact halves never decides. A half goes the way of
the nearest unit: black with `lumOff` 50 % is 21,404.114 units; 21,404 units are 127.4997 of 255, so PowerPoint draws 7F7F7F.

| Pictures | Swatches | Equal in every channel | The others |
|---|---|---|---|
| PowerPoint 16.0 for Windows, build 20625: one transform | 2,196 | 2,196 | |
| The same: lists of two to five transforms | 3,600 | 3,598 | "Swatch 505", 105 off, and "Swatch 2875", 1 off: a step ends within a rounding error of white |
| PowerPoint 16.118.1 for macOS on macOS 27.3, PDF drawn by Poppler: one transform, base colors as `srgbClr`, `scrgbClr` and `hslClr` | 2,392 | 2,298 | All 1 off: 50 colors with red 0 and green 255 come out with red 1, and 44 of the 180 with `alpha`, `alphaOff` or `alphaMod` are blended with the white page by Poppler |

Other rules that were tried on the Windows pictures:

| Rule | One transform, not equal | Lists, not equal |
|---|---|---|
| Halves up (what PowerSharp did), no units | 138 | |
| Halves down, no units | 29 | |
| Halves to even, no units | 138 | |
| Units, also after every step of a list | 0 | 8 |
| Units before and after the list | 0 | 2 |

A plain `hslClr` without transforms is rounded to units too: with it 286 of 288 swatches of the macOS deck are equal (the other two have red 0 and green 255), without it 222.

## Spaces

`tools/calibration/SampleSwatches.cs` resolves each swatch with every candidate space and rounding and writes the errors of each channel as CSV. The spaces that PowerSharp uses are those of PowerPoint, on both decks:

| Transforms | Space that agrees in every swatch | Largest error, other space |
|---|---|---|
| `tint`, `shade`, `inv`, and the `red`, `green` and `blue` families | Linear | 73 to 120 |
| `gray` | Encoded | 73 |
| `comp`, `gamma`, `invGamma`, and the `hue`, `sat` and `lum` families | One space only | |

## The decks

- Windows: the corpus deck `team-authored/color-transforms` and its pictures. The tool takes the median of 3 by 3 pixels at the middle of each swatch:

  ```bash
  dotnet run -c Release tools/calibration/SampleSwatches.cs -- deck.pptx 1 slide1.png errors.csv
  ```

- macOS: `tools/calibration/WriteColorDeck.cs` writes the deck with the package builder of the tests, not with PowerSharp's writer. `corpus/calibration/color-transforms.pptx.manifest.json` lists its swatches;
  `corpus/calibration/color-transforms.powerpoint-macos.json` has the colors that were read from PowerPoint's pictures:

  ```bash
  dotnet run -c Release tools/calibration/WriteColorDeck.cs -- deck color-transforms.pptx corpus/calibration/color-transforms.pptx.manifest.json
  ```

`ColorTransformVisualTests` compares with the Windows pictures and asks for equal channels, `ColorCalibrationVisualTests` with the macOS colors and allows a difference of 1.
