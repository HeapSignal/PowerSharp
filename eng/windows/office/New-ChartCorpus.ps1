# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Charts for the round trip that no deck of the corpus has as PowerPoint writes them (T16.02.01): shapes that a person drew into a chart, and charts that are linked to a workbook. Each deck is saved
# as PPTX and as Strict PPTX. The workbook is in a folder of the public account, so that no name of a person gets into a link; the folder is deleted at the end. Excel is started and ended here.
param($app, [string] $out)
$ErrorActionPreference = 'Stop'

function Save-Deck($deck, [string] $name) {
    $deck.RemovePersonalInformation = -1
    $deck.SaveAs((Join-Path $out "$name.pptx"), 24)
    $deck.SaveCopyAs((Join-Path $out "$name-strict.pptx"), 38)
    $slides = $deck.Slides.Count
    $deck.Close()
    "$name $slides slides"
}

$deck = $app.Presentations.Add(-1)   # with a window: without one, PowerPoint makes no chart
foreach ($type in @('column', 51), @('line', 4), @('pie', 5), @('scatter', -4169), @('area', 1), @('radar', -4151)) {
    $slide = $deck.Slides.Add($deck.Slides.Count + 1, 12)
    $shape = $slide.Shapes.AddChart2(-1, $type[1], 60, 40, 640, 420, $true)
    $shape.Name = $type[0]
    $chart = $shape.Chart
    try { Close-ChartBook $chart } catch { }
    try {
        $box = $chart.Shapes.AddShape(1, 40, 40, 120, 50); $box.TextFrame2.TextRange.Text = 'A note'; $box.Fill.ForeColor.RGB = 0x2878D0
        $null = $chart.Shapes.AddLine(160, 65, 300, 200)
        $oval = $chart.Shapes.AddShape(9, 300, 180, 60, 60); $oval.Fill.Visible = 0; $oval.Line.Weight = 3
    }
    catch { "$($type[0]): $($_.Exception.Message)" }
}
Save-Deck $deck 'powerpoint-chart-user-shapes'

$sources = Join-Path $env:PUBLIC 'powersharp-charts'
$null = New-Item -ItemType Directory -Force -Path $sources
$excel = $null
try {
    $excel = New-Object -ComObject Excel.Application
    $excel.DisplayAlerts = $false
    $book = $excel.Workbooks.Add()
    $sheet = $book.Worksheets.Item(1)
    $row = 1
    foreach ($line in @('', 'First', 'Second'), @('North', 4, 2), @('South', 3, 5), @('East', 6, 1), @('West', 2, 4)) {
        for ($i = 0; $i -lt 3; $i++) { Set-CellValue $sheet.Cells.Item($row, $i + 1) $line[$i] }
        $row++
    }
    $path = Join-Path $sources 'linked.xlsx'
    $book.SaveAs($path, 51)
    $deck = $app.Presentations.Add(0)
    foreach ($type in 51, 4, 5) {
        $frame = $sheet.ChartObjects().Add(200, 20, 480, 300)
        $frame.Chart.ChartType = $type
        $frame.Chart.SetSourceData($sheet.Range('A1:C5'))
        $book.Save()
        $null = $frame.Chart.ChartArea.Copy()
        $slide = $deck.Slides.Add($deck.Slides.Count + 1, 12)
        $pasted = $slide.Shapes.Paste().Item(1)
        "type $type is linked: $($pasted.HasChart -and $pasted.Chart.ChartData.IsLinked)"
    }
    Save-Deck $deck 'powerpoint-chart-links'
    $book.Close($false)
}
finally {
    if ($excel) { $excel.Quit(); $null = [Runtime.InteropServices.Marshal]::ReleaseComObject($excel) }
    Remove-Item -LiteralPath $sources -Recurse -Force -ErrorAction SilentlyContinue
}
