# SmartArt engine notes

Observed behaviour of PowerPoint that ECMA-376 leaves open or states differently, with the file that shows it ([spec 18](../spec/18-smartart.md)). Every entry comes from a deck that the PowerSharp team made with PowerPoint.

## Origin of the drawing coordinates

**Rule (SR-SMA-102).** The transforms in the drawing part are in EMU in the coordinate space of the frame, whose origin is the top-left corner of the frame.

**Evidence.** The decks `smartart-position-1` to `smartart-position-4` ([corpus/smartart/positions](../../corpus/smartart/positions/README.md)) hold the same diagram in frames of 6,096,000 by 4,064,000 EMU. PowerPoint 16.0 build 20625 wrote identical shape and text transforms in all four:

| Deck | Frame offset | First shape: offset, size |
|---|---|---|
| `smartart-position-1` | 0, 0 | 2,976, 507,999; 2,030,015 by 3,048,000 |
| `smartart-position-2` | 1,524,000, 1,397,000 | the same |
| `smartart-position-3` | 6,096,000, 2,794,000 | the same |
| `smartart-position-4` | -3,048,000, 4,826,000 | the same |

**Check.** `tests/PowerSharp.Conformance/SmartArt/DrawingCoordinateTests.cs`.

## Form of the drawing part

**Rule (SR-SMA-107).** PowerPoint 16.0 build 20625 writes in every drawing part:

| Where | Form |
|---|---|
| `dsp:spTree` | `dsp:nvGrpSpPr`, `dsp:grpSpPr`, then only `dsp:sp`; no group inside |
| `dsp:nvGrpSpPr` | `<dsp:cNvPr id="0" name=""/><dsp:cNvGrpSpPr/>` |
| `dsp:grpSpPr` | empty: no transform, no attribute |
| `dsp:nvSpPr` of every shape | `<dsp:cNvPr id="0" name=""/><dsp:cNvSpPr/>` |
| `dsp:sp/@modelId` | the GUID of the presentation point, in braces |
| Children of `dsp:sp` | `dsp:nvSpPr`, `dsp:spPr`, `dsp:style`; a shape for text has `dsp:txBody` and `dsp:txXfrm` as well |
| Images | `a:blip/@r:embed`, a relationship of the drawing part, which has its own `.rels` |
| Extension lists | none, neither in the shapes nor in the tree nor in `dsp:drawing` |
| Connectors | a `dsp:sp` with an arrow geometry, no connector element |

**Evidence.** `smartart-row`, `smartart-position-1` to `smartart-position-4`, and `smartart-pictures` ([corpus/smartart/pictures](../../corpus/smartart/pictures/README.md)) for images, connectors and a turned shape.

**Check.** `tests/PowerSharp.Conformance/SmartArt/DrawingConventionTests.cs`, for the decks and for a drawing that PowerSharp writes.

## Link from the data part to the drawing

**Rule (SR-SMA-122).** The extension of the data part is `<dsp:dataModelExt relId="…" minVer="http://schemas.openxmlformats.org/drawingml/2006/diagram"/>` under the extension URI `http://schemas.microsoft.com/office/drawing/2008/diagram`. `relId` names a relationship of the slide, not of the data part.

**Evidence.** The same decks.

## What PowerPoint does with the drawing part

**Rule (FR-SMA-204).** The data model decides. PowerPoint lays a diagram out from its data part when it opens the file, and writes a new drawing part when it saves:

| Edit made by PowerSharp, then opened in PowerPoint 16.0 build 20625 | Result |
|---|---|
| Text of a node changed, node with a child added, nodes of the picture diagram changed; saved without a drawing part | Opens; the slide shows the edit, and the saved file has a drawing with it |
| Clone of a diagram edited beside the original; diagram imported into a new deck and edited | Opens; both show their own text |
| Only the text of a shape in the drawing part changed | Opens; the slide shows the text of the data part, and the edit is gone after a save |

An edit of the cached drawing therefore reaches only programs that draw the cache. To change a diagram for PowerPoint, change its data model.

**Evidence.** Measured on 2026-12-22 with copies of `smartart-row` and `smartart-pictures` that PowerSharp had edited and saved, through automation without alerts; the copies are not kept.

**Every P0 layout without a drawing (TR-SMA-017).** Measured on 2026-12-28 with PowerPoint for macOS 16.118.1: a diagram of each of the 10 P0 layouts was loaded with its drawing, one text was changed and one child added, and the deck was saved without a layout service (`NoServiceSaveTests`, PS1806). PowerPoint opened all 10 without a question, and each file that it saved has a drawing part with the changed text, the new child and shapes at different places. The definitions in these files are PowerSharp's own.

## How PowerPoint builds the presentation points

