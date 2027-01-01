# Chart lint rules PSL1601 to PSL1614

The structural lint rules of charts (spec 16 section 12.5, FR-CHM-435), in `src/PowerSharp/Agent/Lint/Charts/ChartLintRules.cs`. A rule suggests an operation only when that operation removes the finding; PSL1604, PSL1605 and PSL1611 wait for operations that are not there yet.

## PSL1601

- Name: `PieFamilyChartWithNegativeValues`
- Meaning: Pie-family chart with negative values or a zero total.
- Severity: warning
- Raised by: `validate` and lint

Remediation: Use columns or bars, for example with `setChartType` and clusteredColumn; parts that do not add up to a whole do not suit this chart.

## PSL1602

- Name: `PieOrDoughnutWithMore`
- Meaning: Pie or doughnut with more than 7 slices.
- Severity: info
- Raised by: `validate` and lint

Remediation: Use bars with `setChartType` and clusteredBar, or gather the small slices with barOfPie.

## PSL1603

- Name: `ThreeDPresetUsedWhere2DEquivalent`
- Meaning: 3D preset used where a 2D equivalent exists.
- Severity: info
- Raised by: `validate` and lint

Remediation: Use the flat form of the same type with `setChartType`; depth makes values hard to compare.

## PSL1604

- Name: `ChartCachesStaleRelativeToWorkbook`
- Meaning: Chart caches stale relative to the workbook.
- Severity: warning
- Raised by: `validate` and lint

Remediation: Apply the suggested `refreshChartData`, so that the chart shows the values that its workbook has.

## PSL1605

- Name: `ChartLinkedToExternalWorkbook`
- Meaning: Chart linked to an external workbook.
- Severity: warning
- Raised by: `validate` and lint

Remediation: Embed the workbook with `embedWorkbook`, so that the data can be edited on another computer too.

## PSL1606

- Name: `ColumnOrBarChartWhoseValue`
- Meaning: Column or bar chart whose value axis minimum is set above zero (truncated baseline).
- Severity: info
- Raised by: `validate` and lint

Remediation: Let the value axis start at zero with `setAxis` and min "auto"; the length of a bar has to match its value.

## PSL1607

- Name: `SecondaryValueAxisWithoutAxisTitles`
- Meaning: Secondary value axis without axis titles on both value axes.
- Severity: warning
- Raised by: `validate` and lint

Remediation: Give both value axes a title with `setAxis`, so that readers know which series belongs to which axis.

## PSL1608

- Name: `LegendShownOnSingleSeriesChart`
- Meaning: Legend shown on a single-series chart that is not pie-family.
- Severity: info
- Raised by: `validate` and lint

Remediation: Hide the legend with `setLegend` and visible false, because the title already names the only series.

## PSL1609

- Name: `ChartWithoutTitleAndWithoutAxis`
- Meaning: Chart without a title and without axis titles.
- Severity: warning
- Raised by: `validate` and lint

Remediation: setChartTitle with the summary's subject

## PSL1610

- Name: `SeriesWithNoPlottableValue`
- Meaning: Series with no plottable value.
- Severity: warning
- Raised by: `validate` and lint

Remediation: Remove the empty series with `deleteSeries`, or give it values with `setChartData`.

## PSL1611

- Name: `MoreThan8SeriesInOne`
- Meaning: More than 8 series in one chart (colors hard to tell apart).
- Severity: info
- Raised by: `validate` and lint

Remediation: setChartStyle with an accessible palette

## PSL1612

- Name: `PlottedCellsContainErrorValuesOther`
- Meaning: Plotted cells contain error values other than #N/A.
- Severity: error
- Raised by: `validate` and lint

Remediation: Correct the cells of the workbook that the hint names, or write plain values with `setChartData`.

## PSL1613

- Name: `StackedChartWithNegativeValues`
- Meaning: Stacked chart with negative values.
- Severity: info
- Raised by: `validate` and lint

Remediation: setChartType with the clustered equivalent

## PSL1614

- Name: `WorkbookFormulasUseUnsupportedFunctionsSo`
- Meaning: Workbook formulas use unsupported functions, so displayed values may be stale.
- Severity: warning
- Raised by: `validate` and lint

Remediation: Replace the functions that the hint lists, or write the values themselves with `setChartData`.
