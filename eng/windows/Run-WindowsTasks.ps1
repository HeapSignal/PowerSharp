# Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#Requires -Version 5.1
<#
.SYNOPSIS
    Does everything of the backlog that needs Windows, PowerPoint for Windows or Excel and no person (docs/dev/windows-tasks.md).

.DESCRIPTION
    Runs in Windows PowerShell 5.1 and in PowerShell 7, on the desktop of a signed-in person. Close PowerPoint and Excel first, and do not use them while it runs.
    A step that is done is not done again, so after a stop the same command goes on. A step whose program is missing is skipped with the reason; a step that fails does not stop
    the others. A file that takes longer than its time ends only the PowerPoint or Excel that the script started.

    The script installs nothing, changes no setting of Windows or Office, changes nothing in the certificate store and sends nothing anywhere.

    Results:  <Results>/summary.md, summary.json, tasks/<task>.json, steps/<step>/   (artifacts/windows, which Git ignores)
    For Git:  corpus/baselines, corpus/charts, docs/research/windows   (look at them with git diff, then commit)
    For the corpus store:  <Additions>   (next to the store; copy the folder to the computer where the corpus is kept)

.PARAMETER Check
    Only say what is there and what is missing. Exit code 1 when a step would be skipped.
.PARAMETER List
    Only show the steps, their tasks and what each did.
.PARAMETER Only
    Steps or tasks to do, for example -Only open,T17.07.01. The steps that they need (build, corpus, decks) have to be done before.
.PARAMETER Skip
    Steps or tasks to leave out.
.PARAMETER Again
    Do steps again that are done.
.PARAMETER Store
    The corpus store. Default: PowerSharp.CorpusStore beside the repository.
.PARAMETER Results
    The folder of the results. Default: artifacts/windows in the repository.
.PARAMETER Additions
    The folder for new files of the corpus store. Default: PowerSharp.CorpusStore.Additions beside the repository.
.PARAMETER Seconds
    The limit for one file in PowerPoint or Excel. Default: 120.

.PARAMETER RemoteSession
    Make the pictures of equations in a remote session too. Without it the step visual-corpus stops there, because PowerPoint draws some brackets larger.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File eng\windows\Run-WindowsTasks.ps1
#>
[CmdletBinding()]
param([switch] $Check, [switch] $List, [string[]] $Only = @(), [string[]] $Skip = @(), [switch] $Again, [string] $Store = '', [string] $Results = '', [string] $Additions = '', [ValidateRange(10, 3600)] [int] $Seconds = 120, [switch] $RemoteSession)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Common.ps1')
. (Join-Path $PSScriptRoot 'Steps.ps1')

# "powershell -File" gives "a,b" as one text.
$Only = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$Skip = @($Skip | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$beside = Split-Path -Parent $repository
if (-not $Store) { $Store = Join-Path $beside 'PowerSharp.CorpusStore' }
if (-not $Results) { $Results = Join-Path $repository 'artifacts/windows' }
if (-not $Additions) { $Additions = Join-Path $beside 'PowerSharp.CorpusStore.Additions' }
$Results = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Results)
$Additions = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Additions)
$isWindowsPc = $env:OS -eq 'Windows_NT'
$steps = @(Get-Steps)

function Get-RegistryValue([string] $Path, [string] $Name) {
    if (-not $isWindowsPc) { return $null }
    $item = Get-ItemProperty -LiteralPath $Path -Name $Name -ErrorAction SilentlyContinue
    if ($item) { $item.$Name }
}

function Get-ProgramVersion([string] $File) {
    $path = Get-RegistryValue "HKLM:\Software\Microsoft\Windows\CurrentVersion\App Paths\$File" '(default)'
    if ($path -and (Test-Path -LiteralPath $path.Trim('"'))) { (Get-Item -LiteralPath $path.Trim('"')).VersionInfo.FileVersion }
}

