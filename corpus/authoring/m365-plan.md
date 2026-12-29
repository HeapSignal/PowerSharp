# Authoring plan: files of current PowerPoint

The files that T36.19.02 needs (spec 36 FR-TST-045, FR-TST-046): what to make in Microsoft 365 PowerPoint, how to save it and which tags each file gets. The group `m365` is empty until then.

## Rules for every file

- **Program:** Microsoft 365 PowerPoint for Windows, Current Channel, desktop. Write down version and build from File > Account > About (for example `2611 (Build 19426.20218)`) in the notes of the file; `corpus add` takes them as the producer. Use one build for a whole session, and make Mac or web files only where the table says so.
- **Start:** a new blank presentation (Office Theme, 16:9), unless the feature needs another. No template of a company and no add-in.
- **Content:** made up for this purpose. No name of a real person, no address, no logo, no stock picture. Pictures, sounds and videos are drawn or recorded by us for the file. The camera and the microphone record a test card or a tone and never a person or a room.
- **Account:** the author name in Options > General is `PowerSharp team`. Before saving, run File > Info > Inspect Document and remove document properties and personal information, except where comments need an author; those are `Reviewer A` and `Reviewer B`.
- **Save:** as `.pptx`, once, with no other program open on the file. Do not open and save it again in another version.
- **License:** MIT, source `team`, attribution `PowerSharp team`.
- **Ingest:** `dotnet run --project tools/corpus -c Release -- add` with group `m365`, the producer, the build, the license and the manual tags of the tables; then a second person does the privacy review.

The ID is `m365/<feature>-<variant>`. Every feature gets three variants:

| Variant | Content | Manual tag |
|---|---|---|
| `minimal` | One slide with the feature once and nothing else | `variant:minimal` |
| `typical` | Three to five slides as a person would make them, the feature next to text, a picture and a chart | `variant:typical` |
| `stress` | The feature in every form of the last column, combined with groups, animation, layouts and long text | `variant:stress` |

## Features of FR-TST-046

Each row is three files. The scanner adds the tags of the parts and elements; the tags below are added by hand.

| Done | Feature | ID | Manual tag | Forms for the stress file |
|---|---|---|---|---|
| [ ] | 3D models | `model-3d` | `feature:model-3d` | Each preset view, a turned and zoomed model, two models on a slide, an animated model, Morph between two views, a model in a group |
| [ ] | SVG icons | `svg-icon` | `feature:svg-picture` | An icon as inserted, recolored, with outline and effect, converted to a shape, an own SVG file with gradient and text, an icon on the master |
| [ ] | Modern comments | `modern-comments` | `feature:modern-comments` | A comment on a slide, a shape and a text range; replies; a mention of `Reviewer B`; reactions; a resolved thread; a deleted anchor |
| [ ] | Cameo | `cameo` | `feature:cameo` | A camera feed in a rectangle, in another shape, with border and effect, on a layout as placeholder, with Morph |
| [ ] | Morph | `morph` | `feature:morph` | By object, by word and by character; shapes named with `!!`; pictures with crop, a chart, text that changes |
| [ ] | Slide Zoom | `zoom-slide` | `feature:zoom-slide` | With and without return, with a changed picture, border, no background |
| [ ] | Section Zoom | `zoom-section` | `feature:zoom-section` | Several sections, one of them empty, an own picture for one |
| [ ] | Summary Zoom | `zoom-summary` | `feature:zoom-summary` | Made from four sections, one tile moved and one resized |
| [ ] | Slide recording | `recording` | `feature:recording` | Audio and video narration, timings on each slide, laser pointer and ink strokes in the recording, one slide recorded again |
| [ ] | Screen recording | `screen-recording` | `feature:screen-recording` | A recording of a window of the calculator, trimmed, with poster frame and captions |
| [ ] | Audio | `audio` | `feature:media` | Across slides, in the background, trimmed, with fade and bookmarks |
| [ ] | Ink | `ink` | `feature:ink` | Pen, pencil, highlighter, colors with effects, pressure, ink to shape and ink to math, replay animation |
| [ ] | Equations | `equations` | `feature:math` | Every structure and property of an equation, inline and on its own line, in a table and in the notes (TR-MTH-002, T19.20.01) |
| [ ] | Designer layouts | `designer` | `feature:designer` | A picture layout, a list as SmartArt, a title slide, a time line. Designer needs its own pictures replaced by ours |
| [ ] | Sensitivity labels | `sensitivity-label` | `feature:sensitivity-label` | A label with header, footer and watermark, a changed label, a removed label. Needs a test tenant; the tenant ID is made for this and holds no other data. No encryption |

## Feature areas of M1

| Done | Area | ID | Manual tag | Forms for the stress file |
|---|---|---|---|---|
| [ ] | Slides, layouts, masters, sections (07) | `document-model` | `feature:document-model` | Three masters, unused layouts, hidden slides, sections, custom shows, custom size, notes and handout master, headers and footers |
| [ ] | Themes and color mapping (08) | `theme` | `feature:theme` | Two themes, an own color and font set, color map override, each background style, a variant |
| [ ] | Shapes, groups, connectors (09) | `shapes` | `feature:shapes` | Every preset of the gallery, changed handles, merged shapes, freeforms, nested groups, glued connectors, alt text, decorative and locked shapes |
| [ ] | Fills, lines, effects, 3D (10) | `formatting` | `feature:formatting` | Each fill, gradient and pattern, sketched lines, compound lines, arrowheads, each effect preset, bevel, extrusion, material |
| [ ] | Text (11) | `text` | `feature:text` | Autofit, columns, vertical text, warped text, bullets of each kind, tabs, fields, right-to-left and East Asian text, every run property |
| [ ] | Fonts (12) | `fonts` | `feature:embedded-fonts` | Embedded fonts, a cloud font, symbol font, mixed scripts. Only fonts whose license allows embedding |
| [ ] | Tables (13) | `tables` | `feature:table` | Each table style once, merged and split cells, all borders, pictures in cells, text directions |
| [ ] | Pictures (14) | `pictures` | `feature:picture` | PNG, JPEG, GIF, TIFF, EMF, WMF, SVG and HEIC, crop to shape, corrections, artistic effect, linked picture, removed background |
| [ ] | Package forms (21) | `package` | `feature:package-form` | One file as PPTX, PPTM (empty module), POTX, PPSX, Strict and Flat OPC; one saved on the Mac; one saved in the web app |

That is 23 features and 69 files, and the forms of the last row on top.

## Acceptance

1. `dotnet run --project tools/corpus -c Release -- report` shows at least three files for each manual tag of the first table.
2. Every file has the build, the license and the finished privacy review in `corpus/manifest/m365.json`.
3. PowerPoint opens the ingested copy without a repair.

## Review by the owner

| Date | Reviewer | Result |
|---|---|---|
| | | |
