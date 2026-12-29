# Formatting along the inheritance chain

What PowerPoint draws for shapes, placeholders and backgrounds that take their formatting from every level of the chain of [spec 10 §6.1](../../../docs/spec/10-fill-line-effects-3d.md) (T10.22.04, TR-FMT-002, TR-FMT-011). `EffectiveFormattingTests` of PowerSharp.Conformance compares the effective values with it.

| File | What |
|---|---|
| `inheritance.py` | Writes the three decks and the cases, and reads what is drawn from PowerPoint's PDF files |
| `cases.json` | Each shape and each background with the colors inside, at the right and below, and the width, color, dashes, cap and join of the line |

| Deck | What |
|---|---|
| `inheritance-shapes` | Placeholders of four layouts on two masters. The master gives everything through `p:spPr` or through `p:style`, the layouts change a part of it, and each slide changes another part |
| `inheritance-grounds` | Style references 0 to 3 and 1000 to 1003, single parts of a line over a style, effects, group fills, backgrounds, `useBgFill` |
| `inheritance-range` | Style references behind the last entry of the theme (4, 5 and 1004). **Not opened in PowerPoint** and without cases: no file that PowerPoint is known to accept has such an index, and a question on its screen stops everybody who uses it |

The theme has a fill, a line and a shadow of its own look for each index, so that a color tells its source. Shadows are sharp and lie 20 pt to the right or below.

The first two decks are in the corpus store as `team-authored/inheritance-shapes` and `team-authored/inheritance-grounds`.

## What was read

On 2026-12-29 PowerPoint 16.118.1 for macOS 27.3.1 opened the first two decks without a question and wrote them as PDF; Poppler 26.08.0 drew the pages. PowerPoint for Windows was not used.

- Colors: from the picture at three quarters of the width and height, and 12 pt beside the shape at the right and below.
- Lines: from the paths of the page. PowerPoint writes a line as a stroke or as the area that it covers. `dash` is the length of a dash with its caps in line widths, 0 for a solid line; PowerPoint fits the dashes into each side, so 7 stands for the preset with 8. The cap shows only in dashes and the join only in a solid line, else they are `null`. A square cap cannot be told from a flat one.

Rules that came out of it and that PowerSharp did not follow before:

- The style reference of a level comes directly after what that level declares and before the next level. A `p:style` of the layout placeholder wins over the `p:spPr` of the master placeholder.
- `lnRef` with index 0 takes the line away, but its width and dashes still come from the next levels when the shape declares a color. `effectRef` with index 0 takes the effects of the next levels away. `fillRef` with index 0 was seen only without a next level.
- A fill of the shape itself wins over `useBgFill`, and `useBgFill` wins over the style reference. It was seen with solid fills only.

Not read: 3D formats, compound lines, line ends and fills other than solid ones, which are compared elsewhere or not at all.

Author: PowerSharp team. License: CC0-1.0.