# Name, whether it is met, and what was found or what to do.
function Get-Requirements {
    $found = [ordered]@{}
    function Add-Found([string] $Name, $Ok, [string] $Text) { $found[$Name] = [pscustomobject]@{ ok = [bool] $Ok; text = $Text } }
    Add-Found 'Windows' $isWindowsPc $(if ($isWindowsPc) { [Environment]::OSVersion.VersionString } else { 'Office automation needs Windows.' })
    $sdks = @()
    if (Get-Command dotnet -ErrorAction SilentlyContinue) { $sdks = @(& dotnet --list-sdks) }
    Add-Found 'Sdk' (@($sdks | Where-Object { $_ -like '11.*' }).Count) $(if ($sdks) { "found: $(($sdks | ForEach-Object { ($_ -split ' ')[0] }) -join ', '); 11.0.101 or later of 11.0 is needed" } else { 'Install the .NET SDK 11.0.101 (free).' })
    $powerPoint = Get-ProgramVersion 'powerpnt.exe'
    Add-Found 'PowerPoint' $powerPoint $(if ($powerPoint) { $powerPoint } else { 'Install and activate PowerPoint (paid).' })
    $excel = Get-ProgramVersion 'excel.exe'
    Add-Found 'Excel' $excel $(if ($excel) { $excel } else { 'Install and activate Excel (paid).' })
    $hasStore = Test-Path -LiteralPath $Store
    Add-Found 'Store' $hasStore $(if ($hasStore) { 'found' } else { 'Copy the folder PowerSharp.CorpusStore beside the repository, or give -Store.' })
    $files = @(Get-CorpusFiles $repository)
    $there = @($files | Where-Object { Test-Path -LiteralPath $_.Path }).Count
    $inStore = if ($hasStore) { @($files | Where-Object { Test-Path -LiteralPath (Join-Path $Store ($_.Sha256.Substring(0, 2) + '/' + $_.Sha256)) }).Count } else { 0 }
    Add-Found 'Corpus' ($there -gt 0) "$there of $($files.Count) files in the cache, $inStore in the store; the step corpus copies them"
    $built = (Test-Path -LiteralPath (Join-Path $repository 'tests/PowerSharp.Conformance/bin/Release')) -and (Test-Path -LiteralPath (Join-Path $repository 'src/PowerSharp.Cli/bin/Release'))
    Add-Found 'Build' $built $(if ($built) { 'found' } else { 'The step build makes it.' })
    $decks = (Test-Path -LiteralPath (Join-Path $Results 'decks/features')) -and (Test-Path -LiteralPath (Join-Path $Results 'visual'))
    Add-Found 'Decks' $decks $(if ($decks) { 'found' } else { 'The step decks writes them.' })
    $trust = (Get-RegistryValue 'HKCU:\Software\Microsoft\Office\16.0\PowerPoint\Security' 'AccessVBOM') -eq 1
    Add-Found 'VbaTrust' $trust $(if ($trust) { 'on; switch it off after the run' } else { 'PowerPoint: File, Options, Trust Center, Trust Center Settings, Macro Settings, "Trust access to the VBA project object model".' })
    $escrow = $env:POWERSHARP_ESCROW_THUMBPRINT -and $env:POWERSHARP_DOCRECRYPT -and (Test-Path -LiteralPath $env:POWERSHARP_DOCRECRYPT)
    Add-Found 'Escrow' $escrow $(if ($escrow) { 'found' } else { 'A test certificate, a registry value and DocRecrypt: docs/dev/windows-tasks.md, "Encryption for a certificate".' })
    $found
}

if ($List) {
    foreach ($step in $steps) {
        $old = Read-JsonFile (Join-Path $Results "steps/$($step.Id)/step.json")
        '{0,-16} {1,-8} about {2,3} min  {3}' -f $step.Id, $(if ($old) { $old.status } else { '-' }), $step.Minutes, $step.Title
        if ($step.Tasks) { '{0,-26}{1}' -f '', ($step.Tasks -join ' ') }
    }
    exit 0
}

