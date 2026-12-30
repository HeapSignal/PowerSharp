# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the workbooks that the import of spreadsheets is tested with (T31.29.06): formats, styles, hidden and grouped rows and columns, a filter, merges and charts. Excel's own text
# of every cell is in <name>.json beside the workbook.
param($app, [string] $out)
$ErrorActionPreference = 'Stop'
function Save-Book($book, [string] $name) {
    $app.Calculate()
    $cells = @(foreach ($sheet in $book.Worksheets) { foreach ($cell in $sheet.UsedRange.Cells) { if ($cell.Text -ne '') { [ordered]@{ sheet = $sheet.Name; cell = $cell.Address($false, $false); text = $cell.Text; hidden = [bool] ($cell.EntireRow.Hidden -or $cell.EntireColumn.Hidden) } } } })
    $book.RemovePersonalInformation = $true
    $book.SaveAs((Join-Path $out "$name.xlsx"), 51)
    $book.Close($false)
    [IO.File]::WriteAllText((Join-Path $out "$name.json"), (ConvertTo-Json -Depth 4 -InputObject ([ordered]@{ producer = "Excel $($app.Version) build $($app.Build)"; cells = $cells })).Replace("`r`n", "`n") + "`n")
    "$name $($cells.Count) cells"
}

$book = $app.Workbooks.Add(-4167); $sheet = $book.Worksheets.Item(1)
$row = 0
foreach ($code in '0', '0.00', '#,##0', '#,##0.00', '0%', '0.00%', '0.00E+00', '# ?/?', '# ??/??', 'm/d/yyyy', 'd-mmm-yy', 'h:mm AM/PM', '[h]:mm:ss', '$#,##0.00', '#,##0;[Red]-#,##0', '_(* #,##0.00_);_(* (#,##0.00);_(* "-"??_);_(@_)', 'General') {
    $row++; $column = 0
    foreach ($value in 1234.567, -0.5, 0, 45322.75) { $column++; $cell = $sheet.Cells.Item($row, $column); $cell.Value2 = $value; $cell.NumberFormat = $code }
}
$null = $sheet.Columns.AutoFit()
Save-Book $book 'excel-formats'

$book = $app.Workbooks.Add(-4167); $sheet = $book.Worksheets.Item(1)
$row = 0
foreach ($name in 'Normal', 'Good', 'Bad', 'Neutral', 'Calculation', 'Heading 1', 'Heading 2', 'Total', 'Accent1', '40% - Accent3', 'Note') {
    $row++; $sheet.Cells.Item($row, 1).Value2 = $name
    try { $sheet.Cells.Item($row, 1).Style = $name } catch { $sheet.Cells.Item($row, 1).Value2 = "no style $name" }   # the names are translated in other languages
}
$cell = $sheet.Range('C1'); $cell.Value2 = 'Bold and wrapped text in one cell'; $cell.Font.Bold = $true; $cell.WrapText = $true; $cell.HorizontalAlignment = -4108
$cell = $sheet.Range('C2'); $cell.Value2 = 'Turned'; $cell.Orientation = 45
$cell = $sheet.Range('C3'); $cell.Value2 = 'Rich text'; $cell.Characters(1, 4).Font.Color = 255
$cell = $sheet.Range('C4'); $cell.Value2 = 'Theme'; $cell.Interior.ThemeColor = 5; $cell.Interior.TintAndShade = 0.4
foreach ($side in 7, 8, 9, 10) { $sheet.Range('C6').Borders.Item($side).LineStyle = 1; $sheet.Range('C6').Borders.Item($side).Weight = 4 }
$sheet.Range('E1:F3').Value2 = 'part'; $null = $sheet.Range('E1:F2').Merge()
$sheet.ListObjects.Add(1, $sheet.Range('H1:J4'), $null, 2).TableStyle = 'TableStyleMedium2'
Save-Book $book 'excel-styles'

$book = $app.Workbooks.Add(-4167); $sheet = $book.Worksheets.Item(1)
foreach ($r in 1..12) { foreach ($c in 1..6) { $sheet.Cells.Item($r, $c).Value2 = $r * 10 + $c } }
$sheet.Rows.Item(3).Hidden = $true
$sheet.Columns.Item(2).Hidden = $true
$null = $sheet.Rows.Item('5:7').Group(); $sheet.Outline.ShowLevels(1) | Out-Null
$sheet.Columns.Item(5).ColumnWidth = 20
$sheet.Rows.Item(2).RowHeight = 40
$filtered = $book.Worksheets.Add([Type]::Missing, $sheet); $filtered.Name = 'Filtered'
$filtered.Range('A1').Value2 = 'Kind'; $filtered.Range('B1').Value2 = 'Number'
foreach ($r in 2..9) { $filtered.Cells.Item($r, 1).Value2 = $(if ($r % 2) { 'odd' } else { 'even' }); $filtered.Cells.Item($r, 2).Value2 = $r }
$null = $filtered.Range('A1:B9').AutoFilter(1, 'odd')
Save-Book $book 'excel-hidden'

$book = $app.Workbooks.Add(-4167); $sheet = $book.Worksheets.Item(1)
$r = 1; foreach ($line in @(@('', 'North', 'South'), @('a', 1, 4), @('b', 3, 2), @('c', 2, 5))) { $c = 1; foreach ($value in $line) { $sheet.Cells.Item($r, $c).Value2 = $value; $c++ }; $r++ }
$top = 80
foreach ($type in 51, 57, 4, 5, -4169, 1, -4120) {   # columns, bars, lines, pie, scatter, area, doughnut
    $chart = $sheet.ChartObjects().Add(260, $top, 320, 200).Chart
    $chart.ChartType = $type
    $chart.SetSourceData($sheet.Range('A1:C4'))
    $chart.HasTitle = $true; $chart.ChartTitle.Text = "Type $type"
    $top += 210
}
Save-Book $book 'excel-charts'
