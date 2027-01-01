# Media corpus

The decks that audio, video, captions, 3D models, camera feeds and recordings are checked against (TR-MED-001, TR-MED-002, TR-MED-008). No deck is kept in git ([corpus.md](../../docs/testing/corpus.md)).

`manifest.json` has three lists:

| List | What |
|---|---|
| `files` | each deck with its license and the program that made it. A deck of the corpus store has its hash; `generated/...` is built by `tests/PowerSharp.Conformance/Corpora/MediaDecks.cs` when the tests run and is never stored |
| `cases` | each case and up to two files that hold it, those of the store first |
| `missing` | cases that no file holds, and why |

A case is an element (`p14:trim@st`), or a named one. `container:...` is a container of spec 15 section 6.1. Its sample is built field by field from the public layout of the format and holds headers and silence, so no license of others applies.

The lists are read from the markup without the library (`tests/PowerSharp.Conformance/Corpora/MarkupTokens.cs`, `tests/PowerSharp.Conformance/Corpora/FeatureCorpus.cs`). To write them again after a deck or a case has changed:

```bash
POWERSHARP_UPDATE_SNAPSHOTS=1 dotnet test --project tests/PowerSharp.Conformance -c Release --filter "FullyQualifiedName~MediaCorpusManifestTests"
```

`MediaObjectRoundTripTests` and `MediaObjectSchemaTests` run over the files. OLE objects, controls, legacy diagrams, zooms and ink have the same lists in `corpus/objects/manifest.json`, built by `MediaObjectDecks.cs`.

The store has two kinds of deck for this corpus. `powerpoint-media-...` are written by PowerPoint alone: `New-MediaDecks.ps1` makes them through the object model. `powersharp-...-resaved` hold the markup of the tests, with real sound and film in place of the headers, and PowerPoint opened and saved them; they show what PowerPoint accepts and keeps, not what it writes of its own.

`New-SampleMedia.ps1` makes the sounds and films (a computed tone, silence, a moving bar) with `SampleMedia.cs` and the encoders of Windows. Nothing is recorded.

| Case | Why no deck of PowerPoint has it |
|---|---|
| `a:quickTimeFile` | PowerPoint reads it and writes `a:videoFile` |
| `ax:ocx@ax:persistence=persistStream`, `...persistStreamInit` | PowerPoint reads them, and writes a storage |
| `ax:ocxPr/ax:picture` | the controls of Office refuse a picture from another process, and PowerPoint does not open our markup |
| `ole:vml-form`, `p:embed@followColorScheme=none` | this version writes no `spid` and leaves the default out |
| `ink:actions` | PowerPoint reads our markup as empty ink, and how a slide points at the real one is not known |

The subfolders say what is still wanted from newer versions of PowerPoint.
