# PPT corpus

The PPT, PPS and POT files that the tests of the binary format use (spec 22, TR-PPT-001): which program wrote them, what is in them, and what is missing.

[corpus/ppt/manifest.json](../../corpus/ppt/manifest.json) lists each file with its hash, license, program, version, features, the archive of its references and the slides with a picture. `CorpusManifestTests` in `tests/PowerSharp.Conformance` keeps the list complete: each program gives each feature, or the list says under `missing` why not. The files are in the corpus store and not in git, see [corpus.md](../testing/corpus.md).

## What is there

501 files. 470 of them were made for this corpus from 313 decks that the corpus had in other formats; the other 31 were there before for other tests and have no references here. Licenses: 102 MPL-2.0, 399 MIT; a file has the license of its deck.

| Written by | PPT | PPS | POT | Together |
|---|---|---|---|---|
| LibreOffice | 169 | 0 | 0 | 169 |
| PowerPoint | 316 | 8 | 8 | 332 |

For 460 of the 470 files there is the PPTX file that PowerPoint makes of them. PowerPoint refuses 4 of the others, all written by LibreOffice, and their entries say so. The PPTX files of the remaining 6 are left out, because the privacy scan finds a name or a path in them that the source does not have. There are 1450 pictures of slides by PowerPoint, 960 pixels wide and at most eight of a file.

These slides have no picture, and the notes of the entry name them:

- Slides with equations, because PowerPoint draws their delimiters larger in a remote session than at the screen.
- Slides with the date or the time of today.
- Slides that PowerPoint draws white all over, because such a picture does not say whether the slide is empty or something is missing.

Before the run, `Old-Formats.ps1 -Stage session` draws slides again that the corpus has pictures of, and stops when they differ. `made-with.json` in each archive says in which kind of session of Windows the pictures were made.

## Features

The number of files with each feature. `OldFormatCorpus.cs` says which tags of the scanner make a feature.

| Feature | PowerPoint | LibreOffice |
|---|---|---|
| `action` | 44 | 16 |
| `activex` | 0 | 0 |
| `animation-2002` | 37 | 16 |
| `animation-97` | 27 | 0 |
| `audio` | 17 | 0 |
| `build-list` | 39 | 169 |
| `comment` | 5 | 4 |
| `connector` | 13 | 6 |
| `custom-geometry` | 5 | 36 |
| `custom-show` | 7 | 3 |
| `encryption` | 6 | 0 |
| `extrusion` | 1 | 1 |
| `fill-gradient` | 10 | 10 |
| `fill-pattern` | 6 | 0 |
| `fill-picture` | 7 | 151 |
| `group` | 39 | 80 |
| `handout-master` | 10 | 0 |
| `hidden-slide` | 6 | 1 |
| `hyperlink` | 26 | 16 |
| `incremental-save` | 0 | 0 |
| `ink` | 0 | 0 |
| `macro` | 3 | 0 |
| `notes` | 30 | 169 |
| `ole` | 10 | 25 |
| `ole-link` | 2 | 0 |
| `picture-dib` | 0 | 0 |
| `picture-emf` | 9 | 23 |
| `picture-jpeg` | 12 | 2 |
| `picture-png` | 208 | 151 |
| `picture-wmf` | 3 | 1 |
| `placeholder-body` | 33 | 15 |
| `placeholder-center-title` | 24 | 0 |
| `placeholder-chart` | 3 | 2 |
| `placeholder-clip-art` | 3 | 0 |
| `placeholder-master-body` | 316 | 156 |
| `placeholder-master-center-title` | 0 | 0 |
| `placeholder-master-date` | 305 | 169 |
| `placeholder-master-footer` | 305 | 169 |
| `placeholder-master-header` | 29 | 169 |
| `placeholder-master-notes-body` | 30 | 169 |
| `placeholder-master-notes-slide-image` | 30 | 169 |
| `placeholder-master-slide-number` | 305 | 169 |
| `placeholder-master-subtitle` | 0 | 153 |
| `placeholder-master-title` | 317 | 165 |
| `placeholder-media` | 3 | 0 |
| `placeholder-notes-body` | 27 | 169 |
| `placeholder-notes-slide-image` | 27 | 169 |
| `placeholder-object` | 23 | 0 |
| `placeholder-org-chart` | 3 | 0 |
| `placeholder-picture` | 0 | 0 |
| `placeholder-subtitle` | 25 | 15 |
| `placeholder-table` | 4 | 0 |
| `placeholder-title` | 48 | 23 |
| `placeholder-vertical-body` | 10 | 7 |
| `placeholder-vertical-object` | 0 | 0 |
| `placeholder-vertical-title` | 10 | 7 |
| `round-trip-theme` | 321 | 0 |
| `shadow` | 10 | 11 |
| `table` | 22 | 16 |
| `title-master` | 0 | 0 |
| `transition` | 30 | 169 |
| `video` | 1 | 0 |
| `word-art` | 1 | 2 |

## What is missing

