# Import lint rules PSL3101 to PSL3106

What an import left that another way of importing does better (spec 31 section 12.5). The rules look only at slides and shapes that an import made. Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below.

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PSL3101

- Name: `SlideCreatedByPDFImportHolds`
- Meaning: Slide created by PDF import holds many shapes.
- Severity: info
- Cause: The page has many paths or single letters, and an editable import makes a shape of each.

Remediation: Import the page again with importPdfPages and mode "pictureWithText", and delete this slide; the finding names the page of the file.

## PSL3102

- Name: `TextContainsUFFFDOrPrivate`
- Meaning: Text contains U+FFFD or private-use characters produced by import.
- Severity: warning
- Cause: The PDF file does not say which letters some glyphs stand for, so the import wrote replacements.

Remediation: Import the page again with importPdfPages and textMode "outlines" or "hybrid", or correct the text by hand with setText.

## PSL3103

- Name: `FragmentedText`
- Meaning: Fragmented text: adjacent single-line text boxes with the same formatting that read as one paragraph or column.
- Severity: info
- Cause: A PDF file holds lines, not paragraphs, and the import could not tell that these lines belong together.

Remediation: Apply the suggested mergeTextBoxes operation, which makes one text box of the lines in reading order.

## PSL3104

- Name: `ImportedPagePictureWithoutTextLayer`
- Meaning: Imported page picture without a text layer (not searchable).
- Severity: info
- Cause: The page is a scan or was imported as a picture, so its text cannot be searched or read aloud.

Remediation: Import the page again with importPdfPages and mode "pictureWithText" in a host that can recognize text, or write alternative text for the picture.

## PSL3105

- Name: `ChartImportedWithoutEmbeddedWorkbook`
- Meaning: Chart imported without an embedded workbook (data not editable).
- Severity: info
- Cause: The chart was imported with embedWorkbook none, or its workbook was removed.

Remediation: Import the chart again with importWorkbookChart and embedWorkbook "full" or "referencedRanges" if its data has to be editable.

## PSL3106

- Name: `ImportedTextUsesFont`
- Meaning: Imported text uses a font that was substituted on import.
- Severity: info
- Cause: The font of the PDF file was not in it, and the computer of the import did not have it.

Remediation: Set a font of the theme with formatText, or install the font on the computers that show the deck.
