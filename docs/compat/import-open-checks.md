# Open checks of imported tables and charts

What a person does once for a release: open what PowerSharp imported from a workbook in PowerPoint, and the workbooks inside it in Excel (T31.29.06, TR-IMP-014). Every check is recorded in the table at the end, also one that passes. **No check has been made yet.**

## What runs by itself

| Check | Where |
|---|---|
| The texts, styles, hidden cells and charts of workbooks that Excel made | `ExcelFixtureSuiteTests` in `tests/PowerSharp.Tests` |
| A deck with the tables and charts of these workbooks loads again | `OfficeCheckDeckTests.ImportedWorkbooks_HaveTheirTablesAndChartsAfterLoading` in `tests/PowerSharp.Conformance` |
| PowerPoint opens this deck without a repair, and Excel the workbooks of its charts | `eng/windows/Run-WindowsTasks.ps1`, steps `open` and `workbooks`; not run with this deck yet |

## Checklist for a release

Make the deck first; the test writes `import/excel.pptx` into the folder. It has 12 slides: a table for each of the 5 worksheets, and the 7 charts after the table of their worksheet. Without the files of the corpus the test is inconclusive and writes nothing.

```powershell
$env:POWERSHARP_POWERPOINT_DECKS = "$PWD\artifacts\open-checks"
dotnet test tests/PowerSharp.Conformance -c Release --filter "FullyQualifiedName~ImportedWorkbooks_HaveTheirTablesAndCharts"
```

The workbooks are `team-authored/excel-formats`, `excel-styles`, `excel-hidden` and `excel-charts` of the corpus. For PowerPoint and Excel for Windows, Microsoft 365, in the current version:

1. Open `import/excel.pptx`. No repair prompt may appear.
2. Compare each table with its worksheet in Excel: texts, fonts, fills, borders and merged cells. Hidden rows and columns are missing. The text that is turned by 45 degrees in the worksheet is level; this is reported on import.
3. Compare each chart with the chart in Excel: type, title, colors, axes and legend.
4. On each chart choose **Chart Design > Edit Data > Edit Data in Excel**. The workbook opens without a repair, with the data of the chart. Change a value; the chart follows.
5. Save a copy, close it and open it again.

## Record

| Release | Date | PowerPoint and Excel version | Result | Issue |
|---|---|---|---|---|
| | | | | |
