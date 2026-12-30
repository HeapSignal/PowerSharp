# Golden files of chart workbooks

- `WorkbookScenarioTests.*`: the chart and the sheet of each scenario of `corpus/charts/workbooks/scenarios/manifest.json`.
- `WorkbookOpenTests.TheWorkbooks_AreWhatTheyWere.*.xml`: all parts of a workbook that the library writes into a new chart (`new.`), makes from the caches of a chart whose workbook is damaged (`recovered.`) or writes for a scenario (`scenario.`). Many kinds of charts have the same cells, so each content is here once, and `index.txt` says which file each workbook must be equal to.

`WorkbookOpenTests` also validates every workbook against the Transitional SpreadsheetML schemas and those of [MS-XLSX], and opens each in Excel and in the data editor of PowerPoint. The last check runs on Windows with Office when `POWERSHARP_POWERPOINT_WRAPPER` names `eng/reference-runner/Invoke-PowerPoint.ps1`. A workbook in which two sheets have one ID proves in every run that Excel's repair is seen.

To write the files again after an intended change, run `WorkbookOpenTests` with `POWERSHARP_UPDATE_SNAPSHOTS=1`, look at the difference, and let Excel open the workbooks again.
