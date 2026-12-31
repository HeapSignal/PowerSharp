# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Opens the workbooks of charts in Excel, and the charts in the data editor of PowerPoint (T16.03.02, TR-CHM-014). A script for the PowerPoint wrapper of the
# reference runner, which gives it a hidden Application object as its first parameter:
#
#   Invoke-PowerPoint.ps1 -ScriptPath open-workbooks-in-office.ps1 -ArgumentList <folder>, <report.json>
#
# The folder has <name>.xlsx and <name>.pptx, the deck whose first chart has that workbook. Excel is an instance of its own; it opens a workbook without a
# repair or not at all, because automation without alerts asks for the normal load only. A name with [Repaired] counts as repaired all the same.
# A PowerPoint that dies while a deck is open is started again and the deck is tried once more; the deck is reported only when PowerPoint dies again.
param($app, [string]$folder, [string]$reportPath)
$ErrorActionPreference = 'Stop'

# The wrapper has seen that no PowerPoint ran before its own, so the one that runs now is the one that it started.
$ours = @(Get-Process POWERPNT -ErrorAction SilentlyContinue | ForEach-Object Id)
$restarted = $false
$guard = $null

function Test-PowerPoint {
    try { [void]$app.Presentations.Count; return $true } catch { return $false }
}

# Ends what is left of the dead PowerPoint and starts another one, with a guard like that of the wrapper, whose guard knows the first one only.
function Restart-PowerPoint {
    if ($script:guard) { Stop-Process -Id $script:guard.Id -Force -ErrorAction SilentlyContinue }
    foreach ($id in $script:ours) { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue }
    $until = [DateTime]::UtcNow.AddSeconds(30)
    while (Get-Process POWERPNT -ErrorAction SilentlyContinue) {
        if ([DateTime]::UtcNow -ge $until) { throw 'PowerPoint is in use.' }
        Start-Sleep -Milliseconds 250
    }
    $script:app = New-Object -ComObject PowerPoint.Application
    $script:restarted = $true
    $script:ours = @(Get-Process POWERPNT -ErrorAction SilentlyContinue | ForEach-Object Id)
    $script:app.AutomationSecurity = 3
    $script:app.DisplayAlerts = 1
    $kill = "Start-Sleep -Seconds 150; Stop-Process -Id $($script:ours -join ',') -Force -ErrorAction SilentlyContinue"
    $script:guard = Start-Process powershell.exe -ArgumentList '-NoProfile', '-NonInteractive', '-Command', "`"$kill`"" -WindowStyle Hidden -PassThru
}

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
            foreach ($attempt in 1, 2) {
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
                finally {
                    $data = $null; $chart = $null
                    # A PowerPoint that has died cannot close anything.
                    if ($presentation) { try { $presentation.Saved = -1; $presentation.Close() } catch { Write-Warning "Close: $($_.Exception.Message)" } }
                    $presentation = $null
                }
                if (Test-PowerPoint) { break }
                Write-Warning "PowerPoint died at $($file.BaseName), attempt $attempt."
                Restart-PowerPoint
                if ($result.editor -eq 'opened') { break }
            }
        }
        [pscustomobject]$result
    }
    [IO.File]::WriteAllText($reportPath, (ConvertTo-Json @($results) -Depth 3), [Text.UTF8Encoding]::new($false))
    "$(@($results).Count) workbooks"
}
finally {
    # The wrapper ends the PowerPoint that it started; one that was started here is ended here.
    if ($restarted) {
        if ($guard) { Stop-Process -Id $guard.Id -Force -ErrorAction SilentlyContinue }
        try { $app.Quit() } catch { Write-Warning "Quit: $($_.Exception.Message)" }
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($app)
        [GC]::Collect(); [GC]::WaitForPendingFinalizers()
        Start-Sleep -Seconds 5
        foreach ($id in $ours) { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue }
    }
    if ($excel) { $excel.Quit(); [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($excel) }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()

    # The data editor of PowerPoint is an Excel of its own, which stays when it has no window. One that was there before is somebody's.
    Start-Sleep -Seconds 1
    Get-Process EXCEL -ErrorAction SilentlyContinue | Where-Object { $_.Id -notin $known } | Stop-Process -Force -ErrorAction SilentlyContinue
}
