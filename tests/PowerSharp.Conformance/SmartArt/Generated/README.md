# Diagrams for the open check

Nothing is stored here. `PowerPointOpenTests` makes the files when the nightly workflow runs it on the reference runner, where PowerPoint is, and leaves them in the results of the job (`artifacts/powerpoint`). Each has one slide with one diagram and its drawing:

- `layout/<name>`: one deck for each layout that the library has;
- `color/<name>`: Basic Block List with each color style;
- `quick/<name>`: Basic Block List with each quick style;
- `edit/<layout>-<edit>`: Basic Block List, Basic Process and Organization Chart, loaded and saved after each kind of edit of `SmartArtSchemaTests`: another layout, other styles, other nodes, all nodes replaced, reversed;
- `broken/missing-document`: a diagram whose data model has no `doc` point. PowerPoint has to refuse it; the test fails when it does not.

## What the check can see

Measured with PowerPoint 16.0.20729 and `OpenAndRepair` off:

| Damage | PowerPoint |
|---|---|
| no `doc` point, an unknown type of a point, a data part that is not well-formed or missing | refuses the file |
| no `parTrans` or `sibTrans` point, a connection to a point that is not there, an unknown element in the data model | opens the file and says nothing |
| a layout part or a drawing part that is not well-formed | opens the file and says nothing |

So a file that opens has a data model that PowerPoint reads, and no more. `SmartArtSchemaTests` checks the parts against the schema, and `SmartArtRoundTripTests` their content.

`smartart-open-check.json` beside the files has the version of PowerPoint and the result of each file, for the notes of a release.
