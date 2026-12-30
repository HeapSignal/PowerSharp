# The scene corpus

The slides that stand for chapter 24 of the specification (T24.26.01, TR-SCN-002): `manifest.json` has the decks of the corpus, the numbers of the slides, and the groups of functions that each slide shows. The decks and the pictures are in the corpus store, not in Git.

## The rule for the choice

`POWERSHARP_UPDATE_SNAPSHOTS=1` with `SceneCorpusTests` applies it and writes the manifest. The choice was made on 2026-12-29: 240 slides of 123 decks. A deck that comes into the corpus later does not change it, because PowerPoint's pictures belong to these slides; a new choice needs new pictures. Without an update the test checks that each slide still shows its groups.

1. **Candidates** are the slides of the PPTX decks of the group `team-authored` that open without a repair. Decks with macros, controls, passwords, signatures or links are left out, because they ask a person something; so are hidden slides.
2. **Groups** are read from the markup, not with the library, so that a fault of the library cannot hide a slide: `composition` (placeholders), `background`, `shapes`, `text`, `effects` (effects and 3D), `pictures`, `tables`, `charts`, `smartart`, `math`, `objects` (OLE, media, ink, zooms, 3D models) and `links`. They are the parts of chapter 24 section 4 that a picture of a slide can show. Notes, comments, handouts and print colors have decks of their own (`../generated-decks.json`), and caching, metrics and thumbnails have no picture.
3. **Turns:** the groups take turns. The group whose turn it is takes the first free slide that shows it, from the deck that has given the fewest slides; between equal decks the order of the IDs decides.
4. **Ends:** a deck gives at most 6 slides. The choice ends with 240 slides, or when no group finds another.

Every group has at least 5 slides, and there are at least 200 in all; the test holds both.

## The pictures

The step `visual-corpus` of `eng/windows/Run-WindowsTasks.ps1` draws the slides with PowerPoint for Windows at 2000 pixels, which is 150 dots an inch on a slide of 13.33 inches. The archive has `<deck>/slide<n>.png` and `made-with.json` with the version, the build and the date. It goes into the store with the tag `feature:scene-reference`. `SceneVisualTests` compares, with the limits of `tests/PowerSharp.Rendering.Tests/Visual/Scene/scene-thresholds.json`.
