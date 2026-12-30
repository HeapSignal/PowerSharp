# Accessibility conformance report of PowerSharp {{version}}

| | |
|---|---|
| Version | {{version}} |
| Commit | {{commit}} |
| Date | {{date}} |
| Standard | EN 301 549 V3.2.1, which takes over WCAG 2.1 level A and AA |
| Made by | `tools/A11yReport` from the results of the automated checks and the notes in `docs/accessibility/conformance-template.md` |

PowerSharp writes files from decks that other people make. This report says what an output format does with the accessibility information of a deck. It does not say that a certain deck is accessible: `check_accessibility` and `lint_presentation` report that for each deck.

## Levels

| Level | Meaning |
|---|---|
| Supports | A deck that has the information gets a file that has it too, and the checks in brackets passed for this version |
| Partially supports | The same with the exceptions in the note |
| Does not support | The format or the exporter has no place for it, or a check failed |
| Depends on the deck | The export changes nothing that the clause is about. The author of the deck meets the clause, or does not |
| Not evaluated | Nobody and nothing has checked it for this version |

No automated check proves that a person can use a file. Where only automated checks were made, the note does not say more. So far nobody has used the files with a screen reader for this report.

## Automated checks

| Check | What it shows | Tests | Result |
|---|---|---|---|
| pdfua | veraPDF finds no failed rule of PDF/UA-1, PDF/UA-2 and WTPDF in the export of the accessible deck | `PowerSharp.Conformance.Accessibility.PdfUaTests.AccessibleDeck_PassesVeraPdf` | {{result:pdfua}} |
| pdf-criteria | The PDF export of the accessible deck breaks no success criterion that a rule of PDF/UA-2 or of lint stands for | `PowerSharp.Conformance.Accessibility.PdfUaTests.ExportOfTheAccessibleDeck_BreaksNoSuccessCriterion` | {{result:pdf-criteria}} |
| pdf-content | The PDF export has the headings, alternative texts, table headers and languages of a deck, and leaves out what is decorative | `PowerSharp.Conformance.Accessibility.A11yRoundTripTests.PdfExport_HasEverything` | {{result:pdf-content}} |
| html | The pages of every HTML export of the accessible deck have a language, alternative texts, headings in order, table headers and enough contrast | `PowerSharp.Conformance.Accessibility.HtmlAccessibilityCheckerTests.TheAccessibleDeck_HasNoFinding` | {{result:html}} |
| html-content | HTML and HTML5 have the alternative texts, languages, table headers and reading order of a deck | `PowerSharp.Conformance.Accessibility.A11yRoundTripTests.HtmlExports_HaveEverything` | {{result:html-content}} |
| html-corpus | The same checker over the decks of the corpus, which not every computer has | `PowerSharp.Conformance.Accessibility.HtmlAccessibilityCheckerTests.TheCorpus_HasNoFindingOfTheExport` | {{result:html-corpus}} |
| round-trip | Alternative texts, decorative marks, titles, reading order and languages survive PPTX, PPT and ODP | `PowerSharp.Conformance.Accessibility.A11yRoundTripTests.BuiltDeck_KeepsEverything` `PowerSharp.Conformance.Accessibility.A11yRoundTripTests.BuiltDeck_KeepsEverything_ThroughAllFormats` | {{result:round-trip}} |
| svg | The SVG export has names and roles | `PowerSharp.Integration.Tests.Accessibility.DefaultsTests.SvgExport_WritesNamesAndRoles` | {{result:svg}} |
| lint | The lint rules for accessibility are on in the AI tools and in the MCP server | `PowerSharp.Integration.Tests.Accessibility.DefaultsTests.Rules_AreEnabledByDefault` | {{result:lint}} |
| cli | The command line uses no color, names each severity with a word, and offers JSON for every command | `PowerSharp.Cli.Tests.AccessibleOutputTests` | {{result:cli}} |

## PDF (clause 10)

For the options `Accessibility.Tagged`, which is on by default, and a PDF/UA conformance level.

| Clause | Requirement | Level | Note |
|---|---|---|---|
| 10.1.1.1 | Non-text content | {{level:pdfua,pdf-criteria,pdf-content=Supports}} | A picture without a description in the deck has none in the file; lint rule PSL3810 finds it |
| 10.1.2.1 to 10.1.2.5 | Time-based media | Does not support | A page shows the poster picture of a video or sound |
| 10.1.3.1 | Info and relationships | {{level:pdfua,pdf-criteria,pdf-content=Supports}} | Headings, header cells and figures are compared with the deck; other structures only by the rules of PDF/UA |
| 10.1.3.2 | Meaningful sequence | {{level:pdfua,pdf-criteria=Supports}} | The order is that of the shapes in the deck. That it makes sense, only a person can tell |
| 10.1.3.3, 10.1.4.1, 10.1.4.3, 10.1.4.5, 10.1.4.11 | Sensory characteristics, use of color, contrast, images of text | Depends on the deck | Colors are those of the deck. Lint rules exist for color and contrast |
| 10.1.3.4, 10.1.3.5, 10.1.4.4, 10.1.4.10, 10.1.4.12, 10.1.4.13 | Orientation, purpose of inputs, resizing, reflow, text spacing, content on hover | Not evaluated | These depend on the reader too |
| 10.2.1.1 to 10.2.1.4 | Keyboard | Not evaluated | The file has links and bookmarks |
| 10.2.2.1, 10.2.2.2, 10.2.3.1 | Timing, moving content, flashes | Depends on the deck | Pages have no animation. Transitions with a time are written only when asked for |
| 10.2.4.2 | Document titled | {{level:pdfua=Supports}} | From the title of the deck, or the first title of a slide |
| 10.2.4.3, 10.2.4.7 | Focus order, focus visible | Not evaluated | |
| 10.2.4.4 | Link purpose | Depends on the deck | The text and the screen tip of a link are kept; lint rule PSL3813 finds texts that say nothing |
| 10.2.4.6 | Headings and labels | Depends on the deck | |
| 10.3.1.1, 10.3.1.2 | Language of the document and of parts | {{level:pdfua,pdf-content=Supports}} | |
| 10.2.5.1 to 10.2.5.4, 10.3.2.1 to 10.4.1.3, 10.5, 10.6 | Pointer input, predictable behavior, input help, name and role, captions, audio description | Not evaluated | |