Spec 18 [section 6.3](../spec/18-smartart.md#63-presentation-tree-builder) and [section 6.4](../spec/18-smartart.md#64-hidden-nodes) state the rules; this section says which diagram shows each one. The decks `smartart-build-select`, `smartart-build-branch` and `smartart-build-link` ([corpus/smartart/build](../../corpus/smartart/build/README.md)) hold 89 diagrams, each with a layout definition written to show one rule. The name of a case is the end of the definition's unique ID, `urn:powersharp:layout/<case>`. Measured with PowerPoint 16.0 build 20625.

| Rule | Cases |
|---|---|
| An iteration has one step for each axis; missing entries of the other lists are the defaults of the schema; no axis selects nothing | `r9-len`, `r9-steps`, `r2-of_axisnone` |
| Axes give document order; `follow` and `preced` stay below the parent; the picks of all points are concatenated with repetitions | `r2-anc1`, `r2-anc2`, `r9-prevd`, `r2-sel1`, `r9-sel3` |
| `cnt` bounds the places, not the number of picks; `st` = 0 and `step` = 0 count as 1 | `r10-win`, `r2-sel2`, `r2-sel4` |
| `nonNorm` is an assistant, `nonAsst` a normal node; neither is a transition | `r4-filt`, `r4-filt2`, `r9-org` |
| One instance per layout node and point; a second one ends the loops around it | `r1-prec1`, `r1-refdef`, `r1-refbefore4`, `r2-brk1` to `r2-brk7`, `r5-ab1` to `r5-ab4`, `r6-ab6`, `r8-ab7`, `r8-ab8` |
| `presOf` works only with a shape type other than `none`; the last one counts; the root always shows the document point | `r2-of_noshape` and the other `r2-of_…`, `r1-twoof`, `r1-rootof2`, `r1-rootof3`, `r3-ofdup`, `r4-late` |
| Style labels, their index and count, hidden geometry | `r4-lbl1`, `r4-lbl2`, `r5-sty2`, `r6-sty1`, `r8-asst`, `r10-hide` |
| Functions of conditions | `r3-pos1` to `r3-pos4`, `r4-pos5`, `r4-cnt1`, `r4-cnt2`, `r4-dep1` to `r4-dep3`, `r5-md`, `r4-ops` |
| Layout variables and tokens as numbers | `r5-var_def`, `r5-var_nov`, `r5-var_set`, `r5-var_scope`, `r5-var_tok`, `r8-tok_true`, `r8-tok_hang`, `r8-tok_norm` |
| Kept points: variables stay as they are in the file, whatever the definition says now | `r7-rootrev`, `r7-itemvars`, `r7-newvar`, `r7-dropvar` |
| A node is hidden without a `presOf` link to an instance with the algorithm `tx` | every case; the alternative text of its frame lists the nodes that PowerPoint's object model calls hidden |

The uniqueness rule explains two things that look like faults of an axis. `ch precedSib` selects the preceding siblings of every child, so the first node comes again for the third child, and a layout node inside the loop ends it there. A `forEach` that a `ref` expanded before finds all of its instances made and makes nothing.

**What a save drops.** PowerPoint writes no `dgm:t` for a hidden node (all nodes of `r3-pos1`), although its object model still has the text while the file is open. PowerSharp keeps it.

**Definitions that PowerPoint does not accept.** It lays the diagram out with a layout of its own when two layout nodes or two loops have the same name, a layout node has no `alg`, or an `if` has a `val` that `ST_FunctionValue` does not allow. A layout node below the root with the document point as its context and a `presOf` that selects it makes PowerPoint save a damaged tree. These cases are in no deck.

**Check.** `tests/PowerSharp.Tests/SmartArt/Presentation/PowerPointTreeTests.cs` builds the points of every diagram, once with the points of the file kept and once without them, and compares names, order, links, style numbers, variables and IDs.

## Edits

**Rule (TR-SMA-007, FR-SMA-041 to FR-SMA-043).** Measured with PowerPoint for Windows 16.0.20729: 13 edits in each of the layouts Basic Block List, Basic Process, Basic Cycle, Organization Chart and Horizontal Hierarchy. PowerPoint refused 10 of the 65. The typed edits of PowerSharp give the same nodes, types of points, order of siblings and presentation points in the other 55, after a save and a reload.

- **Promote** takes the siblings after the node as its children, as in an outline.
- **Delete** in PowerPoint deletes a line of the outline: the first child takes the place of the node, and the other children go below it (Root with A and B, where A has A1, gives A with A1 and B when Root goes). With the typed edits this is `Promote` of the first child and then `Remove` of the node. It is not what `Remove` alone does, with either of its options.
- **Add before and after** add a shape. For a node that is only a line of text in the shape of another node (Basic Block List, Basic Process, Basic Cycle) PowerPoint adds the new node beside that other one; in Organization Chart and Horizontal Hierarchy, where each node has a shape, beside the node itself.
- **Add above and below** are refused by PowerPoint in Basic Block List, Basic Process and Basic Cycle, and **add assistant** everywhere but in Organization Chart. PowerSharp makes these edits; they are commands of the user interface there, not rules of the format.

**Evidence.** The decks `team-authored/smartart-edits-*` of the corpus and the list `docs/research/windows/smartart-edits.json`.

**Check.** `tests/PowerSharp.Conformance/SmartArt/EditScenarioTests.cs`.

## Changes of the whole diagram and formats of a node

**Rule (TR-SMA-007, FR-SMA-054 to FR-SMA-065).** Measured with PowerPoint for Windows 16.0.20729: another layout, the reversal, colors, quick style and the formats of a node, alone and one after the other, in Basic Block List, Basic Process, Basic Cycle, Organization Chart, Hierarchy and Horizontal Hierarchy.

- **Where a format is.** Fill, line, effects and 3D of a shape are in the `spPr` of every point of the data that the shape shows: of the node, of each node whose text is in the shape, or of the transition for an arrow or a line. The presentation point has none. Only a shape that shows nothing, such as the plate behind the text in Hierarchy, has them on its presentation point. The angle and the scale (`custAng`, `custScaleX`, `custScaleY`) and the geometry are on the presentation point.
- **The size of a text** sets `custT` on the node and not on the presentation point. The other nodes in the same shape get the size that they have at that moment as their own, without `custT`. In Basic Cycle PowerPoint writes 1 pt for them, although its drawing has 27 pt; PowerSharp takes the size of the drawing.
- **A shape that shows a node with `custT`** keeps the sizes of all its texts and is in no group that shares a size. A text without a size of its own gets 36 pt there, whatever the constraints and rules say (Windows 16.0.20729, 22 small definitions).
- **Another layout** keeps what is on the nodes and the transitions, and starts with new presentation points, also where the names are the same: the reversal, hanging branches, angles, scales, geometry and the format of a plate go. The text of a node that the new layout has no place for is not in the file.
- **Another color style** takes fill, line, effects and the color of the text away from every point, arrows and plates too. Size and weight of the text, 3D, angle and scale stay. **Another quick style** does the same and takes the 3D too.
- **Reversal, move, demote and add** change none of these.
- **Reset** of the whole graphic gives the colors, the style and the direction that a new graphic has and takes away all formats and the size and color of the text. Hanging branches stay. PowerSharp has the reset of a node.
- The object model of PowerPoint refuses a change of the geometry, the place and the width and height of a shape of a graphic, and `ScaleWidth` does nothing there, so these are not measured as edits. What happens to a geometry was seen with a file that had one on the presentation point: it is still there after a reversal and gone after a change of the layout.

**Evidence.** The decks `team-authored/smartart-changes-*` of the corpus and the list `docs/research/windows/smartart-changes.json`.

**Check.** `tests/PowerSharp.Conformance/SmartArt/ChangeScenarioTests.cs`.

## Facts from the library definitions

Found while the first layouts and styles of the library were written ([authoring.md](authoring.md)), with PowerPoint 16.0 build 20625. The observations are in [corpus/smartart/oracle](../../corpus/smartart/oracle/README.md) and [corpus/smartart/observations](../../corpus/smartart/observations/README.md).

- **Color lists.** `repeat` takes the colors in turn, `cycle` goes to the last color and back, and `span` goes to the last color. PowerPoint interpolates hue, saturation, luminance and alpha linearly in HSL of the sRGB values, by signed differences, and ignores `hueDir`. It writes the result as offsets from the lower of the two colors.
- **Text colors** are not in the drawing part. PowerPoint applies them from the colors definition when it shows the diagram.
- **The scene of a quick style** (`dgm:scene3d` below `dgm:styleDef`) is not in the drawing part either. The scene of a label is, except the usual one (`orthographicFront`, `threePt` from `t`, no rotation), whether the diagram has a scene or not (12 definitions of our own, build 20729).
- **`alignOff`** of `hierRoot` is a fraction of the width of the root box, not a length.
- **`bendDist`** of a connector is an absolute distance from the end that `bendPt` names. With `op="equ"` it follows the boxes when they shrink to fit; without it the value from before the shrinking stays. An organization chart shows it: its elbows are 0.105 box widths above the reports, also where assistants make the way longer.
- **The children of `hierRoot`** come in the order box, reports, assistants.
- **Branch styles.** `l` and `r` keep their side when the diagram is reversed (`mid-left-rev`, `mid-right-rev` of `OrganizationChart.json`).
- **More definitions that PowerPoint does not accept.** It also uses its own layout when a loop has the name of a layout node, when names repeat in different branches of a `choose`, and when a constraint refers to a value of another node that no earlier constraint of the same list sets.
- **Identifiers.** A definition that is not PowerPoint's own text but has a built-in identifier is used as it is. PowerPoint reports and saves the identifier with the suffix `#1`.

The later processes and the cycles of the catalog added these, measured with PowerPoint for macOS 16.118.1:

- **Angles.** An `adj` that is an angle is in degrees, and whole turns are taken off. A ratio is multiplied by 100,000.
- **A `composite` with `ar`** at the root puts the bounding box of its content in the middle. An invisible node of full size keeps the place.
- **`lte` for a font size** that refers to an item that comes later uses the final size of that item. The members of an `equ` group do not take over the bound of its first member, so each needs its own.
- **Names that no item has.** A constraint that refers to one takes the value that earlier constraints of the same list declare for the name. An `lte` that refers to one is left out.
- **Ends of connectors.** The name in `srcNode` is searched backward in the presentation tree, also in other containers, and forward when nothing before the connector has it; the one in `dstNode` only forward. In a `cycle`, `srcNode` is always the first shape of that name, and `dstNode` the next one after the connector all around the ring (Vertical Equation, Sub-Step Process, Continuous Cycle, Radial Cycle).
- **Connectors of a transition on Windows** (16.0.20729; cases `nestedLine…` in `windows.json`). A connector that was made for a transition is drawn also when its `presOf` is empty. One of a `parTrans` goes from the first shape that shows the parent to the first one that shows the child, in whatever containers they are; a name in `srcNode` or `dstNode` comes before that, and a name that nobody has counts as none. When the parent or the child has no shape, the connector has length 0 in its own place. Between groups a connector with an empty `presOf` has length 0 in its own place too. Open: a name that only shapes without data have gives the first of them in the tree in PowerPoint, and the nearest one here.
- **Sizes in containers inside each other** that shrink with `fallback="2D"` have to refer to their own container. Sizes that the root declares with `des` do not shrink with it (Sub-Step Process, Vertical Equation).
- **Connectors on a circle.** The sign of `diam` gives the direction, and `longCurve` with `diam` is the rest of the circle, the other way round. Paddings and thicknesses that refer to the size of a shape shrink with the shapes only with `op="equ"` (Continuous Cycle). With `connDist` and `op="equ"` all straight connectors are as long as the shortest one and stay in the middle between their shapes (Multidirectional Cycle). From a shape back to the same point of itself PowerPoint draws nothing useful, so Radial Cycle draws its ring for one child as a shape.
- **The algorithm of the root** may not be `cycle` in one branch of a `choose` and `composite` in another: PowerPoint drops the definition. A container for each branch works (Radial Cycle).
- **Items of `sp` on a circle** have the distance `sibSp` to their neighbors as shapes do (Block Cycle, Nondirectional Cycle).
- **Reversed diagrams** keep the texts of the first drawing when only the direction in a saved data part changes, although the shapes show other nodes then (Arrow Ribbon). `LayoutOracle.cs vary` therefore removes the presentation points of these cases, except the one with the direction.

## Units

**Rule (FR-SMA-157, FR-SMA-183).** Measured with PowerPoint 16.0 build 20625 on definitions of our own; spec 18 section 13, questions 2 and 3.

| Value | Unit | Cases |
|---|---|---|
| Lengths in `dgm:constr@val` and `dgm:rule@val` (`w`, `h`, `l`, `sibSp`, `diam`, `begPad`, …) | millimeters | `l1fromL`: 30 by 20 give 1,080,000 by 720,000 EMU |
| `primFontSz`, `secFontSz`, `lMarg`, `tMarg`, `rMarg`, `bMarg` | points | `l71` |
| A reference from one to the other | the number is copied without a conversion | `r5`, `r6`, `r10`: a height of 1.2 times 36 pt is 43.2 mm |
| `custScaleX`, `custScaleY`, `custLinFactX`, `custLinFactY`, `custLinFactNeighborX`, `custLinFactNeighborY`, `custRadScaleRad` | 100,000 is 100 % | `sx`, `ox`, `nx`, `cr` |
| `custRadScaleInc` | 100,000 is the angle between two children | `ci`, `ci2`, `ci3` |
| `custSzX`, `custSzY` | EMU | `zx`, `zy` |
| `custAng` | 1/60,000 degree | `ang` |

**Evidence.** The definitions, nodes, attributes and drawn shapes in [corpus/smartart/units](../../corpus/smartart/units/README.md), from which `tools/SmartArtIdentity/EngineObservations.cs` makes the decks again.

**Check.** `LayoutUnitsTests` and `CustomPlacementTests` in `tests/PowerSharp.Rendering.Tests/SmartArt`.

## Custom placement

**Rule (FR-SMA-183).** Measured with PowerPoint 16.0 build 20625 (`units/placement`).

- A fixed size replaces the size, and the scale multiplies it. Both work before the children are placed, so the neighbors make room.
- The two kinds of linear factors add up. They count in sizes of the shape without its own scale, move the shape and what is in it after the layout, and stop at the edge of the frame.
- In a `cycle` the neighbor factors have no effect. The radial scale multiplies the distance from the center, and the increment turns the shape along the circle.
- The angle adds to that of the layout. Mirrored shapes keep their place.

## Layout of the diagram

**Rules (FR-SMA-152 to FR-SMA-159, FR-SMA-170 to FR-SMA-182).** ECMA-376 names the parameters and values but not what a consumer makes of them. The following was measured with PowerPoint 16.0 build 20625. The observations are in [corpus/smartart/engine](../../corpus/smartart/engine/README.md); each file there belongs to the test class of the same name, and `macos.json` to `MacObservationTests`.

**Constraints** (`constraints.json`)

- A constraint of an ancestor comes before one of the item itself, and the nearest ancestor that has one wins. In one list the last one wins. The bounds of the item (`lte`, `gte`) and an `equ` with a reference work on the result.
- A bound without a reference has no effect.
- `ptType` of a constraint asks for the point that the item was made for. For a font size an item counts too when it shows such a point: `ptType="node"` finds an item of the document point whose `presOf` picks a node (macOS 16.118.1). For a width it does not, except that `for="des"` found the first such item, which the engine does not do.
- For a length the item also needs a shape and a `presOf` that shows a point of that type. A `composite` without a shape, or a shape that shows nothing, a transition or a later node that is not there, is not found and has no size (Windows 16.0.20729; `picType…` in `windows.json`, 47 own definitions).
- A width or height for `des` wins over one for `ch` in the same list, whatever their order is, also with `op="equ"`. A reference to the child still reads what the list says about `ch` (Windows 16.0.20729; `picDes…`).
- A reference to an item further down reads what its own list says about that item, also when a list nearer to the item gives it another value: the root sets the width of an arrow to 0.2 and its height to 1.2 of that width, the column around the arrow sets the width to 0.6 of the column, and the arrow has the second width and a height from the first one. This holds for lengths, user variables and font sizes, in every algorithm. A reference to the item that declares the list reads the value that the item got, which a list around it can set from outside (Windows 16.0.20729; `picReferenceOwnList…`, `picReferenceSelf…`; Process 7).
- When the container of one member of an `equ` group of lengths made it smaller, the members in other containers get the size that it is drawn with, whichever of them comes first. Containers follow too. A member that a nearer list gives another size does not, and neither do members of the same container (Windows 16.0.20729; `picGroupFollows…`).
- An item that says that its width is at least a part of its height (`w` `gte` `h`) does not get wider: its height gets smaller until that is true, and the other way round. This holds in every container, for a shape, and for the root in its frame. The list of a `composite` around the item can say it as well, the list of a line or grid can not. Of several bounds between the two lengths of the item only the first one counts when one of them is a `gte`. In a line that had to shrink they are applied again to the smaller item, then all of them in their order (Windows 16.0.20729, 108 of 120 own definitions are exact; the others have several items of one name in a `composite`, or several bounds in a line that shrank; `picRatio…`; Circular Picture Callout).
- A text whose own list gives its width or height as `val="0"`, without a reference and without an operator, has the default length of 100 mm. Other items have no size then, and so does a text when a list around it says 0 (Windows 16.0.20729, 90 of 96 own definitions are exact; the other 6 differ in something else, a line without a shape in a `composite`; `picZeroHeight…`).
- An item of a line that is in a line follows an upper bound between its own width and height only when the bound is in its own list and no other list gives it that length (Windows 16.0.20729, `picFlatInColumn…`).
- A column that is narrowed by the row around it keeps the scale that it needed at its full width when one of its items says itself that it is at most a part of its width high. The item gets lower with its width, and the others do not get larger again. In a `composite` the same holds when its list says so for a child, as an upper bound of the height or a lower bound of the width. It also holds for a child that takes its height from its own width in its own list, also over free variables of that list (`userA` to `userZ`), when a child of the `composite` has a rule for its own height. The bound in the list of the `composite` may also refer to the width of another child. An upper bound in the list of the child itself limits what is kept in a `composite`: the scale is the one that the content needs while the child still has its height from the full width, as far as its own list allows that height for the smaller width. So a loose bound or a lower bound changes nothing, and a bound that the child reaches means that all is laid out anew. A bound by the width of the `composite` limits it in the same way, and so does a bound of a child that the others do not follow. A bound in the list of an item for itself is no proportion of the item when it names a type of point, in `ptType` or in `refPtType` (`all` and names make no difference): then the scale is kept, as with a bound by the width of another child (Windows 16.0.20729, `picFlat…`). Open: an upper bound of the width with a type of point in a tile of a `snake` is left out by PowerPoint for the last step, and not here. Open: with a font size that is too large for the narrow item, PowerPoint keeps the size that it found at the full width in our own definitions, and here the text gets smaller.
- A text that two shapes show has one font size, the one that the last of these shapes gives it (Windows 16.0.20729, 62 own definitions; not done yet).
- A container that had to scale what is in it counts as one that does not fit, also when it stands deeper in the tree. A `lin` with `fallback` `2D` therefore shrinks until no column in it needs a scale of its own (macOS 16.118.1, Stacked List), and the rules of the containers around it go on: a font size gets smaller until columns with heights that follow it need no scale (macOS 16.118.1, Horizontal Bullet List and Accent Process).
- `equ` without a reference gives way to a plain value of the same list. The members get the same length only when something changes one of them: heights that rules made grow go to the greatest, font sizes to the smallest. An `equ` font size that refers to a member of such a group makes one group of both, in which the smallest size counts (macOS 16.118.1, Name and Title Organization Chart). When it gets smaller, the lengths that the larger text needed are measured again (Continuous Block Process).
- A reference reads the declared size of an item, before the container scales it. The size of the item that declares the constraint is the one that it was given.
- Without a constraint: a width or height is 100 mm in a flow and the size of the box in a `composite`; `primFontSz` is 36, `secFontSz` 0.78 of it; margins are 0.56 of the font size; `begPad` is 0.22 and `endPad` 0.25 of `connDist`; `pyraAcctRatio` is 0.33, also for a pyramid without accents.
- A length that a container farther up declares for an item is the one before the containers in between shrank, and shrinks with them. A length from a font size does not (macOS 16.118.1, Chevron List, Vertical Circle List).
- `l` with a width follows from `r` or `ctrX`, and the same for `t`. A width follows from `l` and `r` when both are set (Target List, Vertical Curved List).
- A container in a `lin` without a size of its own has all the room in both directions (Chevron List).
- An adjustment that is an angle is in degrees in a definition and in 60,000ths of a degree in the drawing (Reverse List).

**Rules** (`rules.json`)

- The rules run one after the other while the text does not fit. A font size goes to the greatest whole number that fits. A length doubles until the text fits and is halved back until at most 2 % is left; for a width that is the room beside the widest word (Continuous Block Process). When the text stays too high at the greatest width, the width is the greatest one, unless every line already is a whole paragraph: then it is the least width for which that holds.
- An `lte` constraint holds for the rules too: `h` with the value `INF` grows no further than it, and then the font size of the container has to get smaller (macOS 16.118.1, Horizontal Bullet List and Accent Process).
- Text does not get larger when the containers around it shrink: the size that the rules found before is the greatest one afterwards. A round rectangle leaves the text more width when it gets lower, and PowerPoint does not use it (macOS 16.118.1, Vertical Block List with 4 nodes, 41 points where 43 would fit; Vertical Arrow List in a tall frame).
- A height that follows the font size of the text itself (`h` with `refType="primFontSz"`) is the one of the size before the containers shrank, times their scale. The text then has to fit into that (Vertical Circle List).
- `equ` between font sizes with a factor holds in both directions: when the text with the factor gets smaller, the text that it refers to gets smaller too, to the size of which the rounded part fits (Vertical Circle List: 17 and 13 points with 0.78).
- A `w` that follows the font size of the text itself starts again from the smaller size when the rule for the font size follows the one for `w`, also where the first text had all the room already (macOS 16.118.1, Accented Picture and Circular Picture Callout).
- A rule `w` with `INF` lets a text ask for more than its container has, so the row scales. Rules with growing values in millimeters end earlier and keep the precision of the small ones (macOS 16.118.1, Spiral Picture).
- A rule with only a factor replaces the factor of the constraint, and has no effect on a value without a reference.
- A container with rules for lengths of its children uses them only when the row does not fit.

**Algorithms** (`composite.json`, `linear.json`, `snake.json`, `cycle.json`, `pyramid.json`)

- `composite`: `l`, `t`, `w`, `h` win over `r` and `b`. A child that goes over the box is scaled in each direction alone; it is not cut.
- `lin`, `snake` and `cycle` look for the scale by halving and stop when at most 0.3 mm of the box is free. That is why a row that fills its frame begins 2,976 EMU or so from the edge.
- The hierarchies halve too, and stop when about 0.16 % of the box is free (0.12 % to 0.17 % in the oracle files). The organization charts begin with shapes ten times as wide as the frame, so PowerPoint halves up to 17 times.
- `snake` takes the number of lines that comes from this search. A full line alone does not end it.
- A `composite` in a `snake` that has to shrink goes on with a box of the size of its content (macOS 16.118.1, the picture layouts). `l`, `t`, `r`, `b` and the centers in it follow this smaller box. `w` and `h` keep to the declared box, times the scale, and `lte` is not applied to them again. Lines are filled with the smaller boxes.
- A child of such a tile without `w` or `h` keeps the size that it got in the declared box too, times the scale: the rest of the box behind its `l` or `t`, or what its edges and its center give (Windows 16.0.20729, `picTileFills…`, `picTileToAnEdge…`, `picTileBetweenEdges`, `picTileEdgeAndCenter`, `picStairs…`). With only an `r` or `b` it begins at the start of the box, also of the smaller one. Not the same yet are 9 of 60 own definitions of stairs. In 6 the child has nothing but `ctrY`: it has no height then, and PowerPoint puts the tiles elsewhere (6.5 to 30 %, with and without an aspect ratio, with a space or a row between the tiles). In 2 the child has `l` and an `h` from the width, in a tile without an aspect ratio (0.5 and 0.6 %). In 1 the child has a `t` from the height, and another child is higher than the tile (0.6 %). Older differences next to it: a tile without a height and without an aspect ratio in a grid (own definitions are up to 67 % off), and `wOff` or `hOff` with a value in such a tile (2 to 4 %).
- `sp` of a `snake` that refers to such a child follows the smaller box only with `op="equ"`. Without it the distance is the declared one, times the scale. Whether the lines fit is decided with the declared one in both cases.
- `pyra`: levels without a height are 100 mm high and shrink to the box. `linDir` `fromT` turns the pyramid upside down, and `txDir` tells whether the first level is at the top.
- A container in a `lin` without a size across the flow has all the room there, not the 100 mm of a shape (macOS 16.118.1, Stacked List).
- A width that a rule gave and that smaller text gave back still counts in a row (macOS 16.118.1, Continuous Block Process): the row scales as if every child had the greatest width that its text had asked for, so the gaps get smaller and the shapes do not. Where the children share width and font size, that is the width of the text that needs the smallest size; children with that smaller size do not ask for more. Where they share the font size only, the first text with the smallest size counts with that width, and the others with what they need (macOS 16.118.1, Spiral Picture with long texts).
- Margins that refer to a size use the final size of the shape or container, not the one of the constraints (Name and Title Organization Chart, Vertical Box List, Vertical Bullet List).
- PowerPoint fits an empty text too, like one line without letters: the title of a Name and Title Organization Chart without characters, and the text of a transition. Without a constraint it has 36 pt; with a rule it gets smaller with its box (19 pt in a triangle of 30 mm, 5 pt in one of 8 mm; Windows 16.0.20729, 36 own definitions, `picEmptyTransition…`). No rule for a width or a height grows a shape for it. A text with letters never gets smaller because of an empty one: not in a group with `op="equ"`, and not by a bound that refers to the empty one (`picEmptyInGroup`, `picEmptyAsBound`; Name and Title Organization Chart). Still different, and nothing of it shows: PowerPoint writes such a text into connectors too, and writes no size for the empty text of many pictures.
- An `sp` item with a shape counts for the thickness of a `lin` (Stacked List) and is a level of a `pyra` (`spaceLevels`); without a shape it does not.
- With `ar` the constraints of the children of a `composite` count in the box with that aspect ratio (`aspectBox`). Content that is larger than the room shrinks in both directions together until it fits into the box with the aspect ratio. Before that the box may grow for its content: the distances of the children grow with it, their sizes do not (Windows 16.0.20729; `picAspect…`).
- Such a `composite` in a `snake` that shrinks is laid out again from its constraints, in a box of the size that it got. Its boxes decide whether the lines fit. Not so when `sp` has `op="equ"` and refers to the height of the tile: then PowerPoint squeezes the content again, one to three times, and not always as often in each tile. Ours takes the scale twice and the full height for the lines; that is near (below 1 % of the frame) only for content that is a little too high, as in Picture Strips in a frame of 4:1 (Windows 16.0.20729, open).
- `rOff` and `bOff` move the right and the bottom edge of a child of a `composite`, as `lOff` and `tOff` do with the others (Circular Picture Callout).
- A `cycle` does not cut a child that is larger than its box; it scales the full size (`ringAlone`).
- A root with a size of its own is in the corner of the frame. The rest of the content is aligned by its algorithm.
- `cycle` keeps `sibSp`, which shrinks with the shapes, between neighbors: measured on the line between their centers from outline to outline, where an ellipse counts as one and every other shape as its box. An `sp` item has a place on the circle like a shape (macOS 16.118.1, Basic Cycle and Text Cycle). The constraint `sp` is the same distance between the shape in the center (`ctrShpMap` `fNode`) and each on the circle (Basic Radial).
- `cycle` with `rotPath` `alongPath` turns each child by its angle. The text of a child keeps its size for the box that it has after the turn: with `autoTxRot` `grav` a child at 90 degrees measures its text across the height of its text rectangle (macOS 16.118.1, Converging Arrows and Diverging Arrows).
- A negative `sibSp` or `sp` of a `cycle` lets neighbors, or the shape in the center and those around it, overlap by that much on the line between their centers (macOS 16.118.1, Diverging Arrows and Radial Venn). Without it two ellipses may overlap with the corners of their boxes, but not with their outlines (Radial Venn with 7 nodes).
- `hierChild` with `linDir` `fromT`, `secLinDir` `fromR` and `secChAlign` `r` puts the units of a column of pairs at its right side (macOS 16.118.1, reversed Horizontal Organization Chart).
- A `composite` without a width takes the width of its content in a row of `lin` (macOS 16.118.1, Table Hierarchy).
- A text in a `cycle` whose `w` rule has a value grows in 32 equal steps to it. What it got stays at every scale of the circle, and `sibSp` and `sp` shrink by the part that `lte` cut off. With a shape in the center the circle may be larger than the narrower side of the box (macOS 16.118.1, Diverging Radial).
- `w` or `h` with `op="equ"` and a reference to the `w` or `h` of an item before it in the tree follows the size that was drawn (macOS 16.118.1, Labeled Hierarchy). PowerPoint also makes the item that is referred to smaller when the line around the other one has to shrink: it gets the scale of that line once, in the same direction, and with it all items that have their length from the same constraint, in a line or a tree. One item of the line with such a reference is enough, also a space, and the order in the tree does not matter. The line itself keeps the scale that it needs for the whole length, and without `op="equ"` nothing happens (Windows 16.0.20729, 192 own definitions, `lead…`). Not the same yet: an item in a container without a size in a tree (12 definitions, as before), and an item in a `composite` that has its height from further out (8 definitions, as before).
- A `composite` container on a circle whose own constraints place content beyond its right edge keeps the full size of that content, and its own height does not limit it. But when the text of such a container needs a smaller font, the layout begins again, and every other container of that kind laid out before it shrinks its content, once and in both directions, until the content ends at the edge. That happens at the sizes of the constraints, before the circle is scaled to its box, so it does not depend on the frame. Radial List has containers 1.5 large circles wide with content of 1.56 (to the right), so its circles are drawn at 0.933 of their size there; mirrored the content ends at the edge and nothing shrinks (macOS 16.118.1, `WideContent`).
- Measured in PowerPoint for Windows 16.0.20729 with all 176 layouts at 1, 3, 7 and 12 nodes:
  - An `equ` length shrinks once with the containers that both items are in, not once more with the reference (Segmented Process).
  - A hidden text goes into the first visible shape after it that shows the same nodes when none before it does (Bending Picture Accent List).
  - A connector that names both of its ends is drawn also without a transition of its own (Vertical Curved List).
  - `h` with the value `INF` makes a container as high as its content (Vertical Box List).
  - A length that refers to a font size keeps to it: `lte` and `gte` with a reference to a descendant or to a `user` value do not hold for it (Vertical Box List, Accent Process, Continuous Arrow Process). A bound that refers to a length of the item itself does.
  - `h` `equ` `w` of the same item, or the other way round, stays equal when the box of a `composite` cuts one of the two (Target List, Vertical Picture List).
  - `w` `lte` `h` together with `h` `lte` `w` makes both as long as the shorter one (Horizontal Picture List).
  - A `composite` in a `lin` that has to shrink counts with the size of its content when that does not fill its box (Vertical Picture List).
  - `pyraLvlNode` in a container gets its trapezoid also when the pyramid has no accents (Basic Pyramid).
  - An `sp` item without a size in a `composite` is as large as the box, as other items are, also for a length that refers to it (Arrow Ribbon and Balance; before, their shapes had a width or height of 0).
  - A connector with `dim` `1D` and no `styleLbl` has the labels `parChTrans1D` and `sibTrans1D`; a text in a connector has the label of the connector.
- Measured in the same version with definitions of our own (`windows.json`; `Algorithms/WindowsProbeTests.cs`):
  - A line cuts a child only across its direction: in a row a width counts in full and shrinks with the row, and a height is at most that of the box; in a column the other way round (`wideInRow`, `tallInRow`, `flatInColumn`).
  - A `composite` without a size in a `lin` or on a circle has the room of its container, but a length in it that refers to that size is 0.
  - A column in a row is as wide as its content, also when it has a width of its own that is smaller, and so is a row in it that has no width. Their content does not shrink into them; the row around all of it shrinks once (`unitsRootLeaf`, `textUnitGiven`). A row with a width of its own shrinks its content into it (`unitsWide`, `desRow`). A width that comes from a container without one counts as none (`selfWidth`).
  - `lte` and `gte` have no effect on a length of an item in a line that is in a line (`gteUnit`, `gteRow`, `lteRow`). In a line that is alone they hold.
  - A line with `fallback` `2D` shrinks until the lines in it need no scale of their own, but only for lines without a length of their own in their direction: a row without a width (Chevron List), a column without a height (`stackedOne`). A line that has one, and a hierarchy, shrinks by itself (`nest2D`).
  - `w` with the value `INF` for a text in a row, without a rule, gives the width 0 (`textInf`).
  - The gaps of a `snake` shrink from their declared width, and connectors on a circle with a size take room on it like the shape before them.
  - `diam` with `op="equ"` that refers to the circle of a `cycle` follows the circle that was drawn; without `op` it has the declared one (`ringCurveDiam`).
  - A size that an `equ` refers to is followed only for items without children.
  - A line is as long as everything in it, spaces at its ends included. A negative space takes the position back, so what follows overlaps what stands before it, and a negative space at the end does not make the line shorter. This length decides whether the line fits and how it is aligned; the room for growth follows from the sum of all lengths (`rowBack`, `rowFront`, `rowOverEnd`, `rowSpaceEnd`, `rowOfBackspacedColumn`).
  - An `sp` item counts for the size of a `composite`, with or without `shape` and `presOf` (`spaceInCompPlain`, `spaceInFirstNoshape`). A container without anything in it has no part in the alignment, and neither has a container in which only lines, grids or circles with spaces stand (`emptyLinSp`, `incycleSp`). A space there that has a shape and a size does count (`framePartInside`, `frameWithoutEqual`); with a shape and no size it does not (`spacesWithoutASize`).
  - Content of a `composite` that is too large is cut at the edge of the box after it was scaled.
  - A length in millimeters that a tile declares for a text in it shrinks with the tile (`picTileTextMm`, `picTileOwn`). A length that an item around the tile declares is scaled once and not again (`picTileOuter`).
  - A text whose font size another one refers to belongs to the group of texts with one size (`fontOfReference`, `fontOfReferenceSmall`).
- A reference by the kind of a relationship without a name (`refFor="ch"`) leaves out `sp` items. This rests on the reference drawings of Equation alone: PowerPoint refuses our definitions with such a reference when an `sp` item stands beside the shapes.
- What the engine lacks: in Horizontal Labeled Hierarchy with more labels than bands fit only the bands get smaller; no form of a constraint does that (macOS 16.118.1).

**Open: all layouts on Windows** (work in progress, T18.28.01). `Oracle/ShapeDifferenceProbe.cs` compares the 704 diagrams of the step `smartart-corpus` (PowerPoint 16.0.20729, frame 800 by 420 points) shape by shape: 631 were within the tolerances of TR-SMA-005 at first, and 73 in 35 layouts were not; the table has what is left after the rules below (22 diagrams in 14 layouts; median SSIM 0.9869, fifth percentile 0.9449, 22 slides below 0.93, 5 faults of the fill). In the pictures of that first state 59 slides have an SSIM below 0.93, and 20 have a fill that differs. The numbers of nodes are those that differ, the shift is the largest one in percent of the frame. The causes are not known unless the table says so.

| Layouts | Nodes | Shift | What differs |
|---|---|---|---|
| `hierarchy4`, `architecture` | 7, 12 | 17.2 | In PowerPoint all leaves have the same width, and a unit is as wide as its leaves; ours are wider when they are alone in a unit. Our own definitions of this form have unequal leaves in PowerPoint too (`desRow`, `nestAll`), so a part of the form is not known. When the root gives the leaves their width (`for="des"`) and both gaps follow it, the leaves and the gaps of PowerPoint come out exactly, and here too. Open is what makes the upper shape as wide as its row: 23 forms that PowerPoint accepted (a reference to the row, the unit or the leaf, as a value, `equ`, `gte` or `lte`) do not, and both programs agree on them |
| `hierarchy5`, `hierarchy6` | 3 | 4.3 | The bands beside the tree; the tree itself agrees. In PowerPoint the gap between two bands is 0.2 of the root as it is drawn, and the bands do not fill the frame (394.8 of 420 pt, 765.6 of 800 pt); ours scale the gap and the bands together. Not the cause: that a box shrinks with the line that refers to it (`lead…`), which is built and changes nothing here. In `hierarchy5` the width of a band is exactly what is left when the gap of 0.2 of the drawn box is not scaled and the bands and a piece of 0.1 of the box are. No own definition shows such a gap, so the condition is not known |
| `hList2` | 3, 7, 12 | 0.6 | For a column of the width U PowerPoint draws a strip of 0.165 U, a picture of 0.33 U and a body of 0.8218 U, and leaves 0.0133 U at the right. None of 56 forms of our own gives these parts |
| Step Up Process | 3, 7, 12 | 12.7 | PowerPoint keeps a tenth of the box of a step free between two steps (the box is 1.03 times as wide as what is drawn, and 0.887 times as wide as high), here it is a tenth of the whole frame, and the last step, which has no triangle, becomes smaller than the others here. Not the cause, by own definitions: an aspect ratio with a width and a height, parts that are turned or stand above the tile, `op="equ"` on the gap or on `sp`, endless rules on the tile, a space with a size in the gap. `op="equ"` on the size of the tile makes PowerPoint draw the steps over each other. A height of the tile that is a part of its width, or a width that is a part of its height, gives the numbers of PowerPoint, and here as well, so what is missing is the form that lets PowerPoint see that size. In the drawing of PowerPoint all that is drawn is centered exactly, and the last step has the scale of the others. 4,464 forms of a tile (sizes from the frame or from each other, bounds, `des`, `ptType`, pairs of own constraints, rules) were laid out here; PowerPoint got the 166 whose drawing here looks like ours of Step Up and accepted 122 of them. The rules that they showed are built, and none is the missing one. What is missing is known now, but not when it holds. With three changes together, tried one by one in our engine, all three slides are within 0.08 %: the later tiles have the box of the first tile, also when their own content is lower; what stands between two tiles is a tenth of the drawn tile, and not of its box; and whether the lines fit is decided with the content of the later tiles. As a general rule this is wrong: in more than 60 own definitions of such stairs the changes make a difference (sizes from the frame, from each other, as a value, with and without an aspect ratio, content that is narrower or higher than the tile), and there PowerPoint draws what is drawn here without them. A gap that refers to a size that no list gives is not valid in PowerPoint, neither by name nor by the type of the point. Something similar is seen where the root gives a part of the tile a height with `op="equ"` that refers to the tile, and the tile gives it one too: then a tile without an aspect ratio gets smaller evenly in both directions. That is not built, and it was not tried whether it has to do with this layout. See also "A layout that stays open" below |
| Numbered Linear Arrow Process | 3, 7, 12 | 4.2 | In PowerPoint the circle, the arrowhead and the line below get smaller by the same factor in every node (0.861 with 3 nodes, 0.63 with 12), and the text does not. Here only the first node shrinks. An `equ` group of the circles is not the cause: the arrowheads and lines shrink too |
| Vertical Circle List | 7, 12 | 1.2 | In PowerPoint two texts of the second level with the space between them have to fit into 0.2125 of the diameter of the circle, and the font sizes go down to 13 and 10 points (11 and 8 with 12 nodes). Here nothing limits them: 20 and 16 points |
| `target3` | 7, 12 | 2.0 | The texts of the second level share the height down to the end of the smallest ring: 0.9 of the frame in 3 parts, 0.85 in 4. Here the last one has a third or a quarter of the frame, and the others 0.05 of it less |
| `hProcess9` | 1 | 1.3 | |
| Alternating Hexagons, Captioned Pictures, Vertical Accent List, `hProcess4` | 7 | 0.05 | Nearly equal |

**Equal parts of equal units** (Windows 16.0.20729, `equalParts…`). Units in a line or a grid get narrower, and a part of each unit gets lower through its width. When the units have the same height with `op="equ"` (with a reference or as a group) and `op="equ"` without a reference makes the heights of the other parts equal, those parts keep the scale that one unit needed at its full width: with units of 399 pt, a header of 240 pt that overlaps by 0.03 of itself and a part of 299.25 pt it is 399 / (232.8 + 299.25) = 0.75, for two units as for four. The header gets the height that its smaller width gives, also when it is in an equal group itself. With this, Horizontal Action List with 3, 7 and 12 nodes is within 0.01 %. Before, a tight upper bound in the header's own list switched the kept scale off, and 2,170 own definitions without these two groups together did not show why.

Of four probes with 241 own definitions around this rule 93 are within 0.1 %. Open are:

- Only one of the two lengths equal. With equal units alone the parts count with the height of the frame and not with that of the unit (315.0 instead of 299.3 pt). With equal parts alone they keep a smaller scale (169.2 pt with three units).
- A header whose bound is above what its base gives. 120 more own definitions (bases 0.3 and 0.4, 14 bounds and none, with and without the two groups) show that PowerPoint does not lower such a header with its base: it keeps the height of the full width until the bound at the smaller width is lower. With units of 800 pt that become 260.9 pt and a base of 0.4 it is 313.1 pt high with a bound of 1.2, and 320.0 pt with 1.3 and above and without a bound. With the two groups only the first unit does this. Here every header gets the height of its base. The rule above ends at the same place, 320 / 260.9 = 1.23; past it the lower parts are 154.4 pt high in PowerPoint and 297.8 pt here. Below it they are right as long as the first unit has room for them.
- A header whose height only the list of the unit gives: PowerPoint keeps the scale, here it does not. A header bounded in the list of the unit keeps a smaller scale (195.9 pt, here 224.4).
- A third part that is in no group (up to 12.7 %), equal widths of the units or the parts, and equal parts whose group has a reference of its own.
- One unit whose header has no base height, or one that is a value.

**A layout that stays open** (Windows 16.0.20729). Three slides keep the test of the pictures red: `06#14`, `06#15` and `06#16` (Step Up Process). Try none of the following again.

Step Up Process: known.

- What is drawn of a step is 0.9709 of the width of its box and as high as the box. The box is 0.8869 times as wide as high, in the last step as well, which has no triangle. In a frame of 800 x 420 pt it is 372.5 x 420 pt before all shrinks evenly. This follows from the drawings of one, three and four steps when the gap is a tenth of the box, which the two drawings with gaps agree on.
- The gap is 0.1 of the width of that box, and `sp` is -0.765 of its height. Here the gap comes from the 800 pt that the root gives.

Step Up Process: ruled out, besides what the table says (264 own definitions with the sizes of the root, and with and without an aspect ratio).

- A height or width of the tile from its other length, or an upper or a lower bound between them, in the list of the tile or of the root, over a free variable, with `op="equ"`, and with `ptType` or `refPtType`. PowerPoint refuses a definition whose root gives only one of the two lengths that the gap and `sp` refer to, and a tile whose own list gives a length that is no bound with `refPtType`.
- Parts of the tile whose height is bounded by their own width, by that of the tile or by that of another part.
- A lower bound of the height by the width in the list of the tile is drawn here exactly like the slide, but PowerPoint draws it in another way.

Step Up Process: what 12 more probes show (662 own definitions that PowerPoint accepted). The missing form has to do two things: be drawn by PowerPoint like the slide (three steps of 249.3 pt, a distance of 275.0 pt from step to step), and be drawn here as the slide is drawn here (steps of 231.5 pt, a distance of 284.2 pt, the last step 0.68 times as large). Many forms do one of them, none does both.

- PowerPoint draws the last step as large as the first one when `sp` has `op="equ"` and refers to the height of a tile with an aspect ratio, and when `op="equ"` without a reference makes the heights of tiles equal whose own list bounds their width by their height. With an aspect ratio that group alone does not do it. So the last step alone can be explained.
- The gap is a tenth of the step only when PowerPoint sees the fitted size of the tile: its width comes from its height or the other way round, its width is not more than about 1.03 times the one that the aspect ratio allows, the gap refers to the height, or a rule of the root makes the tile narrower. Nearly all of these forms have that gap here too; a few with a rule of 0 for the height collapse here. With a tile as large as the frame the gap is 0.21 to 0.23 of a step in both programs, with every equal group of the tile and its parts (all 64 combinations, with and without `op="equ"` on the gap and on `sp`).
- The nearest one in PowerPoint: a tile with an aspect ratio whose width comes from its height, equal groups for the width and the height of its lower part, and `op="equ"` on the gap and on `sp`. It gives steps of 249.4 pt, a distance of 275.0 and a height of 289.7 (the slide has 289.5). Here it has steps of 235.6 pt and a last one of 249.9. That is not built, because the slides do not change with it.
- Ruled out as well: a tile without an aspect ratio of its own around a part that has one, `sp` from the width, a rule for the width or the height of the tile with a value or a factor, in the list of the root or of the tile. PowerPoint refuses a gap or `sp` that refers to a part inside the tile, and a rule with a `max` there.

**A height from the width, and a width bounded by that height** (Windows 16.0.20729, `picTurn…`). A header in a `composite` whose own list makes its height a part *a* of its width and its width at most *b* times its height goes around: PowerPoint starts with the width without the bound and goes around twice, so at the full width the height is *a* × (*ab*)² of it (when *ab* is under 1), and the width is that of the first turn. What the others need follows from that lower header, so the scale that they keep when the unit gets narrower is larger, or 1. In the narrower unit the header starts with the height that it had before; when the `composite` has a rule for a height it goes around twice more, also in a unit that did not get narrower. A rule for a height with nothing but a `max` counts for this and for the kept scale, although it changes no height. A header with a rule for its height and none for its font size does not go around here: its text makes it higher, and how PowerPoint counts then is open (8.5 % with *b* = 2). `wlte2-after-fontHigh` and `wlte2-before-fontHigh` (8.3 %, and 9.35 % after the limit of the kept scale) are exact with this and are the cases `picTurnBoundAfter` and `picTurnBoundBefore`. So PowerPoint does keep the scale with such a bound; it only needs none for a header that is so low. Of 48 own definitions (*a* 0.3, *b* from 1 to 4, one and three units) 30 are right and 3 more are within 0.5 %. Open: with *b* = 1 PowerPoint goes around once less at the full width and once more in the narrower unit (left as it was here); in one unit alone the others shrink by the scale that a header after one turn needs, here by that after two (up to 3.4 %); and one unit with *b* = 1.5 and no rule at all, where PowerPoint makes the unit 0.8 pt narrower and the header 73 pt wide and not 360 pt (19.9 % before, 35.9 % now, although the height of the header and the lower part are right now).

Of our own definitions, PowerSharp differs in 24 of the 108 that were given to PowerPoint:

- Arcs of connectors between wide shapes in a flow or on a circle, when `diam` is missing, negative or has a value without `op="equ"` (6 cases). Without a diameter PowerPoint draws the smallest arc that is possible. An arrow between boxes that overlap on a circle takes other sides (1 case).
- `op="equ"` without a reference for texts in different rows of a row: PowerPoint gives all of them the width of the smallest after its row shrank (4 cases). With a reference it also places the second level left of the frame or above it, which looks like a fault (9 cases).
- Lines in lines with `fallback` `2D` (3 cases), and a text that refers to a row that refers to a column without a width (1 case).

**Size of a ring on Windows** (16.0.20729; cases `ringRule…` and `ringOverlap…` in `windows.json`). A rule for `diam` lets the circle grow up to its value, and only until the children have their distances; `INF` is no wish for a large circle (`cycle1`). With a negative `sibSp` neighbors overlap, but every second child does not. In a circle of three the neighbors are also every second child, so they just touch (`arrow1`, `arrow5`).

Not the cause of the staircases of Step Up and Step Down Process (a cause is `alignOff`, see below): 45 definitions with every `linDir`, `secLinDir`, `secChAlign` and `chAlign`, and 96 of a `snake` with every `grDir`, `flowDir`, `contDir`, `bkpt` and `off`, agree in both programs. So do 96 with containers that overlap by negative space. None of the 237 gives a diagonal. Nor do 120 more: places and offsets of items and gaps in a `lin`, negative gaps in both directions, a `composite` whose children refer to each other, `hierRoot` and `hierChild` with every alignment. Nearly straight parts of a `cycle` come close, but their steps are uneven. PowerPoint draws its default layout without a word when a definition is not valid, such as one with the same constraint twice: check that the saved deck still has the definition before counting a case.

A size that the root gives to a `composite` two levels down with `for="des"` and without `op="equ"` has no effect in PowerPoint: the `composite` is as large as the box around it (not done yet).

**A size equal to another one in a tree on Windows** (16.0.20729; cases `treeEqualToTheRoot` and `treeAsTheRoot` in `windows.json`). A hierarchy shrinks as a whole, so a width or height with `op="equ"` that refers to an item of the same tree gives what it gives without `op`: the scale of the tree counts once. In a tree inside a `lin`, PowerPoint shrinks one direction only; PowerSharp shrinks both (open).

**Grids on Windows** (16.0.20729; cases `pic…` in `windows.json`, each from a definition of our own).

- `alignOff` of a `snake`: each line starts further along than the one before it, by this part of the length of the first shape and the gap after it. A negative value and `off="ctr"` count nothing. With `bkpt="endCnv"` all lines get the same number of shapes, the largest at which the last line still fits (`picAlignOff…`).
- `begPad` and `endPad` take their length from the lines without a scale. The lines stay centered in the whole frame (`picBeginPad`, `picEndPad`, `picBothPads`).
- With a negative `sp` the lines of a `snake` overlap, by a part that shrinks like the shapes (`picOverlap…`). One shape a line with `alignOff` and a negative `sp` gives the stairs of Step Down Process.
- Everything that stands for a transition is a distance, also a container or a shape. A shape there is drawn in the line, but it is moved with its line, when the lines are aligned in the frame, only if it stood between two shapes of a line at every scale that was tried. Otherwise it stays behind (`picGap…`).
- A rule with a value for a length goes to its value in 32 equal steps in a `snake` and stops at the first step that is enough (`picRule…`). In a row a rule with a factor is halved until less than 0.001 of the factor is left (`picRowRule…`).
- Lines of a `snake` that go back over each other by more than their thickness are aligned by all that they cover (`picLinesOverlap`).
- A `composite` in a `snake` that bounds its own height by its width, or its own width by its height after another bound, is laid out as without this bound. One whose first bound is that of its width is drawn narrower when the snake shrinks, each tile by its own content, and the lines count with the width before (`picTileBound…`, `picTileTallBound`, `picTileOwnContent`).
- With `op="equ"` from above for the height of such tiles all of them take the height of the content of the first tile, also when their own content is higher and has to shrink for it (`picTileEqualContent`, `picTileFirstSmall…`). For the width they take the width that the first tile is drawn with (`picDesEqualWidth`).
- When a line shrinks whose tiles are `composite` items that their content does not fill, the scale comes from the content in the first layout. The tile then gets the size of that content times the scale, and its content is laid out in this smaller box again. What becomes free by that is not used: content of half a tile is drawn with half of the scale, and the line does not reach the edges of the frame (Windows 16.0.20729, 12 own definitions, `halfFilled…`).
- A line or a grid that shrinks and gives one of its children a width with `op="equ"` to its own width, or to a part of it, gets smaller itself: what is left of its width is the drawn width of the child divided by that part. The line is aligned in what is left, and a grid breaks its lines again in it, so PowerPoint draws shapes left of the frame: shapes of 180.9 points in a frame of 800 stand 309.6 points too far to the left. The same holds for heights and for a gap with such a width, and not for a line that is aligned to the left or the top, where nothing is to be seen of it (Windows 16.0.20729, 148 own definitions, `frame…`). For a tile whose content fills only a part of it, the drawn width is the one of the content in the first layout, times the scale (`halfFilledFrame`). The same holds for a grid whose lines go back over each other (`sp` below zero). Not the same yet: a grid in a `composite` whose tiles take half of it (3.8 %); an `op="equ"` to the height of the line that stands in a list further out (12 definitions, 8 to 26 %, as before); and `gte` in the place of `equ` (2 definitions).
- When a grid is smaller than its lines because of such a length, PowerPoint stops placing them (Windows 16.0.20729, 316 own definitions, `stairs…` and `lines…`). It stops after the first shape that goes over the end of what is left, or after the first line that goes over its other edge. A shape after that keeps the place that it had with the full sizes, so it can stand more than a frame away, and a container goes to the place of the first one. The old place is the one in the lines of the last scale that PowerPoint tried, in the whole frame. PowerPoint halves the range of the scale until it is 1/1024 (1/2048 below a half): when the scale is an even number of these parts, the next larger one was tried last, and its lines can hold fewer shapes. What PowerPoint does after the placing is left out too: the lines are not turned around (`grDir`), not made columns (`flowDir`), and the last line is not centered (`off="ctr"`). All that is covered is then aligned in what is left.
- When one `op="equ"` gives all tiles of a grid their height, only one tile whose content is too high is squeezed: the first of those with the highest content, into the box, or into the height of the highest tile before it when that is larger. The others count with their whole content when PowerPoint looks for the scale. In the smaller grid all tiles are drawn with the height of the first one, and what is left of the frame follows from the content of the last one (56 own definitions, all right).
- Open are 11 of these 316 grids, all with seven tiles but the last one. Seven have containers with several in a line that are not placed any more: two in a line with a height equal to half of the frame, whose content fills the tile, from the top left, the top right, the bottom right and with `contDir="revDir"` (25 %, 53 % before); `bkpt="bal"` with a width equal to 0.4 of the frame, with content that fills the tile (15 %, 57 % before); columns of two with a width equal to half of the frame, with content that fills the tile and with content as high as 0.8 of its width (51 %, 94 % before). The eighth is the same `bal` grid with content as high as 0.8 of its width (15 %). Two are columns of two shapes or texts with a width equal to half of the frame, whose last column is short (11 %, 70 % before). The last one has five containers of 0.3 of the width and a height equal to 0.6 of the frame (6 %, 16 % before). PowerPoint seems to count an old size there. No layout of the corpus has such a grid.
- A `composite` in a `snake` or a `cycle` that has no height, or a rule for it with the value `INF`, is as high as its content, also when that is higher than the frame. The container shrinks with it (`picHigh…`, `picEndlessHeight`).
- A part of a hierarchy counts with the bounds of its content, not with its box (`picTree…`).
- In the drawing order a shape without a node has two places when its algorithm is `tx`, and one otherwise (`picOrder…`).

Still different in grids: content that is higher than a tile without an aspect ratio. In a grid that shrinks PowerPoint makes it smaller in both directions, and here only its height (18 own definitions, 4 to 20 %); `op="gte"` that a `composite` gives to a length of a child (PowerPoint leaves it out in 30 small definitions, but not where the length follows a text, so the rule is not known), `alignOff` from a negative reference, a height that a rule made grow (PowerPoint shrinks it with the tile), limits with `lte` in a `composite` that refer to another length than the same one of the `composite` (PowerPoint leaves them out in small definitions, but the same rule here breaks `hList2` and `chevron2`), and gaps with a negative length in a column, where PowerPoint swaps the axes.

**Containers without a thickness in a line on Windows** (16.0.20729; cases `openBox…` in `windows.json`). A `composite` without a height in a row has none: its children that have no height, or one that refers to it, get 0. When the row shrinks in one direction it is laid out again, and then the container is as high as its content was at first, so that children without a height get one; content that is too high for it now is squeezed. The same is true of widths in a column. With `fallback` `2D` the height stays 0. An `op` of `lte` gives no height.

**Content that is larger than a box with an aspect ratio on Windows** (16.0.20729; cases `ratio…` in `windows.json`). A `composite` with `ar` may use all the room around its box. Content that is too large for that room too goes back into the box with the aspect ratio, and both directions get the same scale: content that is 2 % too high stays as it is, content that is 6 % too high is drawn smaller than it would have to be (Increasing Arrows Process, Circle Process). With `horzAlign` or `vertAlign` the box itself goes to that edge (`ratioAligned…`).

**How far content that is too large shrinks on Windows** (16.0.20729; cases `search…` and `ratioSearch…` in `windows.json`). The factor of a `composite` is not the room divided by the content. PowerPoint looks for the largest factor at which the content fits when only the *sizes* of the children are multiplied with it, while a start that comes from the length of the `composite` in the same direction stays (`l` from `w`, `t` from `h`; also through the same length of another child). Then the sizes and the places get this factor, so a part of the room stays free.

- A child of half the height that stands out by 10 % at the top gives 0.9 and not 1/1.1; one that stands out by 10 % at the bottom gives 0.8.
- Starts that are values or come from the length in the other direction, and places that come from `b`, `r` or a center, shrink with the sizes: the factor is the exact one. So it is when no factor is small enough; the search goes down to 0.01 at least.
- Without `ar` only one direction is searched: the height when it is too large, else the width. The other one gets its exact factor.
- With `ar` both directions get one factor. Before that the box grows while it is too small for the content, at most to the longer side of the room: the places grow with it and the sizes do not. The factor is the one that this content needs for the box. This joins the cases `ratioSearch…` with `picAspect…`; in Ascending Picture Accent Process with one node it is 0.13 % off.
- A child whose width is `op="equ"` to its own height, or the other way round, keeps both equal when one of them gets smaller (`searchKeepsSquare`).
- A container without a thickness in a line, whose content had to get smaller, counts with all the room there was and not with what the content covers (`hProcess10`).

Seen in Circle Process, Ascending Picture Accent Process, Bullet Timeline and Name and Title Organizational Chart. Open: one case with `ar` 2.2 whose content stands out at the left and the top differs by 0.3 %.

**Text boxes of a pyramid on Windows** (16.0.20729; cases `pyramid…` in `windows.json`, `pyramid1` and `pyramid3`). A text beside the shape of a level has 65 % of the width of the level, in the middle, and its whole height; in the level with the point it has all of the width. A text beside the pyramid begins at the wide corner of its level. A level that is the text itself has the text rectangle of the trapezoid that is drawn, and the text is fitted into that one.

A letter that is wider than its box makes the font smaller, like a word that would be divided.

**Boxes with larger or smaller content in a tree on Windows** (16.0.20729; cases `treeContent…` in `windows.json`, Name and Title Organizational Chart and Circle Picture Hierarchy). A box of a tree counts with its content, not with the free room around it. When content was too large for its box and had to get smaller, the tree shrinks from the size that this content had then: the box gets that size times the scale of the tree, and the content is fitted into it once more. The same holds in a `snake` (cases `snakeContent…`); there, sizes in a box with `ar` are squeezed once only. Open: with `sp` and `op="equ"` every step of PowerPoint's search changes the boxes, which then differ in one picture (276.1, 274.0 and 270.8 points wide for three equal tiles); PowerSharp uses the full size of the content and squeezes it twice. That is close for Picture Strips, but Bending Picture Blocks and Titled Picture Blocks (2 % off) come out right with the rule without `equ`. Open: in a `lin`, PowerPoint counts the box of such content and not the content when it looks for the scale of the line (two boxes of 0.8 of the width whose content sticks out by 10 % get the scale 0.625, ours 0.71).

**Lines to an ellipse** (16.0.20729; cases `line…Ellipse` in `windows.json`, Radial List). A line with `auto` ends at the outline of an ellipse only when the item is not a space. An ellipse with `alg="sp"` counts as its box, drawn or hidden.

**Heights that follow a text that grew** (16.0.20729; cases `bracket…` in `windows.json`, Bracket List). A rule can make a text higher than its constraint says. A length with `op="gte"` or `op="equ"` that refers to the same length of that text grows with it.

**A length equal to the one of a connector** (16.0.20729; cases `connectorEqual…` in `windows.json`, `lProcess1`). `h` or `w` with `op="equ"` that refers to a connector takes the place of the connector, not the shorter arrow that the paddings leave.

Still different: with an `op` of `gte` or `equ` and without a rule the child has the height and the container has not, and a text with a rule for its height.

**Sizes from above a `composite` on Windows** (16.0.20729; cases `nestedFar…` in `windows.json`). A width, height or place of a child of a `composite` has no effect when an item above the composite declares it with `for="des"`. It has one in two cases: the child has a constraint of its own for the same length, or the constraint has `op="equ"` and refers to the width or height of the item that declares it, and the composite has no such length of its own. What refers to a length without effect sees the whole box (`picNoEffect…`). Bounds (`lte`, `gte`) from above always count, and they also bound the size that a child without one gets. In a `composite` without a height a text has none, and it does not grow either (`nestedFlatText…`).

When the row around the composites shrinks, one such constraint does count: `op="equ"` with a factor of the width or height of the composite itself. It holds for the size that the composite got from the row (cases `picEquShrunk…`). Before the row shrinks it has no effect. That is why one node and three nodes look different.

Measured, but not built: a shape that takes its height from its own width keeps, in a row that shrinks, the height of the first layout. Built as a general rule it moves the shapes of Circle Accent Timeline, so a condition is missing.

**Sizes in a row that shrinks on Windows** (16.0.20729; cases `nestedHeight…`, `nestedWidth…` and `nestedLine…`).

- A height with `op="equ"` that refers to the width of a shape beside it shrinks as that width does, also in a row that shrinks in one direction only.
- A length with `op="equ"` that refers to a container before it follows the size that constraints and scale give to the container, not the size of what is in it.
- The width of a shape in a column without a width stays what it was in the first layout. Neither the scale of the column nor a height that follows a smaller shape changes it.
- A line in a row whose size refers to an item without one has all the room, as if it had no size.
- A row or column with negative space is as long as what it covers, not as long as the sum of its parts.
- In the last layout of a column in a row that had no room, a text with a rule for its own width or height is at most 100 mm wide (`hProcess3` with one shape).

Measured, but not built: a line without a height in a row gives the height 0 to everything that refers to it, except when it has a bound with `gte`. Our own definitions show it in every form that was tried. With this rule `hierarchy4` and `architecture` get shapes without a height, so a condition is missing, and no diagram of the corpus gets better.

**Lengths with a bound on Windows** (16.0.20729; cases `nestedBound…` and `picBound…` in `windows.json`). A bound of a width or height counts only when it refers to a width or a height. One that refers to a place, a margin, a font size, a distance or a user variable has no effect, whether something sets that value or not. What refers to a width or height that has a bound (`lte`, `gte`) does not always see the bound.

- In a line, an item beside the bounded one always gets the length without the bound.
- A grid (`snake`) keeps these rules of a line, and its `sp` sees the sizes of its items without their bounds (`picBoundInGrid`, `picBoundRowInGrid`).
- In a `composite`, items after the bounded one in the tree get the length with the bound, and items before it the length without. With `lte` and the same length of the container (a width bounded by a width) only the first item of the composite gets the length without the bound (tried only where the first item is also the first one that refers to it).
- In a line, a bound from above has no effect when it refers to an item of that line, the bounded one included. One that refers to the line or to something around it has.
- An item of a line can bound its own width by its own height (a circle that stays round). The height may follow the width: it follows the width without the bound. The bound holds again for the height that the line cuts: the shape gets narrower, but the line keeps its scale and the space beside the shape its length. When the height is bounded by the width as well, the width keeps its value (Sub-Step Process).
- In a line, a length that an item sets itself with `op="equ"` from a width or height gives way to one that an item around it sets, as any other length of its own does (`nestedBoundOwn_equal…`). In a `composite` it stays.

Measured, but not built: with a bound on a length that has no value of its own, the first item of a `composite` that refers to it gets 0, and the bounded item has the whole box.

**Content of a `composite` that is too high or too wide on Windows** (16.0.20729; cases `nestedEqual…`). The content shrinks as a whole, except when a shape in it has that length from another length in one of two ways: the shape sets it itself, or an item above the composite sets it with `op="equ"`. An `op="equ"` in the list of the composite does not count (`searchKeepsSquare`). In these two cases nothing shrinks, and each shape is cut at the edge of the box. In a row of several such composites PowerPoint keeps the cut heights of the first layout also after the row shrank; that is measured and not built.

**What follows a shape that shrinks in a `composite` on Windows** (16.0.20729, 179 own definitions; cases `square…` and `squeezed…`, Vertical Curved List). Content that is too wide shrinks in its width only, and content that is too high in its height only. Four things come on top of that:

- A shape whose width and height are equal by `op="equ"` stays square, with the smaller length. The same holds when both have `op="equ"` to the same length of another shape.
- A width or height that refers to the same length of such a square shape follows the smaller value, with and without `op` and whatever the order of the shapes is, also through a chain of references (`squareFollowedInAChain`). The shape keeps the edge or the center that places it: `b` the lower edge, `ctrY` the center, otherwise the upper edge. With `hOff` or `wOff` the length stays as it was.
- A container gets its own box times the scale, not the size of its content, and places its content in that box again.
- Not built: a length that refers to the other length of the square shape (a height to its width) gets larger in PowerPoint by what the square lost (5 to 22 %, 12 definitions). A text with `op="equ"` to the height of the frame, to which the circle refers (8 definitions, 1.3 %). A `conn` among hidden points on a part of a circle is drawn here and not in PowerPoint (18 definitions).

**Lengths equal to the frame in a `composite` on Windows** (16.0.20729, 80 own definitions, all the same; cases `compositeFrame…`). They count when the content does not fit:

- A width with `op="equ"` to the width of the composite, or to a part of it, does not shrink with the others. When the shape goes over the edge by itself at its full size, the others get smaller by that part on top of their scale: a shape from 0.5 to 1.3 of the width makes the scale of the others 1.3 times smaller. What still does not fit of it is cut. Heights do the same.
- A width with `op="equ"` to the height of the composite shrinks, and the height of the composite gets smaller by the same part. The content is aligned in what is left, and a shape that would stand outside is moved in.

**Reversal** (`reversal.json`). The variable `dir` has no effect of its own: the definition asks for it in a `dgm:if` and chooses `linDir`, `grDir` or a negative `spanAng`. An engine that mirrored as well would undo that. `dgm:alg/@rev` is a revision number in the schema (an unsigned integer) and does not reverse anything.

**Hierarchies** (`hierarchy.json`; cases `root-`, `child-`, `aide-` and `line-`)

- `hierRoot` stacks its box, the assistants and the reports, `sp` apart. A child block is the one of the assistants when it shows assistants, wherever it stands in the definition.
- `CtrCh` is the middle between the boxes of the first and the last child root, `CtrDes` that of all descendants. At an edge the root moves outward by `alignOff` times its size.
- Subtrees move together across the flow until their outlines are `sibSp` apart. Along the flow their bounding boxes count.
- With `secLinDir` the children go in pairs: `secSibSp` in the pair, `sibSp` between the pairs.
- A chart that is too large shrinks as a whole with its distances. The search ends at 0.1 % of the box.
- The height of a connector (`h`) shrinks with the chart, also without `op="equ"` (macOS 16.118.1, Horizontal Hierarchy).
- Connectors go from the box of the parent, or the item that `srcNode` names in its root, to the box of the child root. In a box that is a container they go to the first item that shows data and has a shape (`emptyFirst`).

**Connectors** (`routing.json`)

- Without `srcNode` and `dstNode` a connector takes the items before and after it that show data and have a shape. Connectors count as such items, with the place that a shape there would have, and after the last one comes the first. Between groups without `presOf` it therefore goes to other connectors, and has length 0 at the end of the list (`k-tx-0`, `g-def-none`). A connector of a `parTrans` goes from the parent to the child.
- A name that no item has counts as none. A connector is drawn only for a transition that it presents itself.
- Without `begPts` and `endPts`: left and right when the shapes stand beside each other or overlap by less than 2.54 mm across; else the side of one and the top or bottom of the other when a middle is beyond the edge of the other shape; else top and bottom. `auto` in the list is another thing: the point where the line between the centers leaves the shape.
- `radial` in a `cycle` is the point on its circle that is half the width of the shape away from the middle of the shape. Two shapes opposite each other are connected clockwise.
- `stra` in `1D` is a path, in `2D` an arrow whose height is the greater of `hArH` and the stem. Without arrowheads it is a rectangle as high as the stem. `bend` is a path in both, and its box is at least 91,440 EMU wide and high.
- `curve` and `longCurve` are half circles over the line between the points, clockwise and counterclockwise. The pads are lengths of the arc.
- With a constraint `diam` a curve is the shorter arc of a circle of that size through the points; a negative value turns counterclockwise. `diam` of a `cycle` is the circle that it chose, so `refType="diam"` lets the arrows follow the ring (macOS 16.118.1, Text Cycle).
- Defaults: `stemThick` 0.6, `wArH` 0.5 and `hArH` 1 times `h`, each at least 0.1 mm, and a head takes at most half of the arrow (`columnArrows`); `bendDist` half of the way; `begPad` 0.22 and `endPad` 0.25 of it; no arrowhead at the begin and one at the end.

**Text** (`text.json`; cases `text-`, `turn-`, `fit-` and `child-`)

- A transition that a text shows is an empty paragraph with the level of the node that it leads to (macOS 16.118.1, Bubble Picture List).
- A shape without bullets: anchored in the middle, centered, with `parTx…`, `txAnchorVert` and `txAnchorHorz`. A shape with a bullet: at the top and at the side where lines begin, with the parameters whose names end in `Ch`, in all of its paragraphs.
- Levels from the second on have bullets and the secondary font size. `stBulletLvl` 1 gives them to the first too and moves all by a level; 0, 2 and 3 are the same. The variable `bulletEnabled` is not needed.
- The indent of a level is a multiple of 57,150 EMU that grows with the font size. Lines have 90 % of their height, with 35 % after a paragraph and 15 % after one with a bullet.
- `txBlDir` `vert` sets `vert="vert"` and keeps the box and its margins.
- `autoTxRot` is `upr` without the parameter. Shape rotations of 0° to 45°, 135° to 225° and 315° to 360° keep the box of the text along the width, the others turn it by a quarter; 45° and 135° belong to the former. `grav` turns the text by 180° between 90° and 270° and leaves it at these two. The box of the text goes around the center of the shape with it.
- Lines are as high as the font says: ascender, descender and line gap of `hhea`, not the 1.2 of other slide text. Method: one, two and three lines without margins in boxes of 60, 77, 95 and 97 mm with a rule that shrinks the text, and the size that PowerPoint chose; the error is one point, 0.3 % to 1.7 %. The rule holds for Arial, Calibri, Cambria, Candara, Consolas, Constantia, Ebrima, Gabriola, Georgia, Impact, Segoe UI, Tahoma, Times New Roman, Trebuchet MS and Verdana. Courier New is 2.9 % higher (1.048 to 1.049 instead of 1.020 with the 90 %).
- Not measured: an alignment that the text of the node declares wins over the parameters; the text of a shape that `rotPath` turns is fitted as if the shape stood upright.

**Shapes** (`output.json`, `connectors.json`)

- A turned shape gets the largest rectangle that fits its box after the turn. So the constraints of a slanted text give the box around it, not its own sides (Circle Accent Timeline).
- A hidden shape (`hideGeom`) is drawn only when it is for the text of a node. A shape with one side of 0 is drawn, one with both sides of 0 is not.
- A hidden text goes into the last visible `sp` shape before it that shows the same nodes, also when that stands in another container: one shape with the geometry of the visible item and the text box of the hidden one (macOS 16.118.1).
- An `sp` shape and a connector that show a node repeat the text of the nearest visible `tx` shape that shows the same node first (`repeatText`, `repeatTextFirst`). A hidden text goes by the first node that it shows (`hiddenTextOfFirst`).
- `chOrder` `t` puts the items below their container, the last first, and holds for everything inside. Each shape goes to the front of the list of the whole diagram, and `zOrderOff` counts the other way round there (`orderZComp2` and the other cases that begin with `order`).
- `zOrderOff` counts two places for each shape, one for the shape and one for its text. A shape that shows no node has one place, unless its algorithm is `tx`; whether its `presOf` has an axis makes no difference (our own definitions, Windows 16.0.20729, cases `picOrder…`). The shapes move one after the other, when the container is complete whose direct child has the `zOrderOff`; then every shape in it that still waits moves. A shape with one place that stands at the end in its direction already waits for the next container. Of 180 definitions that were measured 177 agree; the other three have a text without `presOf` whose place is not explained (Windows 16.0.20729).

**Known differences.** The engine gives other shapes than PowerPoint in these cases. Those with names from the corpus decks are in the list of `CorpusLayoutTests`.

| Case | What PowerPoint does | State |
|---|---|---|
| `r6-base`, `r7-rootrev`, `r7-itemvars`, `r7-newvar`, `r7-dropvar` | saved an empty drawing | nothing to compare |
| `r4-lbl1`, `r8-asst` | starts connectors for a child of the document, or for a parent in the same row, at other points | open |
| `r6-sty1` | other font sizes for text of several levels in transition shapes | open |
| `r9-org` | another place for `lin` with a `hierRoot` inside, in a `hierRoot` | open |
| `lin` in a `lin`, whose items have no height | gives the items the height of the root | open |
| Hierarchy for `ptType="none"` | uses a layout of its own | nothing to compare |
| `radial` outside of a `cycle` | another point | open |
| `curve` between large shapes that overlap in a `cycle` | another pair of sides | open |
| Text shown by an item whose algorithm is not `tx` | draws the text with a size | drawn with the size of the constraint; the size that PowerPoint chooses is not measured |
| `gte` against the other length of the item itself | makes the other length smaller, never the first one larger | done (`picRatio…`) |
| `equ` for widths of different size | gives all the first width once the row is scaled | open |
| `sp` items of different size in a `cycle` | share the circle by their sizes | open |
| `cycle` with a small span | does not let the radius grow without end | open |
| `zOrderOff` on a text without `presOf` | another order | open |
| A column in a row with `fallback` `2D` whose rows are a fraction of its width | makes the column as wide as its rows, takes the fraction of that width again, and centers the result | open; a definition of ours must give the column its own width instead (Sub-Step Process) |
| A row in a row with a negative space at its end | the outer row takes the length of the inner one with its spaces | the spaces at the ends count only in the row that they stand in |
| Font rules of the root for two groups of shapes | another size in some of them | open |
| Accents of `pyra` | did not accept a definition of ours that names its accent items, on Windows and on macOS | the background begins at the narrow corner of its level and the text at the wide one, as in PowerPoint's own Basic Pyramid (macOS 16.118.1); `pyraAcctPos` `bef` is the mirror image, not measured |

**Check.** The observations in the test classes under `tests/PowerSharp.Rendering.Tests/SmartArt`, the decks of the corpus in `Oracle/CorpusLayoutTests.cs`, and the first layouts of the library in `Library/ListLayoutTests.cs` and `Library/ProcessLayoutTests.cs`, and every verified layout of the catalog in `Library/CatalogLayoutTests.cs`, all within the tolerances of TR-SMA-005. The largest shift in the four layouts of the library is below 0.9 % of the frame.

## Differences from the standard

**Rule (SR-SMA-126).** None found so far. PowerPoint opens definition parts that follow ECMA-376 part 1 clause 21.4 and writes their content back unchanged (`smartart-row`, `smartart-pictures`). The section above lists definitions that it does not accept, one of which, a layout node without `alg`, the schema allows. In the data part it adds `phldr="1"` to the properties of the document point, presentation points with their connections, and the extension above, all of which the standard allows.
