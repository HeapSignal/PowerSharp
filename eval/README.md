# Offline evaluation of the AI features

The features of `PowerSharp.Ai` run on recorded answers of models, and the results are measured (spec 39, TR-AIS-004 and TR-AIS-008). Nothing here calls a model.

| Path | What |
|---|---|
| `datasets/manifest.json` | The tasks (generation, alternative texts, translation) with their inputs, their rubrics and licenses, and the list of the recordings |
| `recordings/` | One file for each answer, in the format of [RecordingFormat.md](../tests/PowerSharp.Ai.TestKit/Recordings/RecordingFormat.md) |
| `profiles/` | A prompt profile with its thresholds: `hosted.json` and `local-small.json` |
| `PowerSharp.Eval/` | The runner and the metrics |
| `PowerSharp.Eval.Tests/` | The tests, and the evaluation run |

**The recordings that are here are scripted.** A person wrote them to test the runner; no model gave them. Their files are in `recordings/scripted/`, their provider and their model ID start with `scripted`, and the
report says `"isScripted": true`. They say nothing about the quality of a model. Recordings of a hosted model and of a small local model are missing.

## Metrics

| Metric | What it is |
|---|---|
| `schemaValidity` | The share of the answers that are JSON and follow the schema that the request asked for |
| `lintCleanRate` | The share of the tasks whose presentation has no warning or error of the linter; a deck that was given is linted before too, and only what is new counts |
| `overflowRate` | The share of the tasks whose presentation has a text that does not fit its shape (less is better) |
| `runIdIntegrity` | The share of the translated segments whose run marks are those of the request, each once |
| `rubricScore` | The mean share of the points of the rubrics: texts that the result has to have and texts that it must not have |
| `completed` | The share of the tasks that ended with a complete result |

The metrics are computed here. The package Microsoft.Extensions.AI.Evaluation that TR-AIS-008 names is not used: it is not on the allow-list of spec 02 section 2.

## Adding a recording of a model

1. Run the feature with the input of the task and the real client, and write each answer as a turn. Set `model.provider` to `hosted` or `local` and `model.id` to the name of the model; put the file into `recordings/<model>/`.
2. Read the answers: no names, addresses or keys of people.
3. Add the file to `recordings` in the manifest with its profile and its license, which has to allow to publish the answers.
4. Run `PowerSharp.Eval.Tests`.
