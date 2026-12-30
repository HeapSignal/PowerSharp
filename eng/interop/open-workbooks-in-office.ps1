# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Opens the workbooks of charts in Excel, and the charts in the data editor of PowerPoint (T16.03.02, TR-CHM-014). A script for the PowerPoint wrapper of the
# reference runner, which gives it a hidden Application object as its first parameter:
#
#   Invoke-PowerPoint.ps1 -ScriptPath open-workbooks-in-office.ps1 -ArgumentList <folder>, <report.json>
#
# The folder has <name>.xlsx and <name>.pptx, the deck whose first chart has that workbook. Excel is an instance of its own; it opens a workbook without a
# repair or not at all, because automation without alerts asks for the normal load only. A name with [Repaired] counts as repaired all the same.
param($app, [string]$folder, [string]$reportPath)
$ErrorActionPreference = 'Stop'

$excel = $null
$known = @(Get-Process EXCEL -ErrorAction SilentlyContinue | ForEach-Object Id)
try {
    $excel = New-Object -ComObject Excel.Application
    $excel.DisplayAlerts = $false
    $excel.AutomationSecurity = 3
    $excel.AskToUpdateLinks = $false
    $results = foreach ($file in Get-ChildItem -LiteralPath $folder -Filter *.xlsx | Sort-Object Name) {
        $result = [ordered]@{ name = $file.BaseName; excel = ''; sheets = 0; editor = ''; range = '' }
        $book = $null
        try {
            $book = $excel.Workbooks.Open($file.FullName, 0, $true)
            $result.sheets = $book.Worksheets.Count
            $result.excel = if ("$($book.Name) $($excel.Caption)" -match '\[(Repaired|Recovered)\]') { 'repaired' } else { 'opened' }
        }
        catch { $result.excel = 'error: ' + ($_.Exception.Message -replace '\s+', ' ') }
        finally { if ($book) { $book.Close($false) }; $book = $null }

        $deck = [IO.Path]::ChangeExtension($file.FullName, '.pptx')
        if (Test-Path -LiteralPath $deck) {
            $presentation = $null
            try {
                $presentation = $app.Presentations.Open2007($deck, -1, 0, 0, 0)
                $chart = $null
                foreach ($shape in $presentation.Slides.Item(1).Shapes) { if (-not $chart -and $shape.HasChart) { $chart = $shape.Chart } }
                $chart.ChartData.ActivateChartDataWindow()
                $data = $chart.ChartData.Workbook
                $result.range = $data.Worksheets.Item(1).UsedRange.Address($false, $false)
                $result.editor = if ("$($data.Name)" -match '\[(Repaired|Recovered)\]') { 'repaired' } else { 'opened' }
                $data.Close($false)
            }
            catch { $result.editor = 'error: ' + ($_.Exception.Message -replace '\s+', ' ') }
            finally { $data = $null; $chart = $null; if ($presentation) { $presentation.Saved = -1; $presentation.Close() }; $presentation = $null }
        }
        [pscustomobject]$result
    }
    [IO.File]::WriteAllText($reportPath, (ConvertTo-Json @($results) -Depth 3), [Text.UTF8Encoding]::new($false))
    "$(@($results).Count) workbooks"
}
finally {
    if ($excel) { $excel.Quit(); [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($excel) }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()

    # The data editor of PowerPoint is an Excel of its own, which stays when it has no window. One that was there before is somebody's.
    Start-Sleep -Seconds 1
    Get-Process EXCEL -ErrorAction SilentlyContinue | Where-Object { $_.Id -notin $known } | Stop-Process -Force -ErrorAction SilentlyContinue
}
