# Legacy diagrams

Diagrams of Office 2003 and earlier are a `p:graphicFrame` with `com:legacyDrawing@spid` that names a VML group of the drawing part (spec 15 section 4.10).

| Corpus deck | Content | Made with |
|---|---|---|
| `team-authored/powersharp-legacy-diagrams-resaved` | The six kinds of `v:group@editas`, each with three circles | The markup of `MediaObjectDecks.LegacyDiagrams`, opened and saved again by PowerPoint 16.0 build 20729 |

PowerPoint keeps the kind and the frames, writes the VML again and adds `o:diagram` with a style and the bounds to each group. It cannot make such a diagram: `Shapes.AddDiagram` answers "The method or operation is not implemented" in builds 20625 and 20729, and no other source that ADR-0006 allows has one.

The tests write the markup by hand after ECMA-376 Part 4 (`v:group@editas`, `ST_EditAs`), see `tests/PowerSharp.Tests/Formats/Pptx/Objects/LegacyDiagramMappingTests.cs`.

A deck that a team member made with PowerPoint 2003 or earlier and saved as PPTX is still welcome: its diagrams have text, nodes and an `o:relationtable`.
