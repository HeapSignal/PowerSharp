# Charts for the open check

Nothing is stored here. `ChartPowerPointOpenTests` makes the files when the nightly workflow runs it on the reference runner, where PowerPoint is, and leaves them in the results of the job (`artifacts/powerpoint`):

- `new/<type>`: one deck for each type that `AddChart` can make;
- `edited/<name>`: the edits of `ChartEdits`;
- `rewritten/<id>`: each deck of `corpus/charts/roundtrip/manifest.json`, with every chart written from the model, without the six that PowerPoint refuses before the rewrite too;
- `broken/label-position`: a line chart with the label position `outEnd`, which only bars have. PowerPoint has to repair it; the test fails when it does not.

`chart-open-check.json` beside the files has the version of PowerPoint and the result of each file, for the notes of a release.
