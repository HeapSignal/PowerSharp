# Media and object operation error codes PSA1501 to PSA1517

The error catalog of the media and object operations (spec 15 section 12.4). Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)). Operations that are not yet implemented raise nothing.

## PSA1501

- Name: `UnsupportedOrUnrecognizedMediaData`
- Meaning: Unsupported or unrecognized media data.
- Severity: error
- Raised by: `addMedia`, `replaceMedia`, `setPosterFrame`

Remediation: Give media that is not damaged, for example MP4, MP3 or WAV, and name its content type in the data URI when the bytes are not recognized.

## PSA1502

- Name: `MediaOrFileSourceNotFound`
- Meaning: Media or file source not found or not allowed.
- Severity: error
- Raised by: every media source

Remediation: Send the bytes as a dataUri, or name a blob or a path that the host of the session can read.

## PSA1503

- Name: `TimeOutOfRange`
- Meaning: Time out of range (trim, fade or bookmark).
- Severity: error
- Raised by: `addMedia`, `setMediaTrim`, `setMediaBookmarks`

Remediation: Give times in milliseconds, 0 or more, that lie inside the duration of the media; the message has the duration when it is known.

## PSA1504

- Name: `InvalidCaptionData`
- Meaning: Invalid caption data.
- Severity: error
- Raised by: `addCaptions`

Remediation: Correct the captions at the line that the message names: each cue needs a start and an end time such as 00:01.000 --> 00:04.000, and a text.

## PSA1505

- Name: `InvalidOLESource`
- Meaning: Invalid OLE source.
- Severity: error
- Raised by: the OLE operations

Remediation: Give the bytes of the document with its fileName or contentType; the message says what is wrong with the source.

## PSA1506

- Name: `LinkedTargetNotAllowed`
- Meaning: Linked target not allowed (absolute local or UNC path).
- Severity: error
- Raised by: `addMedia`, `replaceMedia` and the OLE operations

Remediation: Embed the file, or give an http or https address or a relative path. Set allowLocalLink only when the user wants a link to a file on this computer.

## PSA1507

- Name: `ZoomTargetNotFound`
- Meaning: Zoom target not found.
- Severity: error
- Raised by: the zoom operations

Remediation: Take the ref of a slide or a section from a DeckView; the slide or section must exist before the zoom is added.

## PSA1508

- Name: `SummaryZoomNeedsAtLeastOne`
- Meaning: Summary zoom needs at least one section.
- Severity: error
- Raised by: the zoom operations

## PSA1509

- Name: `InvalidInkData`
- Meaning: Invalid ink data.
- Severity: error
- Raised by: the ink operations

Remediation: Correct the trace that the pointer names: every trace needs points with finite x and y.

## PSA1510

- Name: `ActiveXCreationRequiresAllowActiveX`
- Meaning: ActiveX creation requires allowActiveX: true.
- Severity: error
- Raised by: `addActiveXControl`

## PSA1511

- Name: `ActiveXControlNotEditableOrProperty`
- Meaning: ActiveX control not editable or property unknown.
- Severity: error
- Raised by: the ActiveX operations

Remediation: Only a control that is stored as a property bag can be edited, and only its known properties, which `expected` lists.

## PSA1512

- Name: `NoCaptionGeneratorConfigured`
- Meaning: No caption generator configured.
- Severity: error
- Raised by: `generateCaptions`

Remediation: Give the captions yourself with addCaptions as WebVTT or SRT; generateCaptions works only when the host has set up a caption generator.

## PSA1513

- Name: `InvalidGlTFBinaryModel`
- Meaning: Invalid glTF binary model.
- Severity: error
- Raised by: `addModel3D`

Remediation: Give a binary glTF 2.0 file (.glb) that is whole and carries its buffers and pictures in itself; the message names the failed check.

## PSA1514

- Name: `TargetKindDoesNotSupportOperation`
- Meaning: Target kind does not support the operation.
- Severity: error
- Raised by: every media and object operation

Remediation: Give the ref of a shape of the kind that `expected` names, and only the members that this kind has.

## PSA1515

- Name: `LegacyDiagramKindCannotBeConverted`
- Meaning: Legacy diagram kind cannot be converted to SmartArt.
- Severity: error
- Raised by: `convertLegacyDiagram`

Remediation: Use to: "group", which turns the diagram into shapes; this diagram has no nodes that SmartArt could take over.

## PSA1516

- Name: `PreviewImageCannotBeGenerated`
- Meaning: A preview image cannot be generated; supply one (warning).
- Severity: warning
- Raised by: the OLE and zoom operations (warning)

## PSA1517

- Name: `CaptionsNotGeneratedInDryRun`
- Meaning: This is a dry run, so the caption generator was not called; a real run generates the captions (warning).
- Severity: warning
- Raised by: `generateCaptions` in a dry run

Remediation: Apply without dryRun to generate the captions
