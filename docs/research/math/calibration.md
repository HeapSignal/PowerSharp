# Calibration of the spaces and letters of equations

This is the measurement for the open questions 4 and 5 of [spec 19](../../spec/19-math.md) (T19.21.02). PowerPoint for Windows 16.0 build 20729 drew all pictures on 2026-12-30, in Cambria Math.

## Method

`tests/PowerSharp.Rendering.Tests/Visual/Math/MathCalibrationTests.cs` builds a deck with 24 equations of 48 pt that have every pair of atom classes between letters, and compares the empty columns between the glyphs in PowerPoint's picture and in ours. The pictures have 300 dots an inch, so a pixel is 0.005 em. No space may differ by more than 0.02 em. The step `pictures` of `eng/windows/Run-WindowsTasks.ps1` repeats the comparison.

A second deck, made once, had each of 308 symbols between two letters H at 32 pt: the ASCII signs, the general punctuation and arrows in use, and the whole block Mathematical Operators except the large operators. The spaces on both sides were read in the same way, at 288 dots an inch.

## Upper-case Greek letters

Without a style they are italic. The row without a style is equal to the row of math italic letters (SSIM 0.994) and not to the upright one. This closes question 4; the calibration has used it since T19.21.01.

## Spaces between atoms

The table of section 6.6.2 holds. Of the 308 symbols, 291 have the spaces of their class in Unicode's `MathClass.txt`. These have not:

| Symbols | Class in Unicode | Spaces in PowerPoint | Class used |
|---|---|---|---|
| `/` `\` U+00D7 | Binary | none | Ord |
| `*` | Normal | medium on both sides | Bin |
| U+223A | Relation | medium on both sides | Bin |
| `!` | Closing | none before, thin after | Punct |
| U+203C | Normal | none before, thin after | Punct |
| U+223E, U+22B9, U+2605 | Binary | thick on both sides | Rel |
| U+2026 | Normal | thin on both sides | Inner |
| U+22EF | Relation | thin on both sides | Inner |

The solidus U+2215, the fraction slash U+2044 and U+2A2F keep the spaces of a binary operator, so `/` and U+00D7 are exceptions of the characters and not of the operations.

PowerPoint draws an apostrophe in an equation as a prime (U+2032), as it draws a hyphen as a minus sign.

Two small differences stay. Before about 20 ordinary symbols, such as `$`, `%`, U+221E and U+2032, PowerPoint puts 0.03 em less after an italic letter. The signs U+221A to U+221C as plain characters have another shape. Neither changes the class of a symbol.

## Measurements

The empty columns from left to right, in em.

| Equation | PowerPoint | PowerSharp |
|---|---|---|
| ord ord | 0.060 | 0.055 |
| ord bin ord | 0.355 0.325 | 0.355 0.325 |
| ord rel ord | 0.410 0.375 | 0.405 0.375 |
| ord punct ord | 0.070 0.240 | 0.075 0.240 |
| ord open ord close ord | 0.150 0.050 0.080 0.115 | 0.145 0.050 0.080 0.115 |
| unary | 0.100 | 0.100 |
| rel unary | 0.410 0.420 0.100 | 0.405 0.420 0.100 |
| open unary close | 0.090 0.100 0.075 | 0.090 0.105 0.075 |
| op ord | 0.090 0.080 0.230 | 0.090 0.080 0.230 |
| ord op ord | 0.275 0.090 0.080 0.230 | 0.270 0.090 0.075 0.230 |
| ord bigop ord | 0.260 0.280 | 0.240 0.280 |
| op open close | 0.090 0.080 0.125 0.050 0.080 | 0.090 0.080 0.125 0.045 0.080 |
| inner | 0.225 0.195 | 0.225 0.195 |
| bin inner | 0.355 0.295 | 0.350 0.290 |
| rel op | 0.410 0.400 0.090 0.080 0.230 | 0.405 0.395 0.090 0.080 0.230 |
| punct op | 0.070 0.260 0.090 0.080 0.230 | 0.070 0.260 0.090 0.080 0.230 |
| close bin | 0.050 0.080 0.380 0.320 | 0.050 0.080 0.385 0.325 |
| close rel | 0.045 0.080 0.435 0.375 | 0.045 0.075 0.435 0.375 |
| times | 0.150 0.115 | 0.150 0.115 |
| in | 0.410 0.375 | 0.410 0.375 |
| arrow | 0.395 0.365 | 0.390 0.365 |
| colon | 0.145 0.280 | 0.140 0.280 |
| script | 0.105 0.085 0.115 | 0.105 0.085 0.115 |
| factorial | 0.155 0.280 | 0.150 0.280 |
