# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Measures the widths of columns and the heights of rows in Excel (T31.26.04, spec 31 section 6.11): for several default fonts the width in points of each width in characters, the
# width of a column that has none of its own, and the height of a row for each size of its text. Points are 0.75 pixels at 100 percent; the scale of the screen is in the report.
param($app, [string] $out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$graphics = [System.Drawing.Graphics]::FromHwnd([IntPtr]::Zero); $dpi = $graphics.DpiX; $graphics.Dispose()
$fonts = @()
foreach ($font in @(@('Calibri', 11), @('Arial', 10), @('Aptos Narrow', 11), @('Times New Roman', 12), @('Calibri', 14))) {
    $book = $app.Workbooks.Add(-4167)
    $sheet = $book.Worksheets.Item(1)
    $normal = $book.Styles.Item('Normal').Font
    $normal.Name = $font[0]; $normal.Size = [double] $font[1]
    $widths = @()
    foreach ($characters in 0.5, 1, 2, 5, 8, 8.43, 9.14, 10, 12.5, 20, 50, 100, 255) {
        $sheet.Columns.Item(2).ColumnWidth = [double] $characters
        $widths += [ordered]@{ asked = $characters; characters = $sheet.Columns.Item(2).ColumnWidth; points = $sheet.Columns.Item(2).Width }
    }
    $heights = @()
    foreach ($size in 6, 8, 9, 10, 11, 12, 14, 18, 24, 36, 72) {
        $cell = $sheet.Cells.Item(1, 4)
        Set-CellValue ($cell) ('Ag'); $cell.Font.Size = [double] $size
        $null = $sheet.Rows.Item(1).AutoFit()
        $heights += [ordered]@{ size = $size; points = $sheet.Rows.Item(1).RowHeight }
    }
    $fonts += [ordered]@{ font = $font[0]; size = $font[1]; standardWidth = $sheet.StandardWidth; defaultPoints = $sheet.Columns.Item(1).Width; standardHeight = $sheet.StandardHeight; widths = $widths; heights = $heights }
    $book.RemovePersonalInformation = $true
    $book.SaveAs((Join-Path $out ('widths-{0}-{1}.xlsx' -f ($font[0] -replace ' ', '').ToLowerInvariant(), $font[1])), 51)
    $book.Close($false)
}
[IO.File]::WriteAllText((Join-Path $out 'widths.json'), (ConvertTo-Json -Depth 6 -InputObject ([ordered]@{ producer = "Excel $($app.Version) build $($app.Build)"; dpi = $dpi; fonts = $fonts })).Replace("`r`n", "`n") + "`n")
"$($fonts.Count) fonts at $dpi dpi"
