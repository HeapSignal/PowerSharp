# Picture corpus

The decks that pictures are checked against (TR-IMG-014). No deck is kept in git ([corpus.md](../../docs/testing/corpus.md)).

`manifest.json` has three lists:

| List | What |
|---|---|
| `files` | each deck with its license and the program that made it. A deck of the corpus store has its hash; `generated/...` is built by `tests/PowerSharp.Conformance/Corpora/PictureDecks.cs` when the tests run and is never stored |
| `cases` | each case and up to two files that hold it, those of the store first |
| `missing` | cases that no file holds, and why |

A case is an element, an element in its parent (`a:blip/a:lum`), an attribute (`a:glow@rad`) or a value (`a:ln@cap=rnd`) that the Transitional schemas of ECMA-376 allow, or a named one (`crop:negative`). `tests/PowerSharp.Conformance/Corpora/SchemaCases.cs` lists those of the schemas.

The lists are read from the markup without the library (`tests/PowerSharp.Conformance/Corpora/MarkupTokens.cs`, `tests/PowerSharp.Conformance/Corpora/FeatureCorpus.cs`). To write them again after a deck or a case has changed:

```bash
POWERSHARP_UPDATE_SNAPSHOTS=1 dotnet test --project tests/PowerSharp.Conformance -c Release --filter "FullyQualifiedName~PictureCorpusManifestTests"
```

`PictureRoundTripTests` and `UndecodableImageRoundTripTests` run over the files. The deck of LibreOffice Impress, `team-authored/odp-pictures-objects`, is ODP and has no cases here.

Three cases have only a generated file, because PowerPoint writes none of them (measured with PowerPoint 16.0 build 20729 on 2026-12-31):

- `a:blip@cstate=none`: PowerPoint leaves the attribute out when it saves a deck that has it.
- `parts:duplicate`: two parts with the same picture become one.
- `fill:missing`: PowerPoint does not open a deck with a `p:pic` without `p:blipFill`.

`eng/interop/libreoffice-odf.py pictures FOLDER` makes the decks of LibreOffice Impress.
