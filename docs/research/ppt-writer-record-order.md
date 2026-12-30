# Records that PowerPoint writes in a PPT file

The writer stories S22.19 and S22.20 have to produce what PowerPoint expects. This note lists what PowerPoint 16.0 build 20625 (Office Home & Business 2019 retail, 32-bit) wrote. The source is the 19 PPT decks that the reader stories T22.04, T22.08, T22.12 and T22.15 made with PowerPoint scripts. The order and the values below are read from their records. Nothing here was tried in the other direction: no file of ours was opened in PowerPoint yet.

## Placeholder text is not in the slide list

FR-PPT-319 and FR-PPT-400 say that title and body text goes to the slide list with an `OutlineTextRefAtom` in the shape, "as PowerPoint does". This build does not do so: none of the 19 decks has a text in a `SlideListWithTextContainer` or an `OutlineTextRefAtom`. The text of every placeholder is in its client text box, and `SlidePersistAtom.cTexts` is 0. Decide this before T22.19.04 and correct the two requirements if the client text box is chosen. The reader accepts both forms.

## Persist objects

The order in the stream is: document, main masters (all of them first, then the content masters of the first master, then those of the second), notes master, slides, notes pages, object storages, `PersistDirectoryAtom`, `UserEditAtom`. The files have one user edit.

## Document container

Children in this order; those in brackets are there only when they have content.

1. `DocumentAtom` (version 1, 40 bytes). `serverZoom` is 5/10 or 1/2.
2. [`ExObjListContainer`]. Its atom holds the largest `exObjId`.
3. `DocumentTextInfo` (`Environment`): `Kinsoku` (instance 2) with `KinsokuAtom` (instance 3, value 1); font collection; `TextCharFormatExceptionAtom` `80 00 40 00 00 00 00 00`; `TextParagraphFormatExceptionAtom` `00 00 00 08 2E 00 00 00 02 00 00 00`; `TextSpecialInfoDefaultAtom`; `TextMasterStyleAtom` of type 4.
4. [`SoundCollectionContainer`] (instance 5).
5. `DrawingGroupContainer`.
6. `SlideListWithText` instance 1 (masters).
7. `DocInfoList`: [view records], then one `ProgTags` with [string tags], `___PPT12`, `___PPT10` and [`___PPT9`].
8. `HeadersFooters` instance 3 (slides), then instance 4 (notes).
9. `SlideListWithText` instance 0 (slides).
10. [`SlideListWithText` instance 2 (notes)].
11. [`SlideShowDocInfoAtom`] (version 1, 80 bytes), [`NamedShows`]. No deck has these together with item 10, so the order of the two items is not measured.
12. [`RoundTripCustomTableStyles12Atom`], `EndDocumentAtom` (empty).

A `FontEntityAtom` has the font index as its instance. The last four bytes for Calibri are `00 00 04 22`, for Arial `00 00 04 00`.

`SlidePersistAtom.flags` is 0 for masters. For slides and notes it is 4; one slide without shapes has 0. Slide identifiers start at 256, and notes identifiers also start at 256 in a list of their own. Master identifiers start at 0x80000000.

## Main masters and content masters

`SlideAtom` (geometry 1, placeholder types `01 02 07 09 08`, no master, flags 2); one or more `ColorSchemeAtom` of instance 6; `TextMasterStyleAtom` of the types 0, 1, 2, 4, 5, 6, 7, 8; `RoundTripOArtTextStyles12Atom`; `Drawing`; `ColorSchemeAtom` of instance 1; [`CString` instance 3, the name]; `ProgTags`; `RoundTripTheme12Atom`; `RoundTripColorMapping12Atom`; then

- on a main master: `RoundTripOriginalMainMasterId12Atom`, `CString` instance 2 (template name);
- on a content master: `RoundTripContentMasterInfo12Atom`, whose instance is the number of the layout, `RoundTripCompositeMasterId12Atom`, `CString` instance 2.
- PowerPoint also keeps some layouts as `RoundTripContentMasterInfo12Atom` records inside the main master, with `RoundTripContentMasterId12Atom` on the slides (seen in `ppt-review`, `ppt-views`, `ppt-media`, `ppt-ole` and `ppt-browse`). Our writer always uses separate content masters.

The two identifier atoms hold a small number (1 for the first master). It links masters, layouts and slides and is not the master identifier of the slide list. A content master repeats the drawing of its main master, that is the title, body, date, footer and slide number placeholders; the placeholders of the layout itself are only in the XML of the round-trip record. No deck has a title master, so its form is not known from here.

