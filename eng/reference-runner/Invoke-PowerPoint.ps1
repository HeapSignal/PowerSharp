# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Runs a script against a PowerPoint of its own (spec 36 section 4.8, FR-TST-170, FR-TST-504). The scripts of eng/interop and of corpus/ that need PowerPoint
# take the Application object as their first parameter and get it from here:
#
#   eng/reference-runner/Invoke-PowerPoint.ps1 -ScriptPath eng/interop/save-encrypted-in-powerpoint.ps1 -ArgumentList out.pptx, password
#
# One caller at a time. It never touches a PowerPoint that is open already: it waits for that to close and then gives up with "in use". Macros stay off.
# When the script takes longer than -TimeoutSeconds, the PowerPoint that was started here is ended. For the opt-in tests set POWERSHARP_POWERPOINT_WRAPPER
# to the path of this file.
param(
    [Parameter(Mandatory)][string]$ScriptPath,
    [string[]]$ArgumentList = @(),
    [int]$TimeoutSeconds = 150,
    [int]$WaitSeconds = 40)
$ErrorActionPreference = 'Stop'

function Wait-NoPowerPoint([int]$seconds) {
    $until = [DateTime]::UtcNow.AddSeconds($seconds)
    while (Get-Process POWERPNT -ErrorAction SilentlyContinue) {
        if ([DateTime]::UtcNow -ge $until) { return $false }
        Start-Sleep -Milliseconds 250
    }
    return $true
}

$mutex = [System.Threading.Mutex]::new($false, 'Local\PowerSharp.PowerPoint')
$owned = $false
$started = $null
$guard = $null
$app = $null
try {
    try { $owned = $mutex.WaitOne([TimeSpan]::FromSeconds($WaitSeconds)) } catch [System.Threading.AbandonedMutexException] { $owned = $true }
    if (-not $owned -or -not (Wait-NoPowerPoint $WaitSeconds)) { throw 'PowerPoint is in use.' }

    $app = New-Object -ComObject PowerPoint.Application
    $started = @(Get-Process POWERPNT -ErrorAction SilentlyContinue)
    if ($started.Count -ne 1) { throw 'PowerPoint did not start.' }
    $app.AutomationSecurity = 3   # msoAutomationSecurityForceDisable
    $app.DisplayAlerts = 1        # ppAlertsNone

    # A call into PowerPoint cannot be stopped from here, so another process ends PowerPoint when the time is over.
    $kill = "Start-Sleep -Seconds $TimeoutSeconds; Stop-Process -Id $($started[0].Id) -Force -ErrorAction SilentlyContinue"
    $guard = Start-Process powershell.exe -ArgumentList '-NoProfile', '-NonInteractive', '-Command', "`"$kill`"" -WindowStyle Hidden -PassThru
    & $ScriptPath $app @ArgumentList
}
finally {
    if ($guard -and -not $guard.HasExited) { Stop-Process -Id $guard.Id -Force -ErrorAction SilentlyContinue }
    if ($app) {
        try { $app.Quit() } catch { Write-Warning "Quit: $($_.Exception.Message)" }
        [void][System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($app)
        $app = $null
    }

    # A presentation that a script still refers to keeps PowerPoint alive until its wrapper is collected.
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()
    if ($started -and -not (Wait-NoPowerPoint 15)) { $started | Stop-Process -Force -ErrorAction SilentlyContinue }
    if ($owned) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}
