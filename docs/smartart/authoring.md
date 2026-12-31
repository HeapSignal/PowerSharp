# Writing SmartArt definitions

How the layouts, color styles and quick styles in `src/PowerSharp/SmartArt/Library` are made ([spec 18 §4.6](../spec/18-smartart.md#46-built-in-library), FR-SMA-090 to FR-SMA-102). The rule comes from [ADR-0006](../spec/adr/0006-public-sources.md): every definition is written by the PowerSharp team. Nothing is copied from Microsoft.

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
| 0 to 4 | Picture Caption List, Table List, Hierarchy List, Hierarchy, Horizontal Hierarchy, Stacked List, Vertical Box List, Basic Matrix, Titled Matrix, Basic Cycle, Text Cycle, Linear Venn, Basic Venn, Basic Target, Basic Bending Process, Basic Timeline, Basic Pyramid, Inverted Pyramid, Bending Picture Caption, Bending Picture Caption List, Continuous Picture List, Horizontal Picture List, Picture Lineup, Increasing Circle Process, Pie Process, Segmented Process, Upward Arrow, Arrow Ribbon, Equation, Vertical Equation, Block Cycle, Nondirectional Cycle, Continuous Cycle, Cycle Matrix, Gear, Chevron List, Grouped List, Reverse List, Target List, Trapezoid List, Vertical Arrow List, Vertical Block List, Closed Chevron Process, Descending Process, Circle Accent Timeline 23,577 (reversed, else 926), Snapshot Picture List, Title Picture Lineup, Titled Picture Accent List, else 14,180 and 39,757) |
| up to 6,000 | Radial Cluster 4,164 (two children with three levels, else 2,114); Multidirectional Cycle 19; Segmented Cycle 124; Circular Bending Process 137; Alternating Flow 137; Vertical Accent List 461; Increasing Arrows Process 1,602; Radial Cycle 1,743; Lined List 2,183; Alternating Picture Circles 2,520; Vertical Curved List 2,949; Picture Accent Process 2,976; Phased Process 3,163; Process List 3,969; Step Up Process 4,610; Vertical Picture List 4,822; Square Accent List 4,954; Bending Picture Semi-Transparent Text 5,098; Process Arrows 5,532; Detailed Process 5,954 |
| up to 33,000 | Bending Picture Accent List 6,658; Staggered Process 6,782; Picture Grid 9,649; Random to Result Process about 10,000; Descending Block List 10,547; Picture Accent Blocks 10,732; Framed Text Picture 10,893; Picture Strips 12,537 (wide frames, else 1); Circle Arrow Process 13,752; Bubble Picture List 14,305; Vertical Bending Process 15,564; Ascending Picture Accent Process 16,474; Nested Target up to 20,000; Vertical Picture Accent List 20,714; Hexagon Cluster 20,798; Repeating Bending Process 20,826; Basic Radial 22,093; Name and Title Organization Chart 24,593; Bending Picture Blocks 25,773; Alternating Picture Blocks 27,727; Vertical Circle List 29,974 (long texts); Continuous Arrow Process 31,500; Vertical Process 31,750; Step Down Process 31,818; Horizontal Bullet List 32,460 |
| more | Spiral Picture 37,127 (long texts, else 16,878); Sub-Step Process 45,699; Picture Accent List 49,690; Titled Picture Blocks 60,388 (reversed, else 16,457); Vertical Chevron List 70,845 (3 nodes in a tall frame); Captioned Pictures 79,971 (12 nodes); Continuous Block Process 80,851 (long texts); Accent Process 149,651 (3 nodes in a wide frame, tolerance there 164,592); Accented Picture 101,125 and Circular Picture Callout 142,950 (wide frames, tolerance there 164,592; Diverging Radial 48,178; Labeled Hierarchy 83,861; Table Hierarchy within the tolerance |

  Font sizes are equal, except by 1 or 2 points in Table Hierarchy with three children in a wide frame and with four levels, by 1 point in the bands of Labeled Hierarchy, by 1 point in Basic Radial, in Converging Radial with 3 nodes, in Pyramid List in a tall frame and in Name and Title Organization Chart with long texts, in the arrows of Accent Process, in Vertical Chevron List with 7 nodes in a tall frame, in the notes of Vertical Circle List in a wide frame, in Hexagon Cluster with 2 nodes in a wide frame, in Circular Bending Process with 2 nodes in a tall frame, in reversed Circle Accent Timeline with 7 nodes, in Bubble Picture List with 7 nodes, in Circular Picture Callout with notes at two nodes, in Ascending Picture Accent Process with 5 nodes and with notes in a wide frame, in reversed Titled Picture Blocks, and in Vertical Picture Accent List in a wide frame. The empty equal sign of Equation and the empty arrow of Vertical Equation have another font size, which nothing shows. The insets of Upward Arrow differ by a few EMU, and rotations in Sub-Step Process by about 0.0002 degrees; the angles of the arrows in Segmented Cycle and Gear differ by up to 0.01 degrees.

- The table is about shapes and font sizes. The tests of the engine also compare the room that the margins leave the text; that found the margins of reversed Basic Target, which are mirrored too.
- `--check` compares neither fills nor text colors. Compare those in the two saved decks too, in the drawing parts or in pictures. It found a hidden text shape that our definition drew with a fill (Target List, Descending Block List, Detailed Process: the notes, `noFill` in the drawing) and white text in place of black (Reverse List).
- PowerPoint shows texts of a reversed Basic Pie and of a reversed Segmented Pyramid twice: in the shape and in its mirror image. Our definitions show every text once, at the mirrored place. The oracle files of these two therefore have no reversed case, and nothing compares that direction with PowerPoint.
- Radial Cluster has tables for its third level: size and distance by the number of branches (up to 7), the place and the number of children. They are measured for 1 to 6 and 8 children; 7 children get the sizes of 8. A fourth level is text in the shapes of the third.
- Diverging Radial agrees in 87 of 99 measured cases, 31 of which are in the oracle file. The others have very long texts, or 18 and more nodes, and are up to 3.9 % of the frame and 3 points away.
- Labeled Hierarchy agrees in all 23 cases of the oracle file. Of 13 further ones 9 differ, by up to 8 % of the frame: where a tree with children has more labels than bands fit, PowerPoint makes only the bands smaller, ours the tree with them; and a tree of one box with several labels in frames that are not 3:2.
- PowerPoint for macOS 16.118.1 does not know the identifier of Picture Organization Chart that the catalog has and lays it out as Basic Block List. It was measured with PowerPoint for Windows (build 20729, 2026-12-31): the boxes and connectors of all 49 cases are those of Organization Chart, each box has a picture of 30 % by 80 % at 5 % and 10 %, and the left margin of the text is 1.05 times the width. Our definition differs by 1 EMU at most, and the pictures of all 82 slides are equal.
- Sub-Step Process was written with a negative space at the end of its row, and PowerPoint for macOS 16.118.1 gave it the places of the original. PowerPoint for Windows 16.0.20729 makes it narrower, because it counts such a space differently, so the last column has a width of its own instead. All 23 cases are now within 3,969 EMU there, and all but the one with a single node within 76 EMU. The 17 other definitions with a negative space were drawn on Windows too: 402 of 407 cases agree within 70,845 EMU, and five have other margins of a text (Circle Accent Timeline, Step Down Process, Vertical Chevron List, Vertical Circle List). The remaining definitions were not drawn on Windows. Give PowerPoint a few layouts at a time; it did not save all 135 in one deck within eight minutes.
- Pictures move nothing: Picture Caption List and Captioned Pictures with 1, 3 and 7 nodes, in a wide frame and with bullets had the same shapes, to the EMU, with a picture in every placeholder (34 pictures) as without. So one oracle file serves both cases, and `PictureLayoutTests` lays the cases out both ways.
- `--check` compares neither fills nor the color of texts, and a drawing does not say the latter. The pictures of step 6 found both: a text shape that needs `hideGeom` (Arrow Ribbon), and a text shape with `hideGeom` that had no style label, so its text was white in place of black (Process Arrows, Phased Process). Give it the label of the shape that it belongs to.
- Files that PowerPoint saves hold the name of the account. They stay outside of Git.

### What PowerPoint is strict about

PowerPoint does not report an invalid definition. It lays the diagram out as Basic Block List, which looks like a wrong definition. Look for these first:

- Two layout nodes, loops, `choose` or `if` elements with one name, even in different branches of a `choose` (a node whose parameters depend on the direction needs two names), or a loop with the name of a layout node.
- A layout node without an `alg`.
- An `if` whose `val` the schema type `ST_FunctionValue` does not allow.
- A constraint that refers to a value of another node which no earlier constraint of the same list sets.
- A `schemeClr` with a value that is no scheme color.
- A `choose` around the algorithm of the root with `cycle` in one branch and `composite` in another (macOS 16.118.1, Radial Cycle).
- A constraint of a layout node for its own `w` that refers to its own `w`.
- `sp` that refers to a node with `refFor="des"`, and a size constraint for `ptType="node"` in the `snake` layouts that were tried (macOS 16.118.1).
- A `lin` container that sets the `h` of a child from the `primFontSz` of another child. The same constraint for `des` at the root is accepted (macOS 16.118.1, Vertical Circle List).
- `vertAlign` on `hierChild` is accepted by PowerPoint, but it is no parameter of that algorithm, and `Validate()` reports it. A `lin` with `vertAlign` around the hierarchy does the same (Square Accent List).
- `pyraLvlNode`, `pyraAcctBkgdNode` or `pyraAcctTxNode` in a `pyra` algorithm: every definition of ours with one of them was refused, about 35 variants on macOS. The other parameters of `pyra` are accepted. What PowerPoint misses is not known. The definitions of Basic Pyramid and Inverted Pyramid do without them: the notes of a level stand in a rectangle behind the pyramid, where PowerPoint's own layouts have a background with one slanted side, and the oracle has only cases without notes.

- A constraint with `for="des"` in a container inside the root, declared in a branch of a `choose` (macOS 16.118.1, Continuous Arrow Process).
- `chOrder="t"` on another layout node than the root is accepted but gives another order than on the root (macOS 16.118.1).
- A definition whose rules grow without an end keeps PowerPoint busy: it opens the deck and never saves it.
- A `w` that an ancestor sets for the child of a `composite`, together with a `w` in the list of that `composite`, when the `composite` has no width of its own.

These things PowerPoint accepts, but they do not do what the text of the definition suggests (macOS 16.118.1):

- An `lte` or `gte` constraint on a size does not reach the constraints that refer to that size. Give the other size its own bound (Alternating Flow: `h` refers to `h` and has an `lte`, instead of referring to the bounded `w`).
- `lte` and `gte` on `wOff` do nothing, and `l` does not follow from `r` and `w` when another constraint refers to it.
- For a height that follows the font size and that a rule makes grow, write two constraints: one with the reference and one with only `op="equ"`. Both in one stop the growth. Another shape follows the grown height with `refType="h"`, `op="equ"` and `fact` (Continuous Arrow Process).
- `op="equ"` on the `h` of a node with `refType="h"` of a node before it in the tree gives it the height that the other one was drawn with, also when only the container of that one made it smaller. Both are one group from then on: when the second does not fit, the first gets smaller too. A reference without `op`, or to a node that comes later, gets the declared height (Labeled Hierarchy: the bands behind a tree).
- A negative `sp` before the first child of a `lin` moves nothing. In a `lin` `fromB` with `vertAlign` `t` a gap after the last child stands above it.
- A `lin` puts its children one after the other by their content, not by their boxes: with a negative `hOff` in a `composite` they come closer.
- A `composite` whose own list refers to its `w` for the `h` of a child gave that child the height 0, and a `ctrY` for it was wrong. Declare `w` and `h` in the container above (Radial Cluster).
- A font size of several hundred points as a measure, with a rule that makes it smaller step by step, makes PowerPoint stop answering. Do not do it. Try every new kind of rule with one diagram.
- A `w` rule with a value on a text in a `cycle` tries 32 steps between the width and the value, and `lte` limits only the width that is drawn. Rules of the `cycle` itself for its children never run (Diverging Radial).
- A `w` rule of a `lin` for one child was not used: the whole row was scaled (Continuous Arrow Process).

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
| `w` and `h` of a shape with `rot` 90 or 270 are those of the upright box that is seen. | macOS 16.118.1: Picture Accent List |
| A `lin` centers the content of each child, not its box. An `sp` child without a shape and with the size of the box keeps the box in its place. | macOS 16.118.1: Horizontal Picture List, Alternating Picture Circles |
| A constraint that refers to an item whose size has a bound (`lte`) sees the size before the bound, unless the bounded item comes first in the tree. An invisible first item with the bounded size gives all others a unit to refer to. | macOS 16.118.1: Bubble Picture List, Circular Picture Callout |
| A text that grows in a `composite` scales the whole `composite`. In a `lin` of its own, from its start to the edge of the frame, it grows alone. | macOS 16.118.1: Circular Picture Callout, Accented Picture |
| One item must not have two `equ` constraints for the same font size, one with a value and one that refers to another item. PowerPoint then does not lay the definition out: it draws one plain shape for each node. | macOS 16.118.1: Snapshot Picture List |
| Names of `layoutNode`, `if`, `else`, `choose` and `forEach` are unique together, also over the branches of a `choose`: a second `layoutNode` with the name of another, or an `else` with the name of a `layoutNode`, makes PowerPoint draw one plain shape for each node. | macOS 16.118.1: Spiral Picture |
| A `layoutNode` gets one `constrLst`. A list and a `choose` beside it whose branch has another list make PowerPoint draw one plain shape for each node; write the whole list into each branch. | macOS 16.118.1: Horizontal Labeled Hierarchy |
| Alignment of paragraphs that `stBulletLvl` makes bullets comes from `shpTxLTRAlignCh`, not from `parTxLTRAlign`. | macOS 16.118.1: Ascending Picture Accent Process |
| In a row with `fallback` `2D` the widths of what is in a child belong to the constraints of that child; set by the row with `for="des"` they stay unscaled. | macOS 16.118.1: Titled Picture Accent List |
| A text in a `composite` with `l` at the `r` of another item and `r` at the edge, but without `w`, counted with the whole width, and the content was scaled. With `w` and `wOff` it is right. | macOS 16.118.1: Vertical Picture List |
| PowerPoint knows the quick style Sunset Scene only as `urn:microsoft.com/office/officeart/2009/2/quickstyle/3d8`. For `2005/8/quickstyle/3d8` it draws `simple1`. | Build 20729: quick-style deck |