Style levels 2 to 5 of the types 0, 1, 2 and 4 hold only what differs from the level in front of them. The types 5 to 8 hold a level number in front of each level and what differs from the title or body type.

## Slides and notes pages

A slide has `SlideAtom` (geometry 0x10 and no placeholder types on all 661 slides, whatever their layout; flags 7, on three slides 3), [`SlideShowSlideInfoAtom`, 16 bytes], `Drawing`, `ColorSchemeAtom` instance 1, [`CString` instance 3], `ProgTags`, `RoundTripCompositeMasterId12Atom`. The color scheme is there even when it is the one of the master; FR-PPT-403 asks for less.

`NotesAtom` has version 1. On the notes master its slide reference is 0x80000000 and its flags are 2; on a notes page they are the slide identifier and 7.

## Drawings and shape identifiers

- Drawing number *n* has the cluster *n*. Its patriarch is shape 1024 × *n*, and 1024 × *n* + 1 is kept for the background shape even when there is none. The other shapes follow.
- `OfficeArtFDG.csp` counts the patriarch and the shapes without the background; `spidCur` is the last identifier used. `cspidCur` of the cluster is `csp` + 1. `cspSaved` of the `OfficeArtFDGGBlock` is the sum of `csp`, `cidcl` the number of clusters + 1.
- The background shape stands behind the `OfficeArtSpgrContainer`, not in it.
- Flags of `OfficeArtFSP`: patriarch 0x005, background 0xC00, placeholders of masters 0xA00, placeholders of slides and notes pages 0x220. Date, footer and number items of a notes page are text boxes (type 0xCA) with 0xA00 and a `RoundTripHFPlaceholder12Atom` in place of a `PlaceholderAtom`.
- The small client anchor is top, left, right, bottom.
- `PlaceholderAtom.position` counts from 0 on masters and notes pages and is -1 on slides.
- The default properties of the `DrawingGroup` are `81 01 04 00 00 08 83 01 00 00 00 08 BF 01 10 00 10 00 C0 01 01 00 00 08 FF 01 08 00 08 00 01 02 02 00 00 08`, followed by `OfficeArtSplitMenuColorContainer` with `04 00 00 08 01 00 00 08 02 00 00 08 F7 00 00 10`.

## Text

The order in a text box is `TextHeaderAtom`, characters, `StyleTextPropAtom` or on a master `MasterTextPropAtom`, meta-characters, `TextSpecialInfoAtom`, `TextRulerAtom`. An atom of characters is left out when the text is empty; the style and special information atoms then still cover one character. Every run list covers the text and its terminating character.

A slide number, date, footer or header field is one character `*`. PowerPoint writes it as `TextCharsAtom`, although it fits in a `TextBytesAtom`.

## What PowerPoint reads and what it refuses

Measured on 2026-12-28 with PowerPoint 16 for macOS, which opened PPT files of this library and saved them as PPTX. Records were exchanged one at a time between a file of PowerPoint and one of ours until the cause was left. Nothing of this was repeated with PowerPoint for Windows.

