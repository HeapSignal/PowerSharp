# Calibration of placeholders, path shades, compound lines and text lines

This report answers the open questions 1 to 4 of [spec 24](../spec/24-scene-construction.md) (T24.26.06): what the scene draws for empty placeholders, for the shaded paths of a preset, for compound lines, and for the lines under and through text.

## Method

`tests/PowerSharp.Rendering.Tests/Visual/Scene/CalibrationStudy.cs` builds a deck of four slides with PowerSharp: placeholders, one row of all five path fills for each of six colors, the five compound types at 6, 12 and 24 pt, and all lines of text. PowerPoint for Windows 16.0 build 20729 drew it on 2026-12-30 with `Slide.Export` at 8000 pixels, and each pixel of the reference is the mean of four, so that a pixel is 0.24 pt. The step `pictures` of `eng/windows/Run-WindowsTasks.ps1` repeats this.

The study reads the same column of pixels in both pictures and writes the height of each color from top to bottom in points, and the colors of the shades as they are. It fails when a shape has an SSIM below 0.95; the lowest is 0.9594 (`dottedHeavy` underline).

## Results

| Question | Chosen value | Evidence |
|---|---|---|
| 1. Empty placeholders | The fill and the outline are drawn, the prompt text is not | Both placeholders have the same bands in both pictures. A slide show in a window, on the same day, shows the empty one in the same way: filled, outlined, without the prompt |
| 2. Path shades | `darken` 102/255 and `darkenLess` 50/255 toward black, `lighten` and `lightenLess` the same toward white, on sRGB values | All 30 colors are equal to the last digit |
| 3. Compound lines | `dbl` 1 : 1 : 1, `thickThin` 3 : 1 : 1, `thinThick` 1 : 1 : 3, `tri` 1 : 1 : 2 : 1 : 1 | Every band is within one pixel (0.24 pt) at three widths |
| 4. Underlines and strikethrough | Position and thickness from the font, patterns of spec 12 section 6.15.1 | Every band is within two pixels |

The arrowheads were measured by T24.02.08 (spec 24 section 6.5.3), and 60 of them are compared by `arrowheads`.

One difference is known and kept. PowerPoint gives a wave a period of whole pixels (53, 40 and 26 pixels where 53.75, 40.25 and 26.83 are asked for), so the same text has other waves at another size. PowerSharp does not follow this, because its output does not depend on the resolution; the study leaves the three waves out of the score.

## Measurements

Heights in points and colors, from top to bottom.

