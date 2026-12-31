# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes one edit of chart data in PowerPoint and saves the deck after it (T16.03.01, T16.17.08): the edit of a scenario of corpus/charts/dataapi or corpus/charts/workbooks/scenarios.
# The edits go through the workbook that PowerPoint opens in Excel for the chart, and through the series of the chart, as a person makes them.
param($app, [string] $before, [string] $after, [string] $scenario)
$ErrorActionPreference = 'Stop'

function Set-Cells($sheet, $cells) {
    foreach ($address in $cells.Keys) {
        $value = $cells[$address]
        $cell = $sheet.Range($address)
        if ($null -eq $value) { $null = $cell.ClearContents() }
        elseif ($value -is [string] -and $value.StartsWith('=')) { $cell.Formula = $value }
        else { Set-CellValue $cell $value }
    }
}
# The table of the worksheet and the range of the chart grow and shrink together.
function Set-Source($chart, $sheet, [string] $range) {
    if ($sheet.ListObjects.Count -gt 0) { $sheet.ListObjects.Item(1).Resize($sheet.Range($range)) }
    $corners = $range -split ':' | ForEach-Object { $_ -replace '^([A-Z]+)(\d+)$', '$$$1$$$2' }
    $chart.SetSourceData("='$($sheet.Name)'!$($corners -join ':')")
}

$deck = $app.Presentations.Open2007($before, 0, 0, -1, 0)   # with a window: the chart data needs one
try {
    $chart = @($deck.Slides.Item(1).Shapes | Where-Object { $_.HasChart })[0].Chart
    if ($scenario -eq 'literal-only') {
        # Without Activate, which would make a workbook from the literal values. Reading Series.Formula of such a chart ends PowerPoint 16.0 build 20729.
        $series = $chart.SeriesCollection().NewSeries()
        $series.Name = 'East'
        $series.Values = [object[]](5, 6)
        foreach ($i in 1..$chart.SeriesCollection().Count) { $chart.SeriesCollection($i).XValues = [object[]]('x', 'y') }
        $deck.RemovePersonalInformation = -1
        $deck.SaveAs($after, 24)
        return "$scenario saved"
    }
    $chart.ChartData.Activate()
    $book = $chart.ChartData.Workbook
    $sheet = $book.Worksheets.Item(1)
    try {
        switch ($scenario) {
            'add-series' { Set-Cells $sheet ([ordered]@{ D1 = 'East'; D2 = 5; D3 = 6 }); Set-Source $chart $sheet 'A1:D3' }
            { $_ -in 'insert-series', 'insert-series-by-range' } { $null = $sheet.Columns.Item(3).Insert(); Set-Cells $sheet ([ordered]@{ C1 = 'East'; C2 = 5; C3 = 6 }); Set-Source $chart $sheet 'A1:D3' }
            'remove-series' { $null = $chart.SeriesCollection(1).Delete() }
            'move-series' { $chart.SeriesCollection(2).PlotOrder = 1 }
            'set-categories' { Set-Cells $sheet ([ordered]@{ A2 = 'x'; A3 = 'y' }) }
            'insert-category' { $null = $sheet.Rows.Item(3).Insert(); Set-Cells $sheet ([ordered]@{ A3 = 'new' }); Set-Source $chart $sheet 'A1:C4' }
            'remove-category' { $null = $sheet.Rows.Item(2).Delete() }
            'switch-row-column' { $chart.PlotBy = 1 }
            'set-data-range' { Set-Source $chart $sheet 'A1:B3' }
            'cells-and-formulas' { Set-Cells $sheet ([ordered]@{ B2 = 10.5; A4 = 'last' }) }
            'series-and-categories' {
                Set-Cells $sheet ([ordered]@{ A2 = 'x'; A3 = 'y'; A4 = 'z'; B1 = 'Up'; B2 = 5; B3 = $null; B4 = 7; D1 = 'New'; D2 = 0.1; D3 = 0.2; D4 = 0.3 })
                Set-Source $chart $sheet 'A1:D4'
                $null = $sheet.Rows.Item(2).Delete()
            }
            'hidden-rows' { Set-Cells $sheet ([ordered]@{ B4 = 30 }) }
            'blanks-and-errors' { Set-Cells $sheet ([ordered]@{ B2 = $null; A3 = $null; B3 = '=NA()'; B4 = '=1/0'; B5 = 'text'; B6 = $true }) }
            'multi-level-categories' { Set-Cells $sheet ([ordered]@{ A4 = 'later'; B3 = 'rest' }) }
            'waterfall-cells' { Set-Cells $sheet ([ordered]@{ B3 = '=B2/4'; A4 = 'end' }) }
            'treemap-sizes' { Set-Cells $sheet ([ordered]@{ C2 = 4; C3 = 5; C4 = 6 }); Set-Cells $sheet ([ordered]@{ C4 = 7.25 }) }
            'dates-1900' { $sheet.Range('A2:A3').NumberFormat = 'yyyy-mm-dd'; Set-Cells $sheet ([ordered]@{ A2 = 45322; A3 = 45351 }); Set-Cells $sheet ([ordered]@{ A2 = 45306 }) }
            'dates-1904' { $sheet.Range('A2:A3').NumberFormat = 'yyyy-mm-dd'; Set-Cells $sheet ([ordered]@{ A2 = 43860; A3 = 43889 }); Set-Cells $sheet ([ordered]@{ A2 = 43844 }) }
            'unsupported-function' { Set-Cells $sheet ([ordered]@{ B2 = 8 }) }
            default { throw "Unknown scenario $scenario." }
        }
    }
    finally {
        $sheet = $null; $book = $null
        Close-ChartBook $chart
    }
    $deck.RemovePersonalInformation = -1
    $deck.SaveAs($after, 24)
    "$scenario saved"
}
finally { $deck.Saved = -1; $deck.Close() }
