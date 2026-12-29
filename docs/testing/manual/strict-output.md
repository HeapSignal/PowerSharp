# Strict output in PowerPoint

Checks that PowerPoint opens the Strict files that PowerSharp writes without a repair (FR-PPTX-186; T21.07.05). The scripts of the procedure need Windows with PowerPoint installed; a run on macOS opens the same files one by one.

## What is automated

`StrictAcceptanceTests` in `tests/PowerSharp.Conformance` saves the decks that are built in the tests and every corpus file of the PPTX family that is neither hostile nor
malformed as Strict, each in its own format, with no other option. Every part must be valid against the Strict schemas of ISO/IEC 29500-1 and the extension schemas of [MS-PPTX]
and [MS-ODRAWXML], apart from errors that the input has already and from the [percentages of charts](#percentages-of-charts), and the file must load again as Strict without a repair that the input does
not need.
`StrictSchemaTests` does the same with every part written from the model.

A valid file can still be refused: the graphic-data URI of an OLE object that the run of 2026-12-22 found is allowed by the schema. So the run below is needed too.

## Procedure

Follow [the acceptance run](powerpoint-acceptance.md); its files of the kind `strict` are the Strict outputs. Record the run below with the date, the PowerPoint version and build, the number
of Strict files and every exception.

## Runs

### 2026-12-22, PowerPoint 16.0 build 20625

The Strict outputs of the 63 decks of that [acceptance run](powerpoint-acceptance.md#runs) were opened by the script, without a repair except for the two decks that PowerPoint refuses as they
are.

### 2026-12-28 and 2026-12-29, PowerPoint for macOS 16.118.1 (build 16.118.26121929)

The run after the changes of 2026-12-23, when the corpus had grown and Strict output got more percent strings: `cs:defRPr` of chart styles and the extension vocabularies (`a14`, `a3danim`, `psuz`), besides the values of `m:val`. Commit
260afd2e3 plus the changes that this run led to; one deck a call.

| Decks | Number | Result |
|---|---|---|
| Strict outputs of corpus decks without charts | 106 | All opened without a question |
| Strict outputs of corpus decks with charts, 7 of them with percentages of the ten elements below | 16 | All opened without a question with integers; with percent strings PowerPoint offered to repair the first deck, `animations-chart-builds`, and no other was tried |
| `charts-strict` of `FeatureDecks`, with all ten elements | 1 | Opened without a question |

What PowerPoint saved from 104 of the 106 decks was compared with what it saved from their Transitional output; `conformance-drawing-strict` and `conformance-guides-strict` have none in this run. The pairs are equal but for a color
position of 25.098%, which the Strict type rounds to 25.1% (`ppt-shape-formats-converted`), and a second file of the same picture (`summary-zoom`). Every percentage of the charts came back. PowerPoint for macOS drops embedded fonts when it saves, also those of its own decks.

Not covered: PowerPoint for Windows; decks with web links, linked files, passwords, macros or ActiveX controls, which bring up a notice of their own; decks with more than 40 slides; the region map chart.

## Percentages of charts

The one place where Strict output differs from the Strict schema on purpose. The schema of ISO/IEC 29500-1 has only a percent string (`150%`) for ten values of charts: `c:bubbleScale`, `c:depthPercent`, `c:gapDepth`, `c:gapWidth`,
`c:hPercent`, `c:holeSize`, `c:lblOffset`, `c:overlap`, `c:secondPieSize` and `c:thickness`.

- **Refused:** PowerPoint for macOS 16.118.1 offers to repair a Strict deck with `c:gapWidth val="150%"` and `c:lblOffset val="100%"`. The same file with `150` and `100` opens, and nothing else was changed.
- **Opened:** all ten as integers, and PowerPoint kept each value when it saved. Whether it refuses the percent string of the other eight, too, was not tried one by one. The percent strings of the other vocabularies (`a:`, `p:`) open.
- **Written:** integers in both conformance classes, by every save that writes a chart from the model. A chart that nobody changed keeps the form it has, unless `PptxSaveOptions.ForceRewrite` is set. The schema tests put the percent sign back for exactly these ten (`StrictChartPercentages`), so everything else is still checked against the schema.
- **Read:** both forms in files of both classes (`ChartPercentageFormTests`). A part of a loaded file that nobody changed is copied with the form it has.
- **Not known:** how PowerPoint itself writes these values. None of the Strict files of PowerPoint in the corpus has a chart.
- **Still to measure:** PowerPoint for Windows. The run of 2026-12-22 says nothing about it: none of the 84 PPTX decks of the corpus of that day that are still cached has a chart part. Open a Strict deck with a bar chart once with percent strings and once with integers, and save a deck with a chart as "Strict Open XML Presentation".
