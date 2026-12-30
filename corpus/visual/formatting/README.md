# Decks of fills, lines and effects

The decks of the comparison of chapter 10 with PowerPoint (RR-FMT-039). `FormattingReferenceDecks` in `tests/PowerSharp.Rendering.Tests/Visual/Formatting` makes those of the table, so none is stored; [generated-decks.json](../generated-decks.json) lists them and says how to record pictures. Each shape is compared alone.

| Deck | What it shows | Limit |
|---|---|---|
| `gradients` | 24 angles on three aspect ratios, scaled and not; turned and mirrored shapes; path gradients in five directions | SSIM 0.98 |
| `patterns` | The 54 patterns; some in other colors, on an ellipse and on a turned shape | SSIM 0.98 and 99 % equal pixels at 96 DPI |
| `patterns-300` | The same deck, drawn 4,000 pixels wide | SSIM 0.98 |
| `picture-fills` | Fill and source rectangles, tiles with every alignment, mirroring, offset and scale | SSIM 0.98 |
| `lines` | Dashes with each cap, compound lines, joins and miter limits, gradient lines | SSIM 0.98 |
| `effects` | Each effect over its parameters | SSIM 0.95 |

The pictures that PowerPoint for Windows drew of a deck are an archive of the corpus store. [generated-decks.json](../generated-decks.json) says how to record them, names the archive of each deck and says which shapes do not agree yet. `FormattingReferencePictureTests` checks that a picture exists for every shape of `gradients`, `picture-fills`, `lines` and `effects`.

`manifest.json` lists the decks that programs under `tools/corpus-decks` make.