| Shape | PowerPoint | PowerSharp |
|---|---|---|
| placeholder empty | 2.64 FFFFFF, 2.88 2060A0, 140.88 F4B183, 2.88 2060A0, 2.4 FFFFFF | 2.4 FFFFFF, 2.88 2060A0, 140.64 F4B183, 2.88 2060A0, 2.4 FFFFFF |
| placeholder with text | 2.64 FFFFFF, 2.88 2060A0, 74.88 F4B183, 2.88 2060A0, 2.4 FFFFFF | 2.4 FFFFFF, 2.88 2060A0, 74.64 F4B183, 2.88 2060A0, 2.4 FFFFFF |
| shades 1 | 698ED0 8FAADC 4472C4 294476 375C9E | 698ED0 8FAADC 4472C4 294476 375C9E |
| shades 2 | CC594C D98379 C03020 731D13 9A271A | CC594C D98379 C03020 731D13 9A271A |
| shades 3 | 8CBD6B A9CE91 70AD47 43682B 5A8B39 | 8CBD6B A9CE91 70AD47 43682B 5A8B39 |
| shades 4 | 999999 B3B3B3 808080 4D4D4D 676767 | 999999 B3B3B3 808080 4D4D4D 676767 |
| shades 5 | 4C4C4C 797979 202020 131313 1A1A1A | 4C4C4C 797979 202020 131313 1A1A1A |
| shades 6 | EDEDED F1F1F1 E8E8E8 8B8B8B BBBBBB | EDEDED F1F1F1 E8E8E8 8B8B8B BBBBBB |
| line Single 6 | 0.96 FFFFFF, 5.76 000000, 0.96 FFFFFF | 0.96 FFFFFF, 5.76 000000, 0.96 FFFFFF |
| line Single 12 | 8.16 000000 | 8.16 000000 |
| line Single 24 | 8.16 000000 | 8.16 000000 |
| line Double 6 | 0.96 FFFFFF, 1.92 000000, 1.68 FFFFFF, 1.92 000000, 1.2 FFFFFF | 0.96 FFFFFF, 1.68 000000, 1.68 FFFFFF, 1.92 000000, 0.96 FFFFFF |
| line Double 12 | 1.92 000000, 3.6 FFFFFF, 2.16 000000 | 1.92 000000, 3.84 FFFFFF, 2.16 000000 |
| line Double 24 | 7.92 FFFFFF | 7.92 FFFFFF |
| line ThickThin 6 | 1.2 FFFFFF, 3.6 000000, 1.2 FFFFFF, 1.2 000000, 0.96 FFFFFF | 0.96 FFFFFF, 3.36 000000, 0.96 FFFFFF, 0.96 000000, 0.96 FFFFFF |
| line ThickThin 12 | 5.28 000000, 2.16 FFFFFF | 5.28 000000, 2.16 FFFFFF |
| line ThickThin 24 | 6.48 000000, 1.44 FFFFFF | 6.48 000000, 1.44 FFFFFF |
| line ThinThick 6 | 0.96 FFFFFF, 0.96 000000, 0.96 FFFFFF, 3.36 000000, 0.96 FFFFFF | 0.96 FFFFFF, 0.96 000000, 0.96 FFFFFF, 3.36 000000, 0.96 FFFFFF |
| line ThinThick 12 | 0.48 000000, 2.4 FFFFFF, 5.28 000000 | 0.48 000000, 2.4 FFFFFF, 5.28 000000 |
| line ThinThick 24 | 1.68 FFFFFF, 6.48 000000 | 1.68 FFFFFF, 6.48 000000 |
| line Triple 6 | 0.96 FFFFFF, 0.96 000000, 0.72 FFFFFF, 1.68 000000, 0.72 FFFFFF, 0.96 000000, 1.2 FFFFFF | 0.96 FFFFFF, 0.72 000000, 0.72 FFFFFF, 1.68 000000, 0.96 FFFFFF, 0.96 000000, 0.96 FFFFFF |
| line Triple 12 | 1.92 FFFFFF, 3.6 000000, 1.92 FFFFFF | 1.92 FFFFFF, 3.84 000000, 1.92 FFFFFF |
| line Triple 24 | 7.92 000000 | 7.92 000000 |
| underline Words | 27.12 FFFFFF, 3.6 303038, 23.76 FFFFFF, 3.12 303038, 19.68 FFFFFF | 27.12 FFFFFF, 3.6 303038, 23.52 FFFFFF, 2.88 303038, 19.68 FFFFFF |
| underline Single | 27.12 FFFFFF, 3.6 303038, 23.76 FFFFFF, 3.12 303038, 19.68 FFFFFF | 27.12 FFFFFF, 3.6 303038, 23.52 FFFFFF, 2.88 303038, 19.68 FFFFFF |
| underline Double | 27.12 FFFFFF, 3.6 303038, 20.64 FFFFFF, 1.68 303038, 3.12 FFFFFF, 1.68 303038, 19.68 FFFFFF | 27.12 FFFFFF, 3.6 303038, 20.16 FFFFFF, 1.44 303038, 3.12 FFFFFF, 1.2 303038, 19.68 FFFFFF |
| underline Heavy | 27.12 FFFFFF, 3.6 303038, 20.64 FFFFFF, 4.8 303038, 21.36 FFFFFF | 27.12 FFFFFF, 3.6 303038, 20.4 FFFFFF, 4.56 303038, 21.36 FFFFFF |
| underline Dotted | 27.12 FFFFFF, 3.6 303038, 23.76 FFFFFF, 3.12 303038, 19.68 FFFFFF | 27.12 FFFFFF, 3.6 303038, 23.52 FFFFFF, 3.12 303038, 19.68 FFFFFF |
| underline DottedHeavy | 27.12 FFFFFF, 3.6 303038, 20.4 FFFFFF, 4.56 303038, 21.36 FFFFFF | 27.12 FFFFFF, 3.6 303038, 20.4 FFFFFF, 4.56 303038, 21.36 FFFFFF |
| underline Dash | 27.36 FFFFFF, 3.36 303038, 23.76 FFFFFF, 3.12 303038, 19.68 FFFFFF | 27.36 FFFFFF, 3.6 303038, 23.76 FFFFFF, 2.88 303038, 19.68 FFFFFF |
| underline DashHeavy | 27.36 FFFFFF, 3.6 303038, 20.64 FFFFFF, 4.8 303038, 21.36 FFFFFF | 27.36 FFFFFF, 3.6 303038, 20.4 FFFFFF, 4.56 303038, 21.36 FFFFFF |
| underline DashLong | 27.36 FFFFFF, 3.6 303038, 46.8 FFFFFF | 27.36 FFFFFF, 3.6 303038, 46.8 FFFFFF |
| underline DashLongHeavy | 27.12 FFFFFF, 3.6 303038, 46.8 FFFFFF | 27.12 FFFFFF, 3.6 303038, 46.56 FFFFFF |
| underline DotDash | 27.12 FFFFFF, 3.6 303038, 23.76 FFFFFF, 3.12 303038, 19.68 FFFFFF | 27.12 FFFFFF, 3.6 303038, 23.52 FFFFFF, 2.88 303038, 19.68 FFFFFF |
| underline DotDashHeavy | 27.12 FFFFFF, 3.6 303038, 20.64 FFFFFF, 4.8 303038, 21.36 FFFFFF | 27.12 FFFFFF, 3.6 303038, 20.16 FFFFFF, 4.8 303038, 21.12 FFFFFF |
| underline DotDotDash | 27.12 FFFFFF, 3.6 303038, 47.04 FFFFFF | 27.12 FFFFFF, 3.6 303038, 46.8 FFFFFF |
| underline DotDotDashHeavy | 27.12 FFFFFF, 3.6 303038, 46.8 FFFFFF | 27.12 FFFFFF, 3.6 303038, 46.8 FFFFFF |
| underline Wavy | 27.12 FFFFFF, 3.6 303038, 24 FFFFFF, 22.56 FFFFFF | 27.12 FFFFFF, 3.6 303038, 25.44 FFFFFF, 20.4 FFFFFF |
| underline WavyHeavy | 27.36 FFFFFF, 3.36 303038, 25.44 FFFFFF, 1.44 303038, 19.44 FFFFFF | 27.36 FFFFFF, 3.6 303038, 24.48 FFFFFF, 1.2 303038, 20.4 FFFFFF |
| underline WavyDouble | 27.36 FFFFFF, 3.6 303038, 21.12 FFFFFF, 0.48 CBCBCD, 2.88 FFFFFF, 22.08 FFFFFF | 27.36 FFFFFF, 3.6 303038, 22.8 FFFFFF, 2.4 FFFFFF, 20.16 FFFFFF |
| strike | 27.36 FFFFFF, 3.6 303038, 7.68 FFFFFF, 1.92 303038, 36.72 FFFFFF | 27.36 FFFFFF, 3.6 303038, 7.68 FFFFFF, 1.92 303038, 36.72 FFFFFF |
| double strike | 27.12 FFFFFF, 3.6 303038, 5.52 FFFFFF, 1.92 303038, 1.92 FFFFFF, 1.92 303038, 34.56 FFFFFF | 27.12 FFFFFF, 3.6 303038, 5.28 FFFFFF, 1.92 303038, 1.92 FFFFFF, 1.92 303038, 34.56 FFFFFF |
