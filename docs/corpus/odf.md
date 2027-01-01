# ODF corpus

The ODP, OTP and FODP files that the tests of OpenDocument use (spec 23, TR-ODP-001): which program wrote them, what is in them, and what is missing.

[corpus/odf/manifest.json](../../corpus/odf/manifest.json) lists each file with its hash, license, program, version, features, the archive of its references and the slides with a picture. `CorpusManifestTests` in `tests/PowerSharp.Conformance` keeps the list complete: each program gives each feature, or the list says under `missing` why not. The files are in the corpus store and not in git, see [corpus.md](../testing/corpus.md).

## What is there

475 files. 459 of them were made for this corpus from 289 decks that the corpus had in other formats; the other 16 were there before for other tests and have no references here. Licenses: 80 MPL-2.0, 395 MIT; a file has the license of its deck.

| Written by | ODP | OTP | FODP | Together |
|---|---|---|---|---|
| LibreOffice | 273 | 33 | 42 | 348 |
| PowerPoint | 127 | 0 | 0 | 127 |

For 309 of the 459 files there is the PPTX file that PowerPoint makes of them. The others have none for one of these reasons:

- PowerPoint opens neither an FODP file nor the OTP files of LibreOffice: 75 files.
- It refuses the ODP file of LibreOffice, and the entry says so: 57 files.
- It opens the file and cannot save it as PPTX: 7 files of LibreOffice with charts of Office 2016.
- The privacy scan finds a name or a path in the PPTX file that the source does not have, so it is left out: 11 files.

There are 1435 pictures of slides by LibreOffice, 960 pixels wide and at most eight of a file. Slides with the date or the time of today have no picture, nor do slides that LibreOffice draws white all over, because such a picture does not say whether the slide is empty or something is missing. The notes of the entry name these slides.

## Features

The number of files with each feature. `OldFormatCorpus.cs` says which tags of the scanner make a feature.

| Feature | PowerPoint | LibreOffice |
|---|---|---|
| `action` | 7 | 22 |
| `animation` | 17 | 61 |
| `chart` | 17 | 47 |
| `comment` | 0 | 1 |
| `connector` | 6 | 14 |
| `custom-shape` | 97 | 271 |
| `custom-show` | 3 | 7 |
| `encryption` | 0 | 0 |
| `extrusion` | 1 | 1 |
| `fill-gradient` | 10 | 348 |
| `fill-hatch` | 0 | 2 |
| `fill-picture` | 5 | 22 |
| `fontwork` | 0 | 2 |
| `footer` | 0 | 18 |
| `formula` | 2 | 1 |
| `group` | 45 | 121 |
| `hyperlink` | 7 | 17 |
| `ink` | 0 | 0 |
| `line` | 0 | 14 |
| `macro` | 0 | 1 |
| `media` | 5 | 17 |
| `notes` | 10 | 348 |
| `ole` | 3 | 8 |
| `picture` | 31 | 125 |
| `sections` | 0 | 7 |
| `signature` | 0 | 0 |
| `table` | 29 | 81 |
| `table-template` | 12 | 1 |
| `transition` | 12 | 23 |
| `version-1.1` | 0 | 32 |
| `version-1.2` | 0 | 31 |
| `version-1.3` | 0 | 36 |
| `version-1.4` | 0 | 249 |

## What is missing

- Apache OpenOffice, Calligra, Collabora Online, Google Slides, LibreOffice 6.4 to 26.2, ONLYOFFICE. This program is on no computer of the project. A file of it must come from somebody who has it, with a license.
- PowerPoint: `comment`, `fill-hatch`, `fontwork`, `footer`, `ink`, `line`, `macro`, `sections`. PowerPoint 16.0 saved the decks with it as ODP, and its files do not have it: it writes footers as frames of the page and lines as other shapes, and leaves out the rest or writes it as something else.
- PowerPoint: `version-1.1`, `version-1.2`, `version-1.3`, `version-1.4`. PowerPoint writes files without the version of OpenDocument that they follow, so the tag is conformance:odf-unknown.
- LibreOffice: `ink`. LibreOffice 26.8 saved the decks with it as ODP, and its files have a picture of the ink.
- LibreOffice, PowerPoint: `encryption`. No file is in the corpus. The interop job has LibreOffice write files with a password and opens them when it runs (LibreOfficeEncryptionTests).
- LibreOffice, PowerPoint: `signature`. A program drops the signature of a deck that it saves, and a new one needs a certificate and a person at the program. Nobody has made one yet.

## Open differences

Each file is read and saved again, and the records or the XML are compared (`OdpRoundTripTests`). What the comparison leaves out is in the chapter of the format. These differences are known and open; [open-differences.json](../../tests/PowerSharp.Conformance/Corpora/open-differences.json) has the numbers, and a file with more of them fails the test.

