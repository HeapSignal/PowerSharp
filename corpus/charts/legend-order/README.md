# Order of the legend and of the drawing

Which entry comes first in a legend, and which series lies in front (T17.09.04, TR-CHR-024). [Spec 17 §6.4.1 and §6.12](../../../docs/spec/17-charts-rendering.md) have the rules. No deck of its own is needed: three decks of the [visual corpus](../README.md) have the same charts with the legend at three places, each with pictures of PowerPoint 16.0.

| Deck | Legend | Charts that are compared |
|---|---|---|
| `charts-default` | bottom | stacked and percent-stacked columns, bars, lines and areas, flat and 3D, and the combinations of the presets |
| `charts-axes` | top | the same; one combination has stacked columns and two groups of lines |
| `charts-labels` | right | the same; one combination has areas, columns and lines |

`tests/PowerSharp.Rendering.Tests/Visual/Charts/LegendOrderVisualTests.cs` compares the color of the key at each place of the legend, and looks in the plot areas for places where another series is in front than in PowerPoint's picture.

Trendlines have no picture here: no reference deck has a trendline and a legend. That their entries follow those of all series is a rule of spec 17 §6.4.1 with unit tests in `LegendItemOrderingTests`.

Author: PowerSharp team. License: CC0-1.0.
