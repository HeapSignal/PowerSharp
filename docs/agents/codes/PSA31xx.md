# Import error codes PSA3101 to PSA3114

The errors of the import operations and of `describe_import_source` (spec 31 section 12.4). They reject the request, which then changes nothing. Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below.

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PSA3101

- Name: `ImportSourceUnavailable2`
- Meaning: Import source unavailable.
- Severity: error
- Cause: The host has no blob of this name, the data URI is not valid, or the path is not one that the host allows.

Remediation: Name a blob that the host registered, a data: URI within the size limit, or a path inside the allowed folders; describe_import_source shows whether the source can be read.

## PSA3102

- Name: `SourceInvalidOrUnsupported`
- Meaning: Source invalid or unsupported.
- Severity: error
- Cause: The bytes are not a file of the kind that the operation reads, or the file is damaged.

Remediation: Check the kind of the file with describe_import_source, and use the operation for it: importPdfPages, importHtml or importHtmlSlides, importWorkbookTable or importWorkbookChart.

## PSA3103

- Name: `SourceIsEncrypted`
- Meaning: Source is encrypted.
- Severity: error
- Cause: The PDF file or the workbook opens only with a password.

Remediation: Ask the user to give the password to the host, or for a copy without a password. Operations never take a password.

## PSA3104

- Name: `PageSelectionInvalid`
- Meaning: Page selection invalid.
- Severity: error
- Cause: The member pages is no list of pages and ranges, or names a page that the file does not have.

Remediation: Use one-based pages such as "1-3,5,9-" within the page count that describe_import_source reports, or "all".

## PSA3105

- Name: `PDFPermissionsDenyMode`
- Meaning: PDF permissions deny the mode.
- Severity: error
- Cause: The author of the PDF file does not allow to extract its content.

Remediation: Use mode "picture" if the file allows printing, or ask the user for the owner password, which the host has to hold.

## PSA3106

- Name: `WorksheetNotFound`
- Meaning: Worksheet not found.
- Severity: error
- Cause: The workbook has no sheet of this name; names are compared without regard to case.

Remediation: Choose one of the sheet names that the error lists in expected; describe_import_source lists them too.

## PSA3107

- Name: `CellRangeInvalid`
- Meaning: Cell range invalid.
- Severity: error
- Cause: The reference cannot be read, names several areas or an unknown name, or has only hidden cells.

Remediation: Give a single area in A1 form such as "Sheet1!A1:D20", or a defined name of the workbook, that has cells which are shown.

## PSA3108

- Name: `CellRangeTooLarge`
- Meaning: Cell range too large.
- Severity: error
- Cause: The range has more than 10,000 cells or more rows or columns than a table may have.

Remediation: Import a smaller range, or split it across several slides with one importWorkbookTable operation each.

## PSA3109

- Name: `ChartNotFound`
- Meaning: Chart not found.
- Severity: error
- Cause: The sheet has no chart of this name or index, or the chart that is refreshed was deleted from the workbook.

Remediation: Choose one of the chart names or indexes that the error lists in expected, or import another chart if it was deleted from the workbook.

## PSA3110

- Name: `InputTooLargeForOneOperation`
- Meaning: Input too large for one operation.
- Severity: error
- Cause: A PDF import selects more than 200 pages, an HTML document has more than 1 MiB, or a workbook exceeds the limits.

Remediation: Split the import into several operations: fewer pages of a PDF file, or a part of the HTML document each.

## PSA3111

- Name: `LayoutUnsuitable`
- Meaning: Layout unsuitable.
- Severity: error
- Cause: The layout has no placeholder for text, or the presentation has no slide master.

Remediation: Pick a layout with a body placeholder from describe_template, or leave the member layout out to use the default.

## PSA3112

- Name: `TextBoxesCannotBeMerged`
- Meaning: Text boxes cannot be merged.
- Severity: error
- Cause: A target is not a text box, or the targets are on different slides or in different groups.

Remediation: Merge only text boxes of one slide that are in the same group; leave out pictures, placeholders and shapes with a geometry of their own.

## PSA3113

- Name: `ModeUnavailableInThisHost`
- Meaning: Mode unavailable in this host.
- Severity: error
- Cause: The host gave the importer nothing that draws pages.

Remediation: Use mode "editable" or "auto". The modes "picture" and "pictureWithText" need a host that can draw pages.

## PSA3114

- Name: `TargetNotRefreshable`
- Meaning: Target not refreshable.
- Severity: error
- Cause: The target is no table or chart, does not say where it came from, or came from another kind of source.

Remediation: Import the table or chart again with recordProvenance true from a source of the same kind, and delete the old one; later refreshImported can update it.
