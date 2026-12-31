# Color and quick styles of SmartArt in pictures

All 38 color styles and 14 quick styles on a Basic Block List and an Organization Chart (T18.28.04, TR-SMA-006), a slide for each. `StyleMatrixVisualTests` makes four decks,
so there is no deck in this folder:

| Deck | Slides |
|---|---|
| `smartart-styles-colors-list`, `smartart-styles-colors-chart` | A slide for each member of `SmartArtColorStyle`, in its order |
| `smartart-styles-quick-list`, `smartart-styles-quick-chart` | A slide for each member of `SmartArtQuickStyle`, in its order, but Sunset Scene last. The pictures of PowerPoint for macOS are older than that slide, so slide 14 has none yet |

The diagrams have no drawing part. PowerPoint therefore lays them out and colors them itself, and our picture comes from our layout engine.

`tests/PowerSharp.Rendering.Tests/Visual/SmartArt/Expected/smartart-styles-*.png` are our own pictures with the fonts of the test set, all slides of a deck in one sheet. They show a change; they
do not say what PowerPoint does.

To make the pictures of PowerPoint, run the tests of the class with `POWERSHARP_VISUAL_OUT` set to a folder, which gets the decks, and let PowerPoint draw each slide at 1280 pixels.
Set `POWERSHARP_VISUAL_REFERENCE` to the folder with `<deck>/slide<n>.png` to compare them. `corpus/visual/generated-decks.json` says how a reference is recorded.

Measured with PowerPoint for macOS 16.118.1, whose PDF file was drawn by Poppler (limits: median 0.97, fifth percentile 0.93, fills 2):

| Deck | Median SSIM | Fifth percentile | Fills over the limit |
|---|---:|---:|---|
| `smartart-styles-colors-list` | 0.987 | 0.984 | none |
| `smartart-styles-colors-chart` | 0.990 | 0.987 | none |
| `smartart-styles-quick-list` | 0.977 | 0.934 | Moderate and Intense Effect 2.4, Flat Scene 2.1, Metallic Scene 2.6 |
| `smartart-styles-quick-chart` | 0.982 | 0.951 | Moderate and Intense Effect 2.4 |

Moderate and Intense Effect have a gradient of the theme. PowerPoint for macOS begins it with #295EB2, but a solid fill of the same accent has the color of the theme, #2D5BB0. That is only
its PDF output: in the pictures of PowerPoint for Windows the fills of both styles are within the limit.

The Windows PC makes its own decks in the step `smartart` of `eng/windows/Run-WindowsTasks.ps1`. `EveryStyle_LooksAsInPowerPointForWindows` compares those.
Measured with PowerPoint 16.0 for Windows (104 slides, no fill over the limit):

| Our picture from | Median SSIM | Fifth percentile |
|---|---:|---:|
| the drawing of the file | 0.9814 | 0.9519 |
| the layout engine | 0.9724 | 0.9518 |
