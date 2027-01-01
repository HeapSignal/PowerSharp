# Embedded fonts in PowerPoint

The manual check of TR-LYT-009 (T12.17.06): what PowerPoint does with the fonts that PowerSharp embeds. Repeat it for every release (D-010).

- Date: 2026-12-22. PowerPoint 16.0 build 20625, 32-bit, Office Home & Business 2019 retail, on Windows 11.
- Decks: `tools/corpus-decks/text/GenerateTextDecks.cs`, saved by PowerSharp. The first line of each is in a family that the machine does not have, the second in Arial.
- PowerPoint: `tools/corpus-decks/text/Export-TextDecks.ps1`, without a window.

| Deck | Font | Opens | `Fonts.Embedded` | Font of the first line in the PDF export |
|---|---|---|---|---|
| `embed-full` | TrueType, all characters | yes | yes | the embedded font |
| `embed-subset` | TrueType, used characters | yes | yes | the embedded font |
| `embed-cff` | CFF outlines, used characters | yes | yes | Calibri: **the embedded font is not used** |
| `embedded-font-full`, `embedded-font-subset` | a TrueType font of bars that the generator draws, all or used characters | yes | not read | the embedded font (the subset was looked at) |
| `control-none` | not embedded | yes | no | Calibri |
| the control deck with half of the XML of its slide | - | no: "The file or directory is corrupted and unreadable" | | |

## Findings

1. No deck needed a repair. PowerPoint opened every deck without an error, and the damaged one shows that the run notices an error.
2. PowerPoint draws with embedded TrueType fonts, whole and subset. When it saves a copy, the font part keeps every byte.
3. PowerPoint does not draw with an embedded font that has CFF outlines, although it lists the font as embedded. `TTLoadEmbeddedFont` of Windows accepts the same data, so the container is not the reason.
4. `Fonts.Embedded` only says that the deck has an entry for the font. The drawn glyphs have to be looked at.
5. `Slide.Export` draws a fallback font (Arial) in place of an embedded font when the deck has no window: also in a writable deck, after five seconds and when opened a second time. Renders of decks with embedded fonts are made through the PDF export. Decks with a window were not tried.

PowerPoint's copies of `embedded-font-full` and `embedded-font-subset` are corpus files of the group `team-authored`. The round trip of their font parts through PowerSharp is in `tests/PowerSharp.Conformance/Fonts/EmbeddedFontRoundTripTests.cs`.

## Han, Kana and Hangul (T12.23.04)

2026-12-31, PowerPoint 16.0 build 20729. The Noto fonts for these scripts have CFF outlines, which PowerPoint does not draw when they are embedded. NanumGothic Regular 3.020, as it is installed on the computer, has TrueType outlines, allows editable
embedding (`fsType` 8) and has Hangul, Hiragana, Katakana and 4,620 ideographs. A copy with the family name changed to one that the computer does not have was embedded with the used characters: PowerPoint drew all
three lines of the PDF export with it. The deck `east-asian-scripts` embeds the font as it is.

The deck showed a fault of PowerSharp. In a subset, U+D55C is there without U+D558, from which the shaper composes it, and when another text of the deck has single jamo, they are there too. Then the syllable was drawn as its
three jamo. It is one glyph now whenever the font has it.

Vertical text (`eaVert`) in fonts without the feature `vert` is left out of the deck, because it differs in ways that are not understood yet. Seen with NanumGothic at 24 and 40 pt, in the PDF and in `Slide.Export`:

- Brackets, `ー`, `～`, `：`, `；`, `＝`, `＿`, `｜` and the quotation marks stand upright in PowerPoint and lie on their side in PowerSharp, which follows UAX #50 (FR-LYT-110). In a Japanese text `（` and `）` lay on their side in PowerPoint too.
- The upright glyphs stand about 0.09 em further left than the centre line of section 6.12.4 of chapter 12. In Malgun Gothic and Microsoft YaHei it is 0.12 to 0.16 em, in Yu Gothic 0.05 em to the right, in MS Gothic and SimSun nothing.
- In the PDF export they stand lower too, by up to 0.16 em; `Slide.Export` agrees with PowerSharp there.