- PowerPoint 97, PowerPoint 2000, PowerPoint 2002, PowerPoint 2003, PowerPoint 2004 for Mac, PowerPoint 2007, PowerPoint 2010. This program is on no computer of the project. A file of it must come from somebody who has it, with a license.
- PowerPoint: `activex`. The PPT file that PowerPoint makes of the deck with a control holds the path of a user folder, so it stays out of the store.
- PowerPoint: `ink`, `picture-dib`. PowerPoint 16.0 saved the decks with it as PPT, and its files do not have it: it writes ink as a picture, and a BMP picture in another format.
- PowerPoint: `placeholder-master-center-title`, `placeholder-master-subtitle`, `placeholder-picture`, `placeholder-vertical-object`, `title-master`. PowerPoint 16.0 saved decks with every layout that it still makes, and its files do not have it. A title master needs PowerPoint 2003 or older.
- LibreOffice, PowerPoint: `incremental-save`. Both programs write the whole file at each save. A file with more than one edit needs PowerPoint 2003 or older with fast saves.
- LibreOffice: `encryption`. LibreOffice 26.8 writes a PPT file without encryption, although it was given a password (docs/corpus/security.md).
- LibreOffice: `activex`, `animation-97`, `audio`, `fill-pattern`, `handout-master`, `ink`, `macro`, `ole-link`, `picture-dib`, `placeholder-center-title`, `placeholder-clip-art`, `placeholder-master-center-title`, `placeholder-media`, `placeholder-object`, `placeholder-org-chart`, `placeholder-picture`, `placeholder-table`, `placeholder-vertical-object`, `round-trip-theme`, `title-master`, `video`. LibreOffice 26.8 saved the decks with it as PPT, and its files do not have it.

## Open differences

Each file is read and saved again, and the records or the XML are compared (`PptRoundTripTests`). What the comparison leaves out is in the chapter of the format. These differences are known and open; [open-differences.json](../../tests/PowerSharp.Conformance/Corpora/open-differences.json) has the numbers, and a file with more of them fails the test.

| Files and number of differences | Why |
|---|---|
| `libreoffice-smartart-linear-rule-vert-powerpoint-ppt` (1), `libreoffice-smartart-turned-shape-flat-diagonal-powerpoint-ppt` (1), `placeholder-index-match-powerpoint-ppt` (3) | The identifier that a shape had in PPTX is not written again, or another one is. The cause is not known yet. |
| `libreoffice-smartart-missing-bullet-powerpoint-ppt` (8) | The notes master names a slide, which PowerSharp does not write, and the presentation gets the records of PowerPoint 2002 for a font that only they name. |
| `built-backgrounds-powerpoint-ppt` (2) | A slide that says in a record of its own that it has the color mapping of its master loses that record, and its flag for the colors of the master is set. The colors are the same. |
| `built-comments-legacy-libreoffice-ppt` (5), `comments-legacy-libreoffice-ppt` (1), `comments-threaded-legacy-libreoffice-ppt` (1) | LibreOffice writes the list of the authors of comments into a place that the standard does not name; PowerSharp writes it where the standard has it. The comments get other numbers. |
| `built-shapes-effects-libreoffice-ppt` (62) | Flags of extruded shapes: the light on the front face, and that the center and the axes of the rotation are fixed. |
| `built-shapes-presets-powerpoint-ppt` (1) | A rule that only says that a shape is a callout (`OfficeArtFCalloutRule`) is not written. The shape has the outline of a callout. |
| `conformance-text-transitional-libreoffice-ppt` (1) | The defaults for the text of new shapes that only the extension of PowerPoint 2000 has are not kept. |
| `embedded-font-full-powerpoint-ppt` (2), `embedded-font-subset-powerpoint-ppt` (1) | The data of embedded fonts is only written when the option to embed fonts is set. |
| `extension-table-properties-libreoffice-ppt` (1) | The list of the authors of comments goes to the place that the standard gives it. |
| `header-footer-notes-powerpoint-ppt` (4) | The handout master loses the defaults of its header and footer, and gets the time of its creation. |
| `placeholder-patched-type-fallback-powerpoint-ppt` (1) | A centered title is written as a title. |
| `powersharp-objects-resaved-libreoffice-ppt` (4), `powersharp-objects-resaved-libreoffice-ppt` (1, written twice) | LibreOffice writes an object that cannot be read. The shape stays and the object is left out. |
| `text-visual-features-libreoffice-ppt` (10) | Two links that stand side by side and have the same address are written as one. |
| `theme-components-libreoffice-powerpoint-ppt` (4) | A subtitle and an object are written as the placeholder for a body, and one shape gets another identifier. |
| `theme-components-powerpoint-ppt` (2) | The color mapping of the master, and a layout with a theme of its own, which is written as an override of the theme of the master. |

## Making the files again

`eng/windows/Old-Formats.ps1` makes them, see [windows-tasks.md](../dev/windows-tasks.md). It leaves out files in which the privacy scan finds a name or a path, and files of more than 12 MB. To add a file of another program, such as PowerPoint 2003:

1. Add it with `tools/corpus`, the program and version that wrote it, and the tag `feature:ppt-corpus`.
2. Run `CorpusManifestTests` with `POWERSHARP_UPDATE_SNAPSHOTS=1`, which writes `files`.
3. Take the program out of `missing`, and name it in `Applications` of `OldFormatCorpus.cs`.
