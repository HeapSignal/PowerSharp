# SmartArt engine observations

Small diagrams that show how PowerPoint evaluates constraints and rules and what its algorithms do ([engine notes](../../../docs/smartart/engine-notes.md#layout-of-the-diagram)). The layout definitions are ours, written from ECMA-376 part 1 clause 21.4. The files have the form of [corpus/smartart/units](../units/README.md), and the same tool makes the decks again.

The classes under `tests/PowerSharp.Rendering.Tests/SmartArt` lay every case out and compare it with the shapes (TR-SMA-005). Cases in which PowerSharp is different are not here; the engine notes list them. `hierarchy.json` has the hierarchies and their connectors, `routing.json` the connectors in other layouts and `text.json` the place, the format and the fitting of text.

`macos.json` was measured with PowerPoint for macOS 16.118.1 while the layouts of the 1.0 subset were written; the field `producer` of each file names the version.

`windows.json` was measured with PowerPoint for Windows 16.0.20729: references by kind, sizes that a line cuts, containers without a size, connectors on a circle, and rows in rows.
