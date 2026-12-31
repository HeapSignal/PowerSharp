# SmartArt

The folders here have what was measured in PowerPoint, as text. The decks themselves are not in Git: PowerPoint writes its own layout definitions into them, and those are Microsoft's (`docs/smartart/authoring.md`). They are in the corpus store.

`eng/windows/Run-WindowsTasks.ps1` makes the decks of T18.27.01:

| Step | Decks | What is in them |
|---|---|---|
| `smartart-corpus` | `smartart-corpus-<nn>` | Every layout of that PowerPoint with 1, 3, 7 and 12 nodes, a slide each, with a picture of the slide. 1 and 3 nodes are on one level; 7 are three nodes with 2, 1 and 1 below them; 12 are four with two each. The layouts of the category Picture have pictures |
| `smartart` | `smartart-colors-<layout>`, `smartart-quickstyles-<layout>` | Every color and quick style on two layouts |
| `smartart-edits` | `smartart-edits-<layout>` | A slide before and a slide after each edit |

`manifest.json` lists every deck with its hash, license and producer, says which slide has which layout, node count and style, and what is still missing. `SmartArtCorpusManifestTests` compares it with the library, the manifests of the corpus and the decks. Besides the decks above it has:

- 72 SmartArt test documents of LibreOffice (MPL-2.0), from PowerPoint 2007 to 365. 70 are `public-web/libreoffice-…`. Two are damaged as published and are `malformed/libreoffice-smartart-autotxrot` (no drawing parts) and `malformed/libreoffice-smartart-ring-of-two-radial-ends` (a picture without its image). They are for tests only. The author, company and manager fields were emptied before they were added.
- Six stress decks, `generated/smartart-…`: 500 nodes, 40 levels, long text, odd text from right to left, 60 diagrams, a wide organization chart. `SmartArtStressDecks` builds them, so they are not stored.

Where PowerPoint takes fewer nodes than asked for, as in the matrix layouts, the field `nodes` has the count of the slide.

`<name>.json` beside each deck has the layout and the case of every slide. The archive of the first step goes into the store with the tag `feature:smartart-corpus-reference`, and `SmartArtVisualTests` compares it (T18.28.01). `EditScenarioTests` makes the edits again with PowerSharp (T18.27.03).