- **Property streams.** PowerPoint refused every file, or offered to repair it, while the strings of `GKPIDDSI_HEADINGPAIR` and `GKPIDDSI_DOCPARTS` in `\005DocumentSummaryInformation` were padded to four bytes. [MS-OSHARED] has unaligned strings there (`VtVecHeadingPair`, `VtVecUnalignedLpstr`), unlike [MS-OLEPS] for other vectors. With packed strings the same files opened.
- **Layouts of content masters.** PowerPoint ignores the package in a `RoundTripContentMasterInfo12Atom` when the layout has a `p:extLst`, and names all layouts "Blank", "1_Blank" and so on; placeholders of the slides then have no parent. An `a:extLst`, `mc:AlternateContent` and transitions in the layout do no harm.
- **`metroBlob`.** PowerPoint ignores the package without `drs/downrev.xml`, and also when the attributes `shapeCheckSum` and `textCheckSum` are absent. With both attributes empty it takes tables, fills, effects and 3D from the package, and the text from the binary shape. Formats that only DrawingML has for text (highlight, gradient text, warps) come back only with the right `shapeCheckSum`, whose computation is not public.
- **Time nodes.** PowerPoint drops the `ExtTimeNodeContainer` tree of a slide when `HashCodeAtom` does not match the `AnimationInfoAtom` records. It also drops the main sequence of a sound that a click on it plays too, unless its shape has an `AnimationInfoAtom` with `fPlay`. For such a sound PowerPoint writes `00 00 00 07`, the flags 0x100 (0x104 when it starts by itself, 0x1000 more when it is hidden while it does not play), no sound, no delay, the order, and the number of slides (0 for one, 999 for all).
- **Text of a stand-in.** In the package of a shape whose binary form is a picture of its effects, PowerPoint writes a space for a line break of the binary text.
- **CD sound.** PowerPoint for macOS offers to repair a file with an `ExCDAudioContainer`, also when the record is one that PowerPoint for Windows wrote. `ppt-media.ppt` without its linked files brought up the question, and opened when the CD sound was taken out too.
- **ActiveX controls.** PowerPoint for macOS opens a file with `ExControlContainer` records of this library without a repair and draws the controls. It shows one notice, because macOS has no ActiveX: "Some controls on this presentation can't be activated. They might not be registered on this computer."
- PowerPoint for macOS writes one main master with all layouts as `RoundTripContentMasterInfo12Atom` in it, an empty user name in `CurrentUserAtom`, and property streams that are filled up to 4,096 bytes.
- Charts, SmartArt and tables survive PowerPoint's own PPT files because the shape that stands for them has a `metroBlob` with `drs/e2oDoc.xml` and the parts of the chart or diagram. This library writes that for tables only.
- **Style of free text.** Text of the type "other" outside of placeholders takes its size and indents from the `TextMasterStyleAtom` of the document environment, not from the one of the master. The masters of `ppt-shape-types.ppt` say 13 points and the environment 18; text without a size of its own that was put into its shapes is drawn with 18 points. No deck of PowerPoint for Windows has such text with two different styles, but its conversions of the empty shapes state no difference either. A written text states what differs from either style.
- **Patterns.** PowerPoint for macOS turns a pattern fill or line of a PPT file into a picture that is tiled, also for its own files, unless the shape has a `metroBlob`.
- **Contrast and brightness.** PowerPoint for macOS shows them in steps of 2 %, PowerPoint for Windows with the exact value of the file.
- **Long alternative text.** The DrawingML in a `metroBlob` of PowerPoint has only the first 1,500 characters of an alternative text; PowerPoint takes the text of the binary shape.
- **Transitions.** For a transition that PowerPoint 2010 or later added, PowerPoint for macOS writes a fade in the binary atom. This library writes the nearest older transition (spec 22, section 5.7).
- **Row heights.** PowerPoint does not make the rows of a PPT table higher. When the group is lower than the text needs, it makes the text smaller until it fits: rows of 10 points turned text of 14 points into text of 2. A table of a PPTX file gets higher rows instead, so the writer states the heights that the layout service measured, in the cells, the group and the `metroBlob`.
- **Groups.** PowerPoint for macOS wants to repair a file in which an `OfficeArtSpContainer` has the flag `fGroup` without being the first of an `OfficeArtSpgrContainer` (2026-12-29). The round-trip tests check each file for it. It also wants to repair `team-authored/ppt-media` itself, which PowerPoint for Windows wrote.
- **Print settings.** `PrintOptionsAtom` has five bytes. The order was measured on 2026-12-29 from files that PowerPoint for macOS 16.118.1 wrote, because the repository has no copy of [MS-PPT]: one deck was saved as PPT with these attributes of `p:prnPr`.

  | `p:prnPr` | Bytes |
  |---|---|
  | no element | no record |
  | `prnWhat="handouts1"` | `09 02 00 00 00` |
  | `prnWhat="handouts2" clrMode="gray"` | `02 01 00 00 00` |
  | `prnWhat="handouts3" clrMode="bw"` | `03 00 00 00 00` |
  | `prnWhat="handouts4" hiddenSlides="1"` | `07 02 01 00 00` |
  | `prnWhat="handouts6" scaleToFitPaper="1"` | `04 02 00 01 00` |
  | `prnWhat="handouts9" frameSlides="1"` | `08 02 00 00 01` |
  | `prnWhat="notes" clrMode="clr"` | `05 02 00 00 00` |
  | `prnWhat="outline" hiddenSlides="0"` | `06 02 00 00 00` |
  | `prnWhat="slides" clrMode="gray" hiddenSlides="1" scaleToFitPaper="1" frameSlides="1"` | `00 01 01 01 01` |

  No setting gave 1 in the first byte. With these bytes PowerPoint for macOS opens a file of this library, saves it as PPTX and as PPT, and keeps the settings (two decks).
