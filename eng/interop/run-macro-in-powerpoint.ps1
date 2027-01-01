# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Opens decks with an edited macro project in PowerPoint and runs their function Probe, which proves that PowerPoint compiled the project again (T33.10.04).
#
#   Invoke-PowerPoint.ps1 -AllowMacros -ScriptPath run-macro-in-powerpoint.ps1 -ArgumentList <folder of .pptm>, <report.json>
#
# The function gives back the text "ran" and does nothing else. Give the script only decks that the tests of this repository wrote: with -AllowMacros the macros of a file run.
param($app, [string] $folder, [string] $report)
$ErrorActionPreference = 'Stop'
$results = @()
foreach ($file in Get-ChildItem -LiteralPath $folder -Filter *.pptm | Sort-Object Name) {
    $result = [ordered]@{ file = $file.Name; opened = $false; answer = ''; error = '' }
    try {
        $deck = $app.Presentations.Open2007($file.FullName, -1, 0, 0, 0)
        try {
            $result.opened = $true
            # Run takes its arguments as a parameter array, and the COM binder of PowerShell finds no overload for a call without any: late binding by name does.
            $result.answer = [string] [System.__ComObject].InvokeMember('Run', [Reflection.BindingFlags]::InvokeMethod, $null, $app, [object[]] @("$($file.Name)!Module1.Probe"))
        }
        finally { $deck.Saved = -1; $deck.Close() }
    }
    catch { $result.error = ($_.Exception.Message -replace '\s+', ' ') }
    $results += $result
}
[IO.File]::WriteAllText($report, (ConvertTo-Json -InputObject $results -Depth 3) + "`n")
"$(@($results | Where-Object { $_.answer -eq 'ran' }).Count) of $($results.Count) projects ran"
if (@($results | Where-Object { $_.answer -ne 'ran' }).Count -gt 0) { throw 'A project did not run.' }
