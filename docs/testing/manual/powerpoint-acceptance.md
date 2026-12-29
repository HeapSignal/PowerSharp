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

### 2026-12-28 and 2026-12-29, PowerPoint for macOS 16.118.1 (build 16.118.26121929)

Commit 260afd2e3 plus the changes that this run led to. The scripts of the procedure need Windows, so each deck was opened by a script that saves it again as PPTX or PDF, and what came back was compared with what went in: slides, shapes,
text, animations, transitions, charts, comments and the number of parts of each kind. There was no damaged control. `POWERSHARP_POWERPOINT_DECKS=<folder>` makes `FeatureDeckTests` and the acceptance tests write their decks.

| Decks | Number | Result |
|---|---|---|
| Corpus decks with every part written from the model | 120 | All opened without a question; nothing lost but embedded fonts |
| ODP and PPT decks of the corpus, saved as PPTX | 17 | All opened without a question; nothing lost |
| Decks that the library builds, one for each feature (`FeatureDecks`) | 46 of 47 | All opened without a question after the repairs below; nothing lost. The deck with the region map was left out, and the two signed decks were saved as PDF only |
| Merges | 18 | [merge.md](merge.md) |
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
