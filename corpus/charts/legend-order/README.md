# Order of the legend and of the drawing

Which entry comes first in a legend, and which series lies in front (T17.09.04, TR-CHR-024). [Spec 17 §6.4.1 and §6.12](../../../docs/spec/17-charts-rendering.md) have the rules. `tests/PowerSharp.Rendering.Tests/Visual/Charts/LegendOrderVisualTests.cs` compares PowerSharp with the pictures.

## Pictures of PowerPoint for Windows

Three decks of the [visual corpus](../README.md) have the same charts with the legend at three places, each with pictures of PowerPoint 16.0.

| Deck | Legend | Charts that are compared |
|---|---|---|
| `charts-default` | bottom | stacked and percent-stacked columns, bars, lines and areas, flat and 3D, and the combinations of the presets |
| `charts-axes` | top | the same; one combination has stacked columns and two groups of lines |
| `charts-labels` | right | the same; one combination has areas, columns and lines |

The tests compare the color of the key at each place of the legend, and look in the plot areas for places where another series is in front than in PowerPoint's picture. These charts have no trendlines, and no chart has a kind on the secondary axes that belongs under one on the primary axes.

## Pictures of PowerPoint for macOS

`legend_order.py` writes two decks for what is missing above, and reads the order from the PDF files of PowerPoint into `manifest.json`. Recorded on 2026-12-29 with PowerPoint 16.118.1 for macOS 27.3.1; Poppler 26.08.0 drew the pictures. The decks and the pictures are in the corpus store (`team-authored/legend-order`, `team-authored/drawing-order` and the same names with `-reference`).

| Deck | Charts |
|---|---|
| `legend-order` | 36: trendlines on columns, bars, lines, points and combinations, combinations, stacked and percent-stacked charts, series whose place in the file is not that of `c:order`; each with the legend at the right, the top and the bottom |
| `drawing-order` | 22: series of one and of several kinds on one and on two axes, series whose place in the file is not that of `c:order`, error bars, trendlines, drop lines, thick axes |

What is the same in PowerSharp:

- Section 6.4.1 holds for the legends. Trendlines come after all series, in the order of the groups and their series. They are not reversed where the bars are.
- On the same axes, areas are under columns and columns under lines, whatever the order of the groups is in the file.
- Of two groups of the same kind, the one on the secondary axes is in front.
- Error bars of columns are in front of all columns of their group and behind the lines of a later group.
- Trendlines are in front of all series, also of later groups, and in front of error bars.
- Drop lines are in front of the lines, and the axes in front of the columns.

What differs has the value of PowerSharp as `ours` in the manifest, and the tests check both sides:

| Case | PowerPoint for macOS | PowerSharp |
|---|---|---|
| Place of a series in the file against `c:order` | The file decides about the legend, the columns side by side and what is in front | `c:order` decides. PowerPoint 16.0 build 20625 for Windows was measured to do so in the legend (`legend-idx-order` in [the notes](../../../docs/notes/chart-observations.md)) |
| Lines on the primary axes with columns or areas on the secondary ones, and columns with areas on the secondary ones | The kind decides: the lines are in front | The axes decide: the secondary group is in front. **PowerPoint for Windows was not measured here.** As the row above shows, the order of PowerPoint for macOS does not prove that of Windows |
| A group that comes first in the file on the second pair of axes | The other group is on the primary axes: the first pair of axes decides | The first group in the file decides which axes are primary (spec 16 section 6.5). Not measured on Windows |

Author: PowerSharp team. License: CC0-1.0.
