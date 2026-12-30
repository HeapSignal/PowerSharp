# Decks for the geometry of shapes

Every deck is made in code by the test and is not in Git. The pictures that PowerPoint for Windows drew of it are an archive of the corpus store. [generated-decks.json](../generated-decks.json) says how to
record them, names the archive of each deck and says which shapes do not agree yet.

| Deck | Shows | Test |
|---|---|---|
| `presets` | Every preset at the sizes of TR-SHP-001, filled and stroked | `PresetReferenceTests` |
| `transforms` | Nested, rotated, flipped and scaled groups | `TransformVisualTests` |
| `connectors` | Rerouted connectors and arranged shapes | `ConnectorArrangementTests` |

`PresetReferenceManifestTests` checks that a picture exists for every tile of `presets`.
