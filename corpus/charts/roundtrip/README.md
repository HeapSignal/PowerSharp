# Round trips of charts

Which charts the round-trip suites load and save (T16.02.01, TR-CHM-001). [Spec 16](../../../docs/spec/16-charts-model-data.md) has the features.

`manifest.json` lists every deck with charts: those of the corpus store that PowerPoint 16.0 saved, and the decks that `tests/PowerSharp.Conformance/Charts/ChartDecks.cs` makes, whose IDs start with `generated/`. Each entry has the ID, the SHA-256 of a file of the store, the license, the producer and the chart parts, grouped by their tags:

| Tag | What the chart has |
|---|---|
| `preset:<type>` | the type that the model finds |
| `layout:<id>` | a series of an extended chart |
| `ext:<element>` | an extension of table 5.9 of spec 16; `ext:other` is any other |
| `user-shape:<element>` | a kind of shape or anchor in the drawing of the chart |
| `workbook:<extension>`, `link:<kind>` | an embedded or a linked workbook; `workbook:none` has neither |
| `style-parts` | a part for the style and one for its colors |
| `shared:<kind>` | a part that two charts use |
| `strict` | the Strict form of the package |

The tags are read from the markup without the library, but for the preset. A test fails when a tag of the table has no chart, and when a file has other tags than the manifest.

To write the manifest again after a change of the store or of the decks:

```bash
POWERSHARP_UPDATE_SNAPSHOTS=1 dotnet test tests/PowerSharp.Conformance --filter FullyQualifiedName~TheManifest_HasEveryFeature
```

## Files of another producer

[tests/PowerSharp.Conformance/Charts/LibreOffice](../../../tests/PowerSharp.Conformance/Charts/LibreOffice) has the chart parts, the style and the colors as LibreOffice 26.8.4.1 wrote them: five decks of the corpus store (`charts-default`, `charts-bar-line-area`, `charts-pie-xy-stock-surface`, `chart-extensions` and `chartex-regionmap`) were loaded and saved with `soffice --headless --convert-to pptx`, and one chart part of each kind was taken from the results. The workbooks and slides are not kept.

Two whole files are in the corpus store: `libreoffice/charts-default-libreoffice` and `libreoffice/chart-extensions-libreoffice`, which are `charts-default` and `chart-extensions` as LibreOffice 26.8.3.1 for Windows saved them with the same command. LibreOffice leaves out the workbooks. When their parts are written from the model, two things differ, as the spec says: the third axis of a 3D line chart, which LibreOffice writes as a second category axis, becomes the series axis with the same ID (PS1604), and a `c:dPt` with nothing but its index goes (SR-CHM-050).

No file of a further producer is here.

## Strict files, user shapes and links of PowerPoint

PowerPoint 16.0 build 20729 for Windows saved three decks twice, as a presentation and as a Strict one (`-strict`), with [eng/windows](../../../docs/dev/windows-tasks.md):

| Deck | Charts |
|---|---|
| `powerpoint-chart-user-shapes` | six, each with a rectangle with text, a line and an oval that were drawn into the chart |
| `powerpoint-chart-links` | three of Excel, pasted with a link to the workbook. The link names a folder of the public account, and the workbook is gone |
| `powerpoint-chart-calibration-extended` | seven extended charts of PowerSharp that PowerPoint opened and saved |

`ChartDecks.cs` has what PowerPoint did not write there, such as groups, pictures and absolute anchors among the user shapes and links of the kind `package`, as markup written from the standards.

Author: PowerSharp team. License: CC0-1.0.