## HTML and HTML5 (clause 9)

| Clause | Requirement | Level | Note |
|---|---|---|---|
| 9.1.1.1 | Non-text content | {{level:html,html-content=Supports}} | |
| 9.1.2.1 to 9.1.2.5 | Time-based media | Depends on the deck | Not evaluated beyond that |
| 9.1.3.1 | Info and relationships | {{level:html,html-content=Supports}} | Headings and header cells are checked; other structures are not |
| 9.1.3.2 | Meaningful sequence | {{level:html-content=Supports}} | The order is that of the shapes in the deck |
| 9.1.4.3 | Contrast | {{level:html=Depends on the deck}} | The check covers what the export adds, on a deck with enough contrast |
| 9.1.3.3, 9.1.4.1, 9.1.4.5, 9.1.4.11 | Sensory characteristics, use of color, images of text, contrast of graphics | Depends on the deck | |
| 9.1.3.4, 9.1.3.5, 9.1.4.2, 9.1.4.4, 9.1.4.10, 9.1.4.12, 9.1.4.13 | Orientation, inputs, sound, resizing, reflow, text spacing, hover | Not evaluated | |
| 9.2.1.1 to 9.2.1.4, 9.2.4.1, 9.2.4.3, 9.2.4.5, 9.2.4.7 | Keyboard, bypassing blocks, focus, several ways | Not evaluated | The nightly job `web exports` tests the keys of the player and runs axe-core in three browsers; this report does not read its result |
| 9.2.2.1, 9.2.2.2, 9.2.3.1 | Timing, moving content, flashes | Depends on the deck | |
| 9.2.4.2 | Page titled | Not evaluated | |
| 9.2.4.4 | Link purpose | Depends on the deck | |
| 9.2.4.6 | Headings and labels | {{level:html=Supports}} | A slide without a title gets a heading of its own |
| 9.3.1.1, 9.3.1.2 | Language of the page and of parts | {{level:html,html-content=Supports}} | |
| 9.2.5.1 to 9.2.5.4, 9.3.2.1 to 9.4.1.3, 9.6 | Pointer input, predictable behavior, input help, parsing, name and role, conformance of pages | Not evaluated | |

## Presentations: PPTX, PPT and ODP (clauses 10 and 11.8)

| Clause | Requirement | Level | Note |
|---|---|---|---|
| 10.1.1.1, 10.1.3.1, 10.1.3.2, 10.2.4.2, 10.3.1.1, 10.3.1.2 | Non-text content, relationships, sequence, title, language | {{level:round-trip=Supports}} | What the deck has is kept. A file from the library is as accessible as what the caller put in |
| All others of clause 10 | | Depends on the deck | Not evaluated beyond that |
| 11.8.2 | Accessible content creation | {{level:lint=Partially supports}} | The library has a property or operation for each kind of information that the check round-trip compares. Other kinds are not listed |
| 11.8.3 | Preservation of accessibility information in transformations | {{level:round-trip,pdf-content,html-content=Partially supports}} | Not for the formats of the next table that have no place for it |
| 11.8.4 | Repair assistance | {{level:lint=Supports}} | Lint names the problem and, where there is one, the operation that repairs it |
| 11.8.5 | Templates | Not evaluated | |

## Other formats (clause 10)

| Format | Clause | Level | Note |
|---|---|---|---|
| SVG | 10.1.1.1, 10.1.3.1 | {{level:svg=Partially supports}} | Names and roles are written. Nobody has tested how readers of SVG use them |
| XPS | 10.1.3.1, 10.1.3.2 | Not evaluated | The file has a document structure; no check of this report reads it |
| XAML, Markdown, plain text | All | Not evaluated | |
| PNG, JPEG, BMP, GIF, TIFF, EMF | 10.1.1.1 | Does not support | A picture of a slide has no text. Whoever shows it has to give the alternative text |

## Command line (clause 11)

| Clause | Requirement | Level | Note |
|---|---|---|---|
| 11.1.1.1, 11.1.3.1, 11.1.3.2 | Non-text content, relationships, sequence | {{level:cli=Supports}} | The output is plain text in reading order, or JSON |
| 11.1.4.1 | Use of color | {{level:cli=Supports}} | There is no color; `NO_COLOR` changes nothing |
| 11.1.4.3, 11.1.4.4, 11.1.4.11 | Contrast, resizing | Not applicable | The terminal decides |
| 11.2.1.1 | Keyboard | Supports | There is no other input |
| 11.3.3.1, 11.3.3.3 | Error identification and suggestion | {{level:cli=Partially supports}} | An error has a code and a sentence. Whether each sentence helps was not reviewed |
| 11.7 | User preferences | Not evaluated | |
| All others of clause 11 | | Not evaluated | |

## Documentation

The site is audited apart from this report: see `docs/accessibility/site-audit.md` (clause 12.1.2 and WCAG 2.2 level AA).

## Before a release

A person reads the notes above, corrects what changed, and adds what was tried by hand with the date and the tools, for example a screen reader. A level is raised only with a check or with such a note.
