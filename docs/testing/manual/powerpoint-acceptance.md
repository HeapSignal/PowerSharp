# PowerPoint acceptance run

Checks that PowerPoint opens what PowerSharp writes without a repair (TR-PPTX-003, TR-PPTX-009; T21.16.03). PowerPoint is scripted, so the run is a
tool and a script; it needs Windows with PowerPoint installed.

## Procedure

1. Fetch the corpus: `dotnet run --project tools/corpus -- fetch`, or use a cache that is already there.
2. Prepare the files, outside the repository:

   ```bash
   dotnet run tools/PowerPointCheck/PowerPointCheck.cs -- --out <folder> --input <deck with embedded fonts>
   ```

   For each cached corpus file of the PPTX family that is neither hostile nor malformed, and each `--input` deck, the folder gets the input, the round
   trip that copies unchanged parts, the round trip that writes every part, the Strict output, the flat XML output and, for a deck with embedded
   fonts, the deck without the first of them. The corpus has no deck with embedded fonts, so make one in PowerPoint (save with "Embed fonts in the
   file") and pass it with `--input`. A damaged deck is added as a negative control.
3. Check them:

   ```powershell
   $app = New-Object -ComObject PowerPoint.Application
   ./tools/PowerPointCheck/Check-PowerPoint.ps1 $app <folder> <report.tsv>
   ```

   Each file is opened read-only with `OpenAndRepair` off, so a file that PowerPoint would have to repair is refused. The run passes when every file
   opens with its number of slides and the damaged control is refused. A deck that PowerPoint refuses as it is (`input-refused`) says nothing about the
   outputs made of it. Never commit the folder.
4. Decks that tests make: run the tests below with `POWERSHARP_POWERPOINT_DECKS` set to an existing folder outside the repository, which gets one deck
   for each fixture, and check that folder as in step 3. No run of these decks is recorded yet.

   | Decks | Tests |
   |---|---|
   | `binding-*.pptx`, templates that were bound (TR-ENH-003, T40.09.05) | `BindingFixtureTests` of PowerSharp.Tests |
5. Record the run below: date, PowerPoint version and build, numbers and every exception.

## Runs

### 2026-12-22, PowerPoint 16.0 build 20625 (32-bit, Office Home & Business 2019 retail)

62 corpus decks and one deck with embedded Georgia and Consolas; 317 files. Every file opened with its number of slides, the damaged control was
refused, and the outputs of the deck without one embedded font opened. Exceptions: PowerPoint refuses `team-authored/placeholder-patched-cameo` and
`team-authored/placeholder-patched-layout-header-slide-image` as they are (hand-patched decks, see their manifest notes), and so all outputs of them.

The first run found two writer defects, both fixed before the run recorded here:

- The Strict output of a deck with an OLE object had the graphic-data URI `http://purl.oclc.org/ooxml/presentationml/ole`; PowerPoint writes
  `http://purl.oclc.org/ooxml/officeDocument/oleObject` and refuses the other.
- The flat XML output of a template, show or macro-enabled deck kept that content type; PowerPoint writes only the presentation content type there and
  refuses the others ("its file extension has changed").

Not covered: Microsoft 365 and other PowerPoint versions, PowerPoint for Mac and the web, and LibreOffice (TR-PPTX-013).

### 2026-12-29, PowerPoint 16.0 build 20729 (32-bit, Office Home & Business 2019 retail)

| Files | Opened | Found |
|---|---|---|
| PPTX and its variants: 183 decks, 918 files | All that open as input | A Strict deck with an extended chart was refused; fixed |
| PPT files of the conformance suites | 719 of 719 | 103 of 775 were refused before; the causes are below |
| Encrypted decks saved again (Agile and Standard), with the password | 356 of 360 | The other four come from the two `placeholder-patched` decks of the run of 2026-12-22, which PowerPoint refuses as they are |
| ODP files: 178 decks in three versions and two profiles | 1,068 of 1,068 | 24 were refused before, and PowerPoint dropped most shapes of the others without a word; fixed |

Causes of the refused PPT files, all fixed: the layout of `PrintOptionsAtom`, the form of the screen tip of a link, the place of the header and footer defaults, the order of the comment authors, date
format 13, and a restart time of a kiosk show other than 5 minutes ([spec 22](../../spec/22-ppt-binary-io.md)).

ODP files that open and still lose something in PowerPoint: `legend-order` loses 12 charts with a trend line of the type `moving-average` (ODF 1.3 and later), and `table-layout-and-borders` the five tables of
slides 2 and 10, which have merged cells. `eng/interop/open-in-powerpoint.ps1` counts the shapes and takes these two as `-AllowedLoss`.

Signatures: a PPTX file signed by PowerSharp has valid content and an untrusted certificate, as expected of a test certificate. A signed PPT file opens and shows one signature, but PowerPoint calls the content
damaged. With `?ContentType=` in the `URI` of each reference it calls it changed instead (T32.17.02).

### 2026-12-28 and 2026-12-29, PowerPoint for macOS 16.118.1 (build 16.118.26121929)

The main branch of those days plus the changes that this run led to. The scripts of the procedure need Windows, so each deck was opened by a script that saves it again as PPTX or PDF, and what came back was compared with what went in: slides, shapes,
text, animations, transitions, charts, comments and the number of parts of each kind. There was no damaged control. `POWERSHARP_POWERPOINT_DECKS=<folder>` makes `FeatureDeckTests` and the acceptance tests write their decks.

| Decks | Number | Result |
|---|---|---|
| Corpus decks with every part written from the model | 120 | All opened without a question; nothing lost but embedded fonts. A result for each file: [PowerPointOpenCheck.md](../../../tests/PowerSharp.Conformance/Shapes/PowerPointOpenCheck.md) |
| ODP and PPT decks of the corpus, saved as PPTX | 17 | All opened without a question; nothing lost |
| Decks that the library builds, one for each feature (`FeatureDecks`) | 46 of 47 | All opened without a question after the repairs below; nothing lost. The deck with the region map was left out, and the two signed decks were saved as PDF only |
| Merges | 18 | [merge.md](merge.md) |
| Bound templates (`BindingFixtureTests`, T40.09.05) | 7 | All opened without a question; nothing lost: slides, text, shapes, the chart with its workbook and the picture |
| Animated charts and SmartArt that were edited (`GraphicEditInvariantTests`, T20.13.06) | 1 | Opened without a question; the saved copy has the same effects, targets and build entries on all 9 slides |
| Formatting along the inheritance chain (`corpus/formatting/inheritance`, T10.22.04) | 2 | Both opened without a question; 44 slides |
| Strict output | 123 | [strict-output.md](strict-output.md) |

Defects that the run found, all repaired before the last calls:

- A reply among the older comments without `timeZoneBias` in `p15:threadingInfo` brings up the repair question. Every reply gets one now, and a file that has none is repaired when it is loaded (PS0410).
- A Strict deck with percent strings in a chart brings up the repair question ([strict-output.md](strict-output.md#percentages-of-charts)).
- Shape numbers that two shapes of a slide had were made different in the model, but a slide that nobody edited was copied as it was.
- The names of functions in equations were italic.

The repaired comments give the same moments after PowerPoint has saved them, with offsets of -5:00 and +5:30.

Exceptions: PowerPoint for macOS drops embedded fonts when it saves (`embedded-font-full`, `embedded-font-subset`), also from the deck that PowerPoint itself has made.

Signed decks: PowerPoint opens decks with an RSA and with an ECDSA signature without a question. What it says about the signatures was not looked at.

C2PA manifests: PowerPoint opens a deck with a manifest in the part `/powersharp/provenance/manifest.c2pa`, which earlier builds wrote, without a question and keeps the part and its relationship. It opens a deck with the entry
`META-INF/content_credential.c2pa` without a question, too, and leaves the entry out when it saves. The deck was made by the library (`provenance-part` of `FeatureDecks`, 11 slides).

Not covered: PowerPoint for Windows with these builds; decks with web links, linked files, passwords, macros or ActiveX controls, which bring up a notice of their own; decks with more than 40 slides; the region map chart; the slide show, sounds, videos and
objects, which need a person.

### 2026-12-29, PPT files and inserted pictures, PowerPoint for macOS 16.118.1 (build 16.118.26121929) and LibreOffice 26.8.4.1

**PPT (T22.26.03, TR-PPT-003).** With `POWERSHARP_POWERPOINT_DECKS=<folder>` the conformance suites write each PPT file into `<folder>/ppt`. `eng/interop/open-in-libreoffice.sh <folder>/ppt` opens all of them in LibreOffice; a step of the nightly job `libreoffice`
does the same and has not run yet. The files were made from the main branch of 2026-12-29.

| Files | Written | Opened by LibreOffice | Given to PowerPoint, all opened without a question |
|---|---|---|---|
| Corpus decks, `PptxDowngradeTests` | 174 | 174 | 124 |
| The same without the round-trip records | 174 | 174 | 124 |
| The same with the tag of PowerSharp, `LosslessPptRoundTripTests` | 174 | 174 | 124 |
| PPT files of the corpus, `PptRoundTripTests` | 20 | 20 | 9 |
| Feature decks, `PptOpenTests` | 47 | 47 | 45 |
| `ConversionMatrixTests`: PPT, PPS and POT | 117 | 117 | 12 |
| `CrossFormatRoundTripTests` | 1 | 1 | 1 |
| `VbaRoundTripTests` | 1 | 1 | 0 |
| Together | 708 | 708 | 439 |

LibreOffice refused a file that was cut off and one of random bytes, so the check can fail. The other 269 files were not given to PowerPoint: files with web or file links, macros, ActiveX controls, CD sounds or linked media, the region map, more than 40 slides, two
decks that PowerPoint refuses as PPTX already, and slide shows and templates (`.pps`, `.pot`), which may start a show or a new presentation. Both programs count the same slides in all 439. A run on 2026-12-28 with 137 files of the corpus gave the same answer.

One defect was found, not in opening: PowerPoint opens `sections-shows.ppt` and saves it as PPT and PDF, but writes no file when it is told to save it as PPTX. Of ten decks with one setting each, only the one with print settings does the same. For handouts with 6 slides
and frames the library writes `08 04 00 00 00` into `PrintOptionsAtom`, and PowerPoint `04 02 00 00 01`. The reader of the library assumes the same wrong layout. Repaired on 2026-12-29.

Not opened anywhere: the PPT files that the robustness and determinism tests make in memory and never hand out.

**Inserted pictures (T14.25.04, TR-IMG-022).** `PowerPointOpenTests` of PowerSharp.Integration.Tests writes one deck for each way into `<folder>/pictures`.

| Deck | Pictures | PowerPoint |
|---|---|---|
| `raster` | PNG three times (stretched, cropped to an ellipse, contained), JPEG, GIF, BMP, TIFF | Opened without a question; saved again with all pictures |
| `svg` | SVG with a fallback that the library drew | Opened without a question. PowerPoint keeps the SVG image when it saves and leaves the fallback out, as in its own files |
| `placeholder` | PNG in a picture placeholder and in a content placeholder | Opened without a question; saved again with both pictures |
| `linked` | PNG with a link to a file that does not exist | Opened without a question (2026-12-29) |

**SmartArt without a drawing (T18.27.06).** The ten decks of `NoServiceSaveTests` (`<folder>/smartart-no-service`) opened again without a question, and each file that PowerPoint saved has a drawing with the changed text and the new child.
