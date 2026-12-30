# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Opens presentations with macros in PowerPoint and runs a probe macro of each (T33.10.04, TR-VBA-003). A script for the PowerPoint wrapper of the reference
# runner, which gives it a hidden Application object as its first parameter:
#
#   Invoke-PowerPoint.ps1 -ScriptPath run-macros-in-powerpoint.ps1 -ArgumentList <jobs.json>, <report.json>
#
# A job is { "file": "...", "macro": "Module.Sub", "artifact": "..." }. The macro gets the path of the artifact and writes that file. PowerPoint has to compile
# the project for that, because PowerSharp writes the source code only. Macros are allowed for this process and only while a file of a job opens; no
# setting of the Trust Center is read or changed. Give it only files that the tests made.
param($app, [string]$jobsPath, [string]$reportPath)
$ErrorActionPreference = 'Stop'

$results = foreach ($job in @(Get-Content -LiteralPath $jobsPath -Raw -Encoding UTF8 | ConvertFrom-Json | ForEach-Object { $_ })) {
    $result = [ordered]@{ file = $job.file; opened = $false; hasProject = $false; ran = $false; error = '' }
    $presentation = $null
    try {
        $app.AutomationSecurity = 1   # msoAutomationSecurityLow
        try { $presentation = $app.Presentations.Open2007($job.file, 0, 0, 0, 0) } finally { $app.AutomationSecurity = 3 }
        $result.opened = $true
        $result.hasProject = [bool]$presentation.HasVBProject
        [void]$app.Run("$($presentation.Name)!$($job.macro)", $job.artifact)
        $result.ran = $true
    }
    catch { $result.error = $_.Exception.Message -replace '\s+', ' ' }
    finally {
        if ($presentation) { $presentation.Saved = -1; $presentation.Close() }
        $presentation = $null
    }
    [pscustomobject]$result
}
[IO.File]::WriteAllText($reportPath, (ConvertTo-Json @($results) -Depth 3), [Text.UTF8Encoding]::new($false))
"$(@($results | Where-Object ran).Count) of $(@($results).Count) macros ran"
