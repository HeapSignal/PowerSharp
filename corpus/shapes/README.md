# Shape corpus

The decks that shapes are checked against (TR-SHP-004, TR-SHP-007). No deck is kept in git ([corpus.md](../../docs/testing/corpus.md)).

`manifest.json` has three lists:

| List | What |
|---|---|
| `files` | each deck with its license and the program that made it. A deck of the corpus store has its hash; `generated/...` is built by `tests/PowerSharp.Conformance/Corpora/ShapeDecks.cs` when the tests run and is never stored |
| `cases` | each case and up to two files that hold it, those of the store first |
| `missing` | cases that no file holds, and why |

A case is an element, an element in its parent (`a:blip/a:lum`), an attribute (`a:glow@rad`) or a value (`a:ln@cap=rnd`) that the Transitional schemas of ECMA-376 allow, or a named one (`duplicate-id:group`). `tests/PowerSharp.Conformance/Corpora/SchemaCases.cs` lists those of the schemas.

The lists are read from the markup without the library (`tests/PowerSharp.Conformance/Corpora/MarkupTokens.cs`, `tests/PowerSharp.Conformance/Corpora/FeatureCorpus.cs`). To write them again after a deck or a case has changed:

```bash
POWERSHARP_UPDATE_SNAPSHOTS=1 dotnet test --project tests/PowerSharp.Conformance -c Release --filter "FullyQualifiedName~ShapeCorpusManifestTests"
```

`ShapeRoundTripTests` and `ShapeSchemaTests` run over the files. A file with `repairs` is damaged on purpose: it is loaded with exactly those diagnostics and needs none after it was saved.

## Repaired shape numbers in PowerPoint

`DuplicateIdConformanceTests` loads and saves the decks `generated/shapes-duplicate-ids-*`, in which two shapes of a slide have one number, and checks that the numbers are different afterwards and that the decks are valid. With `POWERSHARP_POWERPOINT_DECKS=<folder>` it also writes the
saved decks into the subfolder `repaired-ids`. Open them one by one and record the run here (T09.07.05, SR-SHP-082).

| Date | PowerPoint | Decks | Result |
|---|---|---|---|
| 2026-12-29 | 16.118.1 for macOS | `root`, `group`, `connector`, `animation`, `alternate-content` | All opened without a repair question; saved again without a loss |
| | Windows | | Not run yet |

`connectors/` belongs to another suite.
