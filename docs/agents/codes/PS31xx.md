# Import diagnostics PS3101 to PS3157

What the imports of PDF, HTML and workbooks report (spec 31 section 8.4). A code is reported once per page or name, with a count. Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below.

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PS3101

- Name: `PdfXrefRepaired`
- Meaning: Cross-reference rebuilt by scanning; {objects} objects recovered.
- Severity: warning
- Cause: The table that says where the objects of the PDF file are is missing or does not fit the file.

Remediation: The cross-reference table or stream was missing or damaged, so the importer rebuilt it by scanning the file for objects. The result is normally complete; re-save the PDF from its source application, or repair it with a PDF tool, to remove the warning.

## PS3102

- Name: `PdfStreamLengthCorrected`
- Meaning: Stream /Length wrong; corrected.
- Severity: warning
- Cause: A stream of the PDF file is longer or shorter than its dictionary says.

Remediation: The /Length entry of a stream did not match its data, so the importer found the real end of the stream by scanning. No content is lost; re-export the PDF with a conforming writer to correct the entry.

## PS3103

- Name: `PdfObjectMissing`
- Meaning: Missing, free or cyclic reference read as null.
- Severity: warning
- Cause: The PDF file refers to an object that it does not hold, that it marks as free, or that refers to itself.

Remediation: An indirect reference pointed to a missing, free or self-referencing object and was read as null, so the content that depends on it may be absent. Check the page for missing items and re-export the PDF from its source.

## PS3104

- Name: `PdfSyntaxRecovered`
- Meaning: Non-conforming syntax or value tolerated.
- Severity: warning
- Cause: The PDF file has a value or a notation that the standard does not allow but whose meaning is clear.

Remediation: The file used syntax or a value that the PDF specification does not allow, and the importer tolerated it by using a default or the nearest valid form. Re-export the PDF with a conforming writer if the page looks wrong.

## PS3105

- Name: `PdfFilterUnsupported`
- Meaning: Unknown filter or unavailable external stream: {filter}.
- Severity: warning
- Cause: A stream names a filter that the importer does not know, or its data is in another file.

Remediation: A stream uses a filter that PowerSharp does not decode, or its data is kept in an external file, so the stream was skipped. Re-export the PDF with the common filters (Flate, DCT, LZW, CCITT) and with all data embedded.

## PS3106

- Name: `PdfDecodeError`
- Meaning: Corrupt or truncated stream data; partial data used.
- Severity: warning
- Cause: Compressed data of the PDF file ends early or is damaged.

Remediation: The data of a stream was truncated or corrupt, and the importer used what it could decode. Re-create the PDF from its source or repair it with a PDF tool; the affected image, font or page content may be incomplete.

## PS3107

- Name: `PdfOperatorSkipped`
- Meaning: Unknown operator, bad operands or missing resource: {name}.
- Severity: warning
- Cause: The content of a page has an operator that does not exist, has the wrong operands or names a resource that is not there.

Remediation: A content stream held an unknown operator, operands of the wrong kind or a reference to a missing resource, and the operator was skipped. Re-export the PDF; when the page looks wrong, import it in picture mode.

## PS3108

- Name: `PdfFontSubstituted`
- Meaning: Font not embedded or unusable; substitute used.
- Severity: warning
- Cause: A font is not in the PDF file, or its program cannot be read.

Remediation: A font is not embedded or could not be parsed, so a substitute font was used; the substitution is listed in the import report. Embed the fonts when the PDF is created, or install the font and supply it through the font provider.

## PS3109

- Name: `PdfUnmappedGlyphs`
- Meaning: Glyphs without Unicode mapping (count per page).
- Severity: warning
- Cause: The PDF file does not say which letters some glyphs stand for.

Remediation: Some glyphs have no Unicode mapping (no ToUnicode map or usable encoding), so their text cannot be edited or searched; the message gives the count for the page. Re-export the PDF with ToUnicode maps, or import the page as a picture.

## PS3110

- Name: `PdfPaintApproximated`
- Meaning: Shading or pattern approximated.
- Severity: warning
- Cause: A page is painted with a shading or a pattern that a slide cannot hold.

Remediation: A shading or pattern has no exact equivalent in a presentation and was approximated by a gradient or a flat color. Check the result, and import the page in picture mode when the exact appearance matters.

## PS3111

- Name: `PdfClipApproximated`
- Meaning: Clip ignored for partially clipped text or text clip.
- Severity: warning
- Cause: Text is cut by a clip, or is itself used as a clip; a text box has neither.

Remediation: A clip that cuts through text, or a text clipping mode, cannot be reproduced for editable text, so the clip was ignored for that text. Import the page in picture mode when the clipping is essential.

## PS3112

- Name: `PdfTransparencyApproximated`
- Meaning: Blend mode, soft mask or knockout approximated or dropped.
- Severity: warning
- Cause: A page mixes colors with a blend mode, a soft mask or a knockout group that a slide does not have.

