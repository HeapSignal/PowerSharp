# Caption decks

Decks with closed captions, to check the markup of [MS-PPTX] `p173:tracksInfo` (T15.04.03). No `.pptx` file is kept in git; the files are in the corpus store.

| Corpus deck | Made by | What it shows |
|---|---|---|
| `team-authored/powersharp-captions-resaved` | PowerSharp, then opened and saved again by PowerPoint 2019 (16.0 build 20625) | Two caption tracks on one video. PowerPoint opened the deck without repair and kept both tracks with their identifiers, labels, languages and WebVTT parts. |
| `team-authored/powerpoint-media-captions` | PowerPoint 16.0 build 20729 (Microsoft 365), command Insert Captions, `New-MediaDecks.ps1` | One track and two tracks on a film. |

What PowerPoint wrote in the second deck:

- The language is the one in the name of the file (`captions.en.vtt` gives `lang="en"`), and the label is empty.
- The newest track comes first in `p173:trackLst`.
- The WebVTT part is written again: times get hours (`00:00:00.000`), and two films with the same captions share one part.
