# Viewer matrix

Which program shows which output, and how that is checked (spec 35 section 9.15, NFR-NFR-240 to NFR-NFR-247). A check of the nightly workflow runs by itself; the manual checks run once per release and are recorded below.

## Outputs and viewers

| Output | Viewer | Check | Where |
|---|---|---|---|
| PPTX, ODP, PPT | LibreOffice, current and previous release | Every fixture of `corpus/compat` is converted to PDF; pages of the cross-check decks are compared | nightly, `libreoffice`: `tools/CompatRunner/LibreOfficeOpenCheck.cs`, `LibreOfficeCrossCheckTests` |
| PPTX | LibreOffice | The round-tripped corpus opens with the same slides and shapes | nightly, `libreoffice`: `tools/LibreOfficeCheck` |
| PPTX | PowerPoint for Windows, Microsoft 365 | The round-tripped corpus opens without a repair | nightly, `powerpoint`, on the reference runner; skipped until it exists |
| PPTX, PPT | PowerPoint for Windows, the installed version | Every fixture of `corpus/compat` opens without a repair; results in the [PowerPoint matrix](powerpoint-matrix.md) | nightly, `powerpoint`: `tools/CompatRunner/PowerPointOpenCheck.cs`; also by hand on any PC with PowerPoint |
| PPTX, PPT | PowerPoint 2007 to 2024, PowerPoint for Mac | Fixtures of `corpus/compat` | manual, list A |
| PDF | Poppler, MuPDF | Each page is compared with the managed rasterizer | nightly, `export-viewers`: `PdfVisualTests` |
| PDF | PDFium | Every family of the compatibility corpus as PDF 1.7 and PDF 2.0 opens in the viewer of Chromium with all its pages | nightly, `svg-browsers` (Chromium): `tools/CompatRunner/BrowserChecks.cs` |
| PDF | PDFium | The same comparison as with Poppler | `PdfVisualTests` with `POWERSHARP_PDFIUM`; no nightly job has the program yet |
| PDF | pdf.js | The same files open in the viewer of Firefox, which is pdf.js, with all their pages, and it draws something on each | nightly, `svg-browsers` (Firefox): `tools/CompatRunner/BrowserChecks.cs` |
| PDF | Acrobat Reader, macOS Preview | | manual, list B |
| PDF/A, PDF/UA | veraPDF | Conformance | nightly, `verapdf` |
| SVG | Chromium, Firefox, WebKit | Each slide is compared with the managed rasterizer; axe-core | nightly, `svg-browsers`: `SvgVisualTests`, `SvgAccessibilityTests` |
| SVG, HTML5 | Chromium, Firefox, WebKit | Every family of the compatibility corpus opens without an error and draws something | nightly, `svg-browsers`: `tools/CompatRunner/BrowserChecks.cs` |
| HTML5 | Chromium, Firefox, WebKit | Pages, player, security policy and axe-core | nightly, `web-browsers`: tests in `PowerSharp.Export.Web.Tests/Visual` |

## Manual checklist for a release

Make the files first; each list says which. Record every line in the table at the end, also those that pass.

### A. PowerPoint

`CompatFixtures` in `tools/PowerSharp.CorpusGen` builds the files, and `corpus/compat/manifest.json` says what each must show; `tools/CompatRunner/LibreOfficeOpenCheck.cs --out <folder>` writes all of them. For PowerPoint 2007 SP3, 2010, 2013, 2016, 2019, 2021, 2024, Microsoft 365 and the current PowerPoint for Mac:

1. Open each PPTX and PPT file. No repair prompt and no message about unreadable content may appear.
2. Compare the slide with the `expected` text of the manifest. In versions older than a feature the fallback must be visible.
3. Save a copy of `charts`, `smartart` and `math` and open it again.

### B. PDF viewers

Export the fixtures `text`, `tables`, `charts`, `pictures`, `effects-and-3d`, `math` and `hyperlinks` as PDF 2.0, PDF/A-4 and PDF/UA-2. For Adobe Acrobat Reader, macOS Preview, Chrome (PDFium) and Firefox (pdf.js), all in their current version:

1. Open each file. No error or repair message may appear, and Acrobat Reader may not ask to save on closing.
2. Look at every page: text, fonts, gradients, shadows and transparency are as in the PNG export.
3. Follow a link and an outline entry, search for a word and copy a paragraph.
4. In Acrobat Reader, the PDF/A bar appears for PDF/A-4, and Read Out Loud follows the reading order.

`dotnet run tools/CompatRunner/BrowserChecks.cs -- --out <folder>` writes the fixtures as PDF 1.7 and 2.0 and opens them in the engines of Chrome and Firefox by itself; what this list adds are the appearance, the links and the search.

### C. SVG and HTML5

The nightly jobs cover the engines. On an iPhone and an Android phone, open the exported HTML presentation, page with a swipe, and play one animation and one video.

## Record

| Release | Date | Viewer and version | List | Result | Issue |
|---|---|---|---|---|---|
| | | | | | |