$found = Get-Requirements
if ($Check) {
    foreach ($name in $found.Keys) { '{0,-8} {1,-11} {2}' -f $(if ($found[$name].ok) { 'ok' } else { 'missing' }), $name, $found[$name].text }
    foreach ($name in 'POWERPNT', 'EXCEL') { if (Get-Process -Name $name -ErrorAction SilentlyContinue) { "note     $name runs. Close it before the run." } }
    $session = Get-SessionInfo
    if (Get-SessionProblem @($session) $RemoteSession) { "note     This session is $($session.session), $($session.dpi) dpi. The step visual-corpus stops here, see -RemoteSession." }
    # What the first steps make themselves is not missing.
    $open = @($steps | Where-Object { @(Get-Lacking $_ $found | Where-Object { 'Build', 'Corpus', 'Decks' -notcontains $_ }).Count })
    ''
    if ($open) { "Would be skipped: $(($open | ForEach-Object { $_.Id }) -join ', ')"; exit 1 }
    'Nothing would be skipped.'
    exit 0
}

if (-not $isWindowsPc) { 'This script runs its steps on Windows only. -List and -Check work everywhere.'; exit 2 }
$chosen = @(Select-Steps $steps $Only $Skip)
$context = [pscustomobject]@{
    Repository = $repository; Results = $Results; Store = $Store; Out = ''; Seconds = $Seconds; RemoteSession = [bool] $RemoteSession
    Decks = (New-StepFolder (Join-Path $Results 'decks')); Pictures = (New-StepFolder (Join-Path $Results 'visual')); Additions = (New-StepFolder $Additions)
    OfficeName = [string] (Get-RegistryValue 'HKCU:\Software\Microsoft\Office\Common\UserInfo' 'UserName')
}
$private = Get-PrivateTexts $repository $Results @($context.OfficeName, [string] (Get-RegistryValue 'HKCU:\Software\Microsoft\Office\Common\UserInfo' 'Company'))

foreach ($step in $chosen) {
    $context.Out = New-StepFolder (Join-Path $Results "steps/$($step.Id)")
    $file = Join-Path $context.Out 'step.json'
    $old = Read-JsonFile $file
    if ($old -and $old.status -eq 'done' -and -not $Again) { "$($step.Id): done before"; continue }
    # A step that ended is done from its start; one that was stopped goes on where it was.
    if ($old -and $old.status -ne 'skipped') { Get-ChildItem -LiteralPath $context.Out -Recurse -Filter results.jsonl | Remove-Item -Force }
    $lacking = @(Get-Lacking $step (Get-Requirements))
    $started = [DateTime]::UtcNow
    if ($lacking) { $outcome = New-Outcome 'skipped' ('missing: ' + (($lacking | ForEach-Object { "$_ ($($found[$_].text))" }) -join '; ')) }
    else {
        "$($step.Id): $($step.Title), about $($step.Minutes) minutes"
        # A step can give back lines of its own; its outcome is the last thing.
        try { $outcome = @(& $step.Run $context)[-1] } catch { $outcome = New-Outcome 'failed' ($_.Exception.Message -replace '\s+', ' ') ([ordered]@{ at = $_.InvocationInfo.PositionMessage }) }
    }
    Write-JsonFile $file ([ordered]@{ step = $step.Id; tasks = @($step.Tasks); status = $outcome.status; note = $outcome.note; minutes = [Math]::Round(([DateTime]::UtcNow - $started).TotalMinutes, 1); data = $outcome.data })
    Protect-Folder $context.Out $private
    "$($step.Id): $($outcome.status), $(Protect-Text ([string] $outcome.note) $private)"
}

Protect-Folder $Additions $private
Write-Summary $steps $Results
''
"Summary: $(Join-Path $Results 'summary.md')"
$states = @($steps | ForEach-Object { Read-JsonFile (Join-Path $Results "steps/$($_.Id)/step.json") } | Where-Object { $_ })
if (@($states | Where-Object { 'failed', 'partly' -contains $_.status }).Count) { exit 1 }
exit 0
