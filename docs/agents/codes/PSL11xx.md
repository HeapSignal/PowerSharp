# Text lint rules PSL1101 to PSL1109

The lint rules of text (spec 11 section 12.4, FR-TXT-450). The thresholds are configured through `LintOptions`. Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSL1101

- Name: `TextBodyHasMoreThanMaxWordsPerTextBody`
- Meaning: A text body has more words than the threshold `maxWords` (default 60) or more level-0 paragraphs than `maxParagraphs` (default 8).
- Severity: info
- Raised by: `validate` and lint
- Example: A text box with 85 words.

Remediation: setAutofit normal; split with duplicateSlide and deleteParagraph

## PSL1102

- Name: `BulletedParagraphHasMoreThanMaxWordsPerBullet`
- Meaning: A bulleted paragraph has more than MaxWordsPerBullet words (default 30).
- Severity: info
- Raised by: `validate` and lint
- Example: A bullet of 42 words.

Remediation: splitParagraph and setParagraphFormat level + 1

## PSL1103

- Name: `BulletNestingDeeperThanMaxBulletDepth`
- Meaning: Bullet nesting deeper than the threshold `maxLevel` (default 3).
- Severity: info
- Raised by: `validate` and lint
- Example: A bullet at level 4 (`lvl="4"`).

Remediation: Raise the deep paragraphs with `setParagraphFormat` and a smaller level, or split the list over two slides.

## PSL1104

- Name: `TwoOrMoreConsecutiveParagraphsStart`
- Meaning: Two or more consecutive paragraphs start with typed numbering or bullet characters (1., a), •, -, * and a space) while their effective bullet is none.
- Severity: warning
- Raised by: `validate` and lint
- Example: Paragraphs that begin `1. ` and `2. ` and have no bullet.

Remediation: setBullets and deleteText of the typed prefixes

## PSL1105

- Name: `FourOrMoreAdjacentRuns`
- Meaning: Four or more adjacent runs with formatting equal under section 6.7.
- Severity: info
- Raised by: `validate` and lint
- Example: The word "Revenue" split into five runs with the same formatting.

Remediation: Apply the suggested `normalizeRuns`, which joins neighbouring runs of the same format and changes nothing that is seen.

## PSL1106

- Name: `BulletedParagraphContainsTwoOrMore`
- Meaning: A bulleted paragraph contains two or more line breaks used as separate items.
- Severity: warning
- Raised by: `validate` and lint
- Example: One bulleted paragraph that holds three items separated by line breaks.

Remediation: Write the lines as paragraphs of their own with `setText` and its paragraphs member, not with line breaks.

## PSL1107

- Name: `DeclaredNormAutofitFontScaleBelowMinAutofitScale`
- Meaning: Declared normAutofit@fontScale below the threshold `minScale` (default 70 %): the text is too dense.
- Severity: info
- Raised by: `validate` and lint
- Example: `<a:normAutofit fontScale="55000"/>`.

Remediation: Shorten the text, or split the slide with `duplicateSlide` and `deleteParagraph`, so that the text needs less shrinking.

## PSL1108

- Name: `RunSLanguageDisagreesWithDominant`
- Meaning: A run's language disagrees with the dominant script of its text (for example en-US on Cyrillic).
- Severity: warning
- Raised by: `validate` and lint
- Example: A run of Russian text with `lang="en-US"`.

Remediation: Apply `setLanguage` with the language of the text, so that spelling checks and screen readers treat it correctly.

## PSL1109

- Name: `TitlePlaceholdersOverrideLayoutFormatting`
- Meaning: Title placeholders override layout formatting (size, typeface or colour) on some slides but not on others.
- Severity: info
- Raised by: `validate` and lint
- Example: Slide 3 sets the title size to 28 pt while the other slides use the 44 pt of the layout.

Remediation: formatText with clear of the overriding properties