Remediation: A blend mode, soft mask or knockout group has no exact equivalent in a presentation and was approximated or dropped. Flatten the transparency in the PDF source, or import the page in picture mode.

## PS3113

- Name: `PdfImageUnsupported`
- Meaning: Image could not be decoded; placeholder inserted.
- Severity: warning
- Cause: An image of the PDF file is damaged or has a form that cannot be decoded.

Remediation: An image could not be decoded because its format is unsupported or its data is corrupt, so a placeholder was inserted. Re-export the PDF with a standard image codec, or replace the placeholder picture after the import.

## PS3114

- Name: `PdfPageFallback`
- Meaning: Page converted with a fallback mode.
- Severity: warning
- Cause: A page could not be imported in the mode that was asked for.

Remediation: The requested mode could not be used for this page, so the page was converted with a fallback mode; the import report names it and gives the reason (shape limit, raster area or image-only page). Choose the mode explicitly to avoid the fallback.

## PS3115

- Name: `PdfLinkDropped`
- Meaning: Link to a page that was not imported.
- Severity: warning
- Cause: A link points to a page that is not among the imported pages.

Remediation: A link points to a page that was not imported because it is outside the page selection, so the link was dropped. Include the target page in the selection, or add the hyperlink after the import.

## PS3116

- Name: `PdfOptionalContentHidden`
- Meaning: Hidden optional content skipped.
- Severity: warning
- Cause: The PDF file has a layer that is switched off.

Remediation: Content that belongs to an optional content group that is hidden by default was skipped. Make the layer visible in the PDF before the import when it should appear on the slide.

## PS3117

- Name: `PdfSecurityUnsupported`
- Meaning: Security handler not supported.
- Severity: warning
- Cause: The PDF file is encrypted with a handler other than the standard password handler, or with an unknown version of it.

Remediation: The file uses a public-key or unknown security handler that PowerSharp cannot decrypt, so the import fails. Save an unprotected copy with the tool that created the file, or remove the protection there, and import that copy.

## PS3118

- Name: `PdfPermissionDenied`
- Meaning: Permissions deny the requested mode.
- Severity: warning
- Cause: The author of the PDF file does not allow to extract its content, and no owner password was given.

Remediation: The permissions of the document do not allow the requested mode and the permission policy is Honor. Ask the owner for a copy that allows it, choose a mode that the permissions allow, or change the permission policy where that is lawful.

## PS3119

- Name: `PdfLimitReached`
- Meaning: A limit truncated or skipped content.
- Severity: warning
- Cause: The file has more pages, objects or content than the limits allow.

Remediation: A limit of the import limits record truncated or skipped content; the message names the limit. Raise the limit when the source is trusted, or split the source into smaller parts.

## PS3120

- Name: `PdfGeometryApproximated`
- Meaning: Sheared image or text, or horizontal scaling, approximated.
- Severity: warning
- Cause: An image or a text is sheared or stretched in a way that a picture or a text box cannot be.

Remediation: A sheared image or text, or text with horizontal scaling, can only be approximated by rotation and scale. Check the result, and import the page in picture mode when the exact geometry matters.

## PS3121

- Name: `PdfActionIgnored`
- Meaning: Action or URI scheme not imported.
- Severity: warning
- Cause: The PDF file has an action, such as a script, or a link with a scheme that is not imported.

Remediation: An action, or a link with a URI scheme that is not allowed, was not imported; only actions that map to hyperlinks are kept. Add the hyperlink after the import when it is needed.

## PS3122

- Name: `PdfFillRuleApproximated`
- Meaning: Self-intersecting even-odd fill kept as is.
- Severity: warning
- Cause: A shape crosses itself and is filled by the even-odd rule, which slides do not have.

Remediation: A self-intersecting path that is filled with the even-odd rule is kept as it is, so it can look different in a viewer that fills it differently. Review the shape, or simplify the path in the source.

## PS3123

- Name: `PdfStructureUnclear`
- Meaning: The structure of the page is unclear; {grids} grids of lines stay drawings, and {lines} lines of text stay in text boxes of their own.
- Severity: info
- Cause: The PDF file has no tags for its structure, and its lines and texts fit a table or a paragraph only in part.

Remediation: A grid is no table when text crosses its lines, when most of its cells are empty, or when something would be hidden; lines of text next to each other stay apart when no empty band separates them into columns. Check these places on the slide, and make a table or join the text boxes by hand where that is meant.

## PS3130

- Name: `HtmlElementIgnored`
- Meaning: Element {element} not supported (once per element name).
- Severity: warning
- Cause: The HTML document has an element that has no counterpart in a presentation, such as a form or a script.

Remediation: An HTML element is not supported, so its content was handled as ordinary flow or ignored; it is reported once per element name. Use the supported elements listed in the import documentation, or edit the result.

## PS3131

- Name: `HtmlCssIgnored`
- Meaning: CSS property, at-rule or value form {property} not supported (once per name).
- Severity: warning
- Cause: The style sheet has a property, a rule or a value that has no counterpart in a presentation.

