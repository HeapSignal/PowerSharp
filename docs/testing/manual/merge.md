# Merge acceptance

Checks that PowerPoint opens merged presentations without a repair (TR-LOW-003; T34.12.03). The merges in each formatting mode, with other slide sizes, each scaling and with and without a section for each source are automated in
`tests/PowerSharp.Conformance/Conversion/MergeAcceptanceTests.cs`: the results are checked against the schemas and read again. The steps below need Windows with PowerPoint installed.

## Procedure

1. Build the open check: `dotnet build tools/reference-render -c Release`.
2. Set `POWERSHARP_REFERENCE_RENDER` to the path of the built `powersharp-reference-render.dll`.
3. Run the test `EveryMerge_OpensInPowerPoint` of `tests/PowerSharp.Conformance`. It writes one merge for each mode, scaling and kind of sections and a damaged control file, opens each in PowerPoint and passes when every merge
   opens with its number of slides and PowerPoint refuses the control file. Without the variable the test is inconclusive.
4. Record the run below: date, PowerPoint version and build, numbers and every exception. Never commit the files.

On macOS set `POWERSHARP_POWERPOINT_DECKS` to an empty folder outside the repository instead: the acceptance test saves its merges into the subfolder `merges`. Open them one by one. That run has no damaged control file.

## Record

| Date | PowerPoint | Merges | Result |
|---|---|---|---|
| 2026-12-28 | 16.118.1 for macOS | 18: three formatting modes, three scalings, with and without a section for each source; 11 slides each | All opened without a repair question; saved again without a loss |
| | Windows | | Not run yet. |