| Files and number of differences | Why |
|---|---|
| `libreoffice-smartart-missing-bullet-powerpoint-odp` (9), `extension-table-properties-powerpoint-odp` (8), `header-footer-no-title-powerpoint-odp` (8) | The pictures of the slides on a handout master are written before its header and footer, and PowerPoint writes them behind. They do not overlap. |
| `libreoffice-smartart-turned-shape-flat-diagonal-libreoffice-odp` (1) | The skew of a turned shape is lost. The model has none. |
| `animations-builds-libreoffice-odp` (38), `animations-builds-libreoffice-otp` (38), `animations-structures-libreoffice-fodp` (10), `animations-structures-libreoffice-odp` (10) | LibreOffice names the sounds of effects, three in the first file and one in the second, and does not put them into the package. PowerSharp leaves such a sound out and reports it. The sound was the only thing that waited for its effect, so the comparison drops the identifier of the effect, and the later ones get another number: that makes most of the differences. |
| `built-backgrounds-powerpoint-odp` (4) | The gradients of PowerPoint have names like `a258`; gradients of the theme are written beside them under other names. |
| `built-media-libreoffice-odp` (3), `built-media-libreoffice-otp` (3), `transition-settings-libreoffice-odp` (8) | LibreOffice writes the sound of a transition twice, in the style of the page and among the animations. PowerSharp writes it in the style. |
| `built-smartart-styles-libreoffice-odp` (12) | The transparency of gradients gets names with other numbers. |
| `embedded-font-full-libreoffice-odp` (1), `embedded-font-full-libreoffice-otp` (1), `embedded-font-subset-libreoffice-fodp` (7), `embedded-font-subset-libreoffice-odp` (1) | The data of embedded fonts is only written when the option to embed fonts is set. |
| `libreoffice-picture-kinds-odp` (2), `table-inset-borders-libreoffice-odp` (6), `variant-pptm-libreoffice-otp` (2) | LibreOffice writes pictures in its own format SVM, which the library does not read. They are left out and reported. |
| `math-notes-resaved-powerpoint-odp` (5) | A cell with a list without a bullet gets a paragraph, the table loses the name of a template that is not there, and the objects get other numbers. |
| `pictures-frames-resaved-libreoffice-odp` (1), `pictures-frames-resaved-libreoffice-otp` (1) | LibreOffice says in an attribute of its own that a frame is hidden on the screen and in print. PowerSharp writes the standard layer for hidden shapes. |
| `pictures-frames-resaved-powerpoint-odp` (6) | An empty placeholder for a picture has an empty picture in the file of PowerPoint, and its layer for hidden shapes has another name. |
| `placeholder-patched-first-in-z-order-powerpoint-odp` (8) | PowerPoint writes a placeholder without a size as 0. PowerSharp gives it the place of its layout. |
| `powersharp-objects-resaved-libreoffice-fodp` (2) | LibreOffice writes a frame without the object that was in it. It becomes a shape. |
| `smartart-corpus-01-powerpoint-odp` (1), `smartart-layout-hierarchy5-powerpoint-odp` (1) | One place is 0.01 mm beside the one in the file, because the model counts in EMU. |
| `table-layout-and-borders-libreoffice-odp` (6) | A table that is turned loses its angle, because the model has none for a table. PowerPoint cannot turn a table either. |
| `table-layout-and-borders-powerpoint-odp` (1) | PowerPoint writes no list of fonts in `content.xml`. PowerSharp writes one. |

## Differences of the pictures

`OdfCorpusVisualTests` draws the 1,435 slides and compares them with the pictures of LibreOffice 26.8 (RR-ODP-004). **The test fails.** Measured on 2027-01-01:

| | Slides | Median SSIM | 5th percentile | Below 0.90 |
|---|---:|---:|---:|---:|
| Wanted | | 0.95 | 0.90 | |
| All | 1,435 | 0.983 | 0.750 | 230 |
| Files with `chart` in their name | 336 | 0.904 | 0.685 | 162 |
| The others | 1,099 | 0.989 | 0.885 | 68 |

Most of the distance comes from charts. An ODF chart without a place for its plot area, legend and titles leaves the layout to the program, and LibreOffice chooses other places, sizes and steps of an axis than PowerPoint, which PowerSharp follows. Known causes besides:

- LibreOffice draws 3D charts with right angles, and its rounded shapes and arcs have other outlines.
- LibreOffice gives the cells of PowerPoint's tables bullets and another size of text (`built-tables-styles-powerpoint-odp`).
- PowerPoint writes `presentation:background-visible="false"` beside the fill of a background. LibreOffice leaves the background white; PowerSharp draws the fill, which the deck had in PowerPoint (`frames-transitions-3-powerpoint-odp`).
- A chart with bars and an area: the two programs take the list of categories from different places (`drawing-order-powerpoint-odp`).
- Not done in PowerSharp: shapes inside a chart document, minor grid lines without `chart:interval-minor-divisor`, the colors of the sides of extruded shapes.

## Making the files again

`eng/windows/Old-Formats.ps1` makes them, see [windows-tasks.md](../dev/windows-tasks.md). It leaves out files in which the privacy scan finds a name or a path, and files of more than 12 MB: an FODP file holds its charts and pictures without compression. To add a file of another program, such as Apache OpenOffice:

1. Add it with `tools/corpus`, the program and version that wrote it, and the tag `feature:odf-corpus`.
2. Run `CorpusManifestTests` with `POWERSHARP_UPDATE_SNAPSHOTS=1`, which writes `files`.
3. Take the program out of `missing`, and name it in `Applications` of `OldFormatCorpus.cs`.