Remediation: A CSS property, at-rule or value form is not supported and was ignored; it is reported once per name. Express the style with the supported CSS subset, or format the result after the import.

## PS3132

- Name: `HtmlCssValueInvalid`
- Meaning: Invalid CSS value for {property} (once per property).
- Severity: warning
- Cause: A property of the style sheet has a value that its definition does not allow.

Remediation: A CSS property has an invalid value and was ignored; it is reported once per property. Correct the value in the HTML or style sheet.

## PS3133

- Name: `HtmlEncodingFallback`
- Meaning: Unknown or failing encoding; fallback used.
- Severity: warning
- Cause: The document names an encoding that does not exist, or its bytes do not fit the encoding.

Remediation: The declared or detected character encoding is unknown or failed to decode, so the fallback encoding was used and characters may be wrong. Declare a valid charset in the document, or pass UTF-8 text.

## PS3134

- Name: `HtmlUrlRejected`
- Meaning: URL scheme not allowed: {scheme}.
- Severity: warning
- Cause: A link or a picture has an address whose scheme can run code or read files.

Remediation: A URL uses a scheme that the import options do not allow, so it was not followed. Allow the scheme in the resource options when the source is trusted, or use a data URL or an allowed scheme.

## PS3135

- Name: `ImportResourceUnavailable`
- Meaning: External resource not resolved or rejected: {uri}.
- Severity: warning
- Cause: The host did not deliver a picture or a style sheet that the document names.

Remediation: An external resource was not resolved, or the resolver or a limit rejected it. Provide the resource through the resource resolver, embed it as a data URL, or raise the resource limits for a trusted source.

## PS3136

- Name: `HtmlImageDropped`
- Meaning: Image omitted from a text body.
- Severity: warning
- Cause: The document has a picture inside of text that goes into one text box, which cannot hold pictures.

Remediation: An image cannot be placed inside a text body, so it was left out. Import the HTML as slides, which can hold pictures, or add the picture after the import.

## PS3137

- Name: `HtmlStructureLimited`
- Meaning: Nesting or attribute limit reached.
- Severity: warning
- Cause: The elements of the document are nested deeper, or have more attributes, than the limits allow.

Remediation: The nesting depth or the number of attributes of an element exceeded the HTML import limit, so the structure was flattened or attributes were dropped. Simplify the HTML, or raise the limit for a trusted source.

## PS3150

- Name: `WorkbookValueMissing`
- Meaning: Formula without cached value and not recalculated.
- Severity: warning
- Cause: A cell has a formula, and the workbook was saved without its result.

Remediation: A formula has no cached value and the import does not recalculate, so the cell has no value. Open the workbook in a spreadsheet application and save it to store the values, then import it again.

## PS3151

- Name: `WorkbookNumberFormatApproximated`
- Meaning: Format token not supported.
- Severity: warning
- Cause: A number format has a part that the importer does not know.

Remediation: A token of a number format is not supported, so the nearest supported format was used and the displayed text may differ. Use a standard format in the workbook, or format the cells after the import.

## PS3152

- Name: `WorkbookConditionalFormattingIgnored`
- Meaning: Conditional formatting not applied.
- Severity: warning
- Cause: The range has rules of conditional formatting, which a table of a slide cannot hold.

Remediation: Conditional formatting is not applied to the imported cells. Apply the formatting directly to the cells in the workbook, or format the table after the import.

## PS3153

- Name: `WorkbookChartUnsupported`
- Meaning: Pivot source dropped or chart type unsupported.
- Severity: warning
- Cause: The chart is of a type that presentations do not have, or gets its data from a pivot table.

Remediation: A pivot source was dropped, or the chart type is not part of the chart model. Use a supported chart type, or convert the pivot table to a plain range before the import.

## PS3154

- Name: `WorkbookExternalLink`
- Meaning: External data link not followed; caches used.
- Severity: warning
- Cause: The workbook takes values from another file, which an import never opens.

Remediation: The workbook links to external data; the link was not followed and the cached values were used. Refresh the data in a spreadsheet application and save the workbook before the import.

## PS3155

- Name: `WorkbookRotationApproximated`
- Meaning: Text rotation not representable.
- Severity: warning
- Cause: The text of a cell is turned by an angle that a cell of a slide cannot have.

Remediation: The rotation of the text in a cell cannot be represented in the table cell, so it was approximated. Check the result and set the text direction of the table cell after the import.

## PS3156

- Name: `WorkbookBorderApproximated`
- Meaning: Border style approximated.
- Severity: warning
- Cause: A border has a line style that a table of a slide does not have.

Remediation: The style of a cell border has no equivalent table border, so the closest supported style was used. Check the table and adjust its borders after the import.

## PS3157

- Name: `WorkbookRangeClipped`
- Meaning: Whole-row or whole-column reference clipped to the used range.
- Severity: warning
- Cause: The range names whole rows or columns.

Remediation: A reference to whole rows or whole columns was clipped to the used range of the sheet. Give an explicit range to import exactly the cells that you need.
