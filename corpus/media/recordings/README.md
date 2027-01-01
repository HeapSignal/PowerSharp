# Recorded decks

| Corpus deck | Content | Made with |
|---|---|---|
| `team-authored/powerpoint-media-narration` | A sound and a film that PowerPoint marks as narration, and a sound that is none | PowerPoint 16.0 build 20729, `Shape.IsNarration`, `New-MediaDecks.ps1`. The sound is a computed tone |
| `team-authored/powersharp-media-recording-resaved` | The trace of a laser pointer and the events of a show: play, pause, resume, stop | The markup of `MediaDecks.Recording`, opened and saved again by PowerPoint 16.0 build 20729. Nothing was recorded |

PowerPoint marks a film with `p15:isNarration` in `p:nvPr`, and a sound only with `p:audio[@isNarration="1"]` in the timing. `RecordingRoundTripTests` builds the markup of [MS-PPTX] itself (T15.14.03).

Still wanted: a deck recorded with "Record Slide Show" in Microsoft 365 with narration, presenter video, ink and laser pointer. It needs a microphone and a camera, so a person must make it. Before it enters the corpus, remove every personal datum, the recorded voice and picture included: record silence and no face.

A screen recording has no published marker, so `MediaFrame.Origin` never reports one.
