# Writing SmartArt definitions

How the layouts, color styles and quick styles in `src/PowerSharp/SmartArt/Library` are made ([spec 18 §4.6](../spec/18-smartart.md#46-built-in-library), FR-SMA-090 to FR-SMA-102). Nothing is copied from Microsoft.

## The rule

PowerPoint adds its own definitions to every deck it saves that has a diagram. Those parts (`ppt/diagrams/layout*.xml`, `colors*.xml`, `quickStyle*.xml`) are Microsoft's text.

- Never open them, print them, or paste from them. Definitions on the web, in books and in the Office installation are off limits too.
- Never commit a deck that PowerPoint saved with a built-in diagram. It carries those parts.
- Allowed sources are ECMA-376, Microsoft's open specifications, and what PowerPoint does: the names, categories and identifiers it reports, and the shapes it draws for decks that we make.
- The drawing part (`drawing*.xml`) and the data model (`data*.xml`) describe what PowerPoint did with our diagram. Read those.
- The names of presentation points in a data model come from the layout definition. Do not record them and do not reuse them: a definition of ours has names of its own.

One program opens the definition parts: `tools/SmartArtIdentity/DefinitionHashes.cs`. It writes hashes and shows nothing. `ProvenanceTests` compares our definitions with them.

## Procedure

1. **Ask PowerPoint.** Write a deck with a diagram of our own text that names the built-in identifier and leaves the definition part out. PowerPoint then uses its own definition. The tools in `tools/SmartArtIdentity` write such decks.
2. **Let PowerPoint draw it.** Open the deck without a window, set `RemovePersonalInformation`, and save it under another name (`Save-Decks.ps1`). On macOS any script that opens the deck in PowerPoint and saves it as PPTX does the same; [PowerPoint for macOS](#powerpoint-for-macos) has the evidence. Directly after each run, before anything else reads the saved deck, write a copy without the parts `layout*.xml`, `colors*.xml` and `quickStyle*.xml` of PowerPoint, unread, and delete the original. Only the slide, the data and the drawing stay.
3. **Record the observations as data.** Read the drawing with the tool and commit the numbers, not the deck: `corpus/smartart/oracle/<family>/<Layout>.json` for layouts, `corpus/smartart/observations/colors.json` and `quickstyles.json` for styles. Vary one thing at a time: number of nodes, levels, text length, frame, direction, branch style.
4. **Work out the rule.** Find the ratios and the conditions that explain the numbers. Test an idea with a probe definition of your own, never by looking at theirs.
5. **Write the definition from an empty file**, with element names of our own and the provenance comment below.
6. **Compare in PowerPoint.** Write the same cases with our definition under another identifier (`--library`; it holds a part of the hash of the definition, because PowerPoint remembers a definition by its identifier for a while and would lay an older version out), let PowerPoint lay them out, and run the tool with `--check`. Every case must be equal: positions, sizes and connector paths within 2 EMU, colors, theme references, fonts and text properties exactly. Then export the slides of both decks as pictures from PowerPoint and compare the pixels, because the tool sees only what it reads: it found nothing when the elbows of a connector were wrong, and the pictures showed it.
7. **Add the entry** to `layouts.json` or `styles.json` with `definition` set and `status` `authored`. The status becomes `verified` when the engine of PowerSharp passes the same cases (TR-SMA-005).

The commands of steps 1 to 6 are at the top of each tool.

### PowerPoint for macOS

The layouts of 2026-12-28 were measured with PowerPoint for macOS 16.118.1 (bundle version 16.118.26121929). It writes a drawing part as PowerPoint for Windows does, and its positions for Basic Process with three nodes are those of Windows build 20625, with a difference of 0 EMU for every shape. One deck can hold the cases of several layouts. Keep it to about 40 slides: PowerPoint hung once after it closed a deck of 90. The oracle files name the platform and the version.

- The decks for step 1 carry a style, a color style and a data part of our own. Only the definition of the layout is missing, which the validator reports as the warnings PS1801 and PS1809 and not as an error.
- PowerPoint gives our definitions the positions of its own layouts within these distances, in EMU, over all oracle cases (91,440 EMU is the tolerance of TR-SMA-005 in a frame of 6096000 x 4064000):

| Largest difference | Layouts |
|---|---|
| 0 to 4 | Picture Caption List, Table List, Hierarchy List, Hierarchy, Horizontal Hierarchy, Stacked List, Vertical Box List, Basic Matrix, Titled Matrix, Basic Cycle, Text Cycle, Linear Venn, Basic Venn, Basic Target, Basic Bending Process, Basic Timeline, Basic Pyramid, Inverted Pyramid |
| up to 5,000 | Lined List 2,183; Step Up Process 4,610 |
| up to 33,000 | Basic Radial 22,093; Name and Title Organization Chart 24,593; Vertical Process 31,750; Horizontal Bullet List 32,460 |
| more | Captioned Pictures 79,971 (12 nodes); Continuous Block Process 80,851 (long texts); Accent Process 149,651 (3 nodes in a wide frame, tolerance there 164,592) |

  Font sizes are equal, except by 1 point in Basic Radial and in Name and Title Organization Chart with long texts, and in the arrows of Accent Process.

- The table is about shapes and font sizes. The tests of the engine also compare the room that the margins leave the text; that found the margins of reversed Basic Target, which are mirrored too.
- Pictures move nothing: Picture Caption List and Captioned Pictures with 1, 3 and 7 nodes, in a wide frame and with bullets had the same shapes, to the EMU, with a picture in every placeholder (34 pictures) as without. So one oracle file serves both cases, and `PictureLayoutTests` lays the cases out both ways.
- Files that PowerPoint saves hold the name of the account. They stay outside of Git.

### What PowerPoint is strict about

PowerPoint does not report an invalid definition. It lays the diagram out as Basic Block List, which looks like a wrong definition. Look for these first:

- Two layout nodes, loops, `choose` or `if` elements with one name, even in different branches of a `choose`, or a loop with the name of a layout node.
- A layout node without an `alg`.
- An `if` whose `val` the schema type `ST_FunctionValue` does not allow.
- A constraint that refers to a value of another node which no earlier constraint of the same list sets.
- A `schemeClr` with a value that is no scheme color.
- A constraint of a layout node for its own `w` that refers to its own `w`.
- `pyraLvlNode`, `pyraAcctBkgdNode` or `pyraAcctTxNode` in a `pyra` algorithm: every definition of ours with one of them was refused, about 35 variants on macOS. The other parameters of `pyra` are accepted. What PowerPoint misses is not known. The definitions of Basic Pyramid and Inverted Pyramid do without them: the notes of a level stand in a rectangle behind the pyramid, where PowerPoint's own layouts have a background with one slanted side, and the oracle has only cases without notes.

`AcceptedByPowerPointTests` finds the first three in every layout of the library. The other two show only in step 6.

## Provenance comment

Every XML file of the library starts with this comment, directly after the XML declaration:

```xml
<!--
  PowerSharp layout BasicProcess. Licensed under the MIT license.
  Author: PowerSharp team. Date: 2026-12-22.
  Observations: corpus/smartart/oracle/process/BasicProcess.json.
  Written from the positions PowerPoint gives its shapes, not from a definition of Microsoft (docs/smartart/authoring.md).
-->
```

| Line | Content |
|---|---|
| 1 | `layout`, `color style` or `quick style`, and the enumeration member, which is also the file name |
| 2 | The author and the date of the last change to the content |
| 3 | The observation file, which must exist |
| 4 | The statement of origin; a style says "Written from what PowerPoint draws" |

`ProvenanceTests` checks it in every embedded resource. The loader drops comments, so it does not reach the decks of users.

## Review checklist

Copy this list into every pull request that adds or changes a file of the library. The author answers each point; the reviewer checks it.

- [ ] The author has not seen Microsoft's definition of this entry, in a deck, in a program or on the web. If the author has, somebody else writes it.
- [ ] The provenance comment is complete, and the observation file is in the same pull request or already there.
- [ ] The observation file was written by the tool from decks that the team made, and it names the PowerPoint build.
- [ ] The names of layout nodes, loops and conditions are ours.
- [ ] The title is the one PowerPoint reports. The description is empty: PowerPoint's description is Microsoft's text.
- [ ] No deck, drawing or definition that PowerPoint saved is in the pull request.
- [ ] `--check` ran on decks with our definition, and its last line is in the pull request. The pictures that PowerPoint exports of both decks are equal.
- [ ] `ProvenanceTests` pass, and `definition-hashes.json` covers the identifier.
- [ ] `Validate()` finds nothing, and the definition is read in less than 1 ms after warm-up (NFR-SMA-005). `OrganizationChart` takes about 3 ms, because it repeats its units for each branch style and level.
- [ ] The difference from PowerPoint, if any, is stated in the pull request and in the engine notes.

## Observed facts that definitions rely on

Measured with PowerPoint 16.0 build 20625, unless the row says something else. [engine-notes.md](engine-notes.md) has what matters to the engine.

| Fact | Measured with |
|---|---|
| A definition of ours under a built-in identifier is used as it is. PowerPoint then reports and saves the identifier with the suffix `#1`. | All five layouts, a color style and a quick style |
| When a definition part is missing, PowerPoint uses its own for the identifier in the data model. Identifiers are case-sensitive; an unknown one gives Basic Block List. | 146 identifiers |
| A row (`lin`) that has to shrink in both directions needs `fallback` `2D`; without it only the length shrinks and the other side is cut. | macOS 16.118.1: Linear Venn, Stacked List |
| A hidden text item goes into the visible shape before it that shows the same nodes. That shape gets the text and keeps its geometry. | macOS 16.118.1: Titled Matrix, Basic Venn, Accent Process |
| PowerPoint 16.0 build 20625 has no quick style `3d8` (Sunset Scene) and draws `simple1` for it. | Quick-style deck |
