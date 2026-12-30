# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# The PowerPoint wrapper that scripts under corpus/ and eng/interop name: runs one script against a PowerPoint of its own, which gets the Application object as its first argument.
#
#   ./eng/windows/Invoke-PowerPoint.ps1 -ScriptPath corpus/visual/text/New-TextFeatureDeck.ps1 -ArgumentList C:\out [-TimeoutSeconds 600] [-WaitSeconds 40]
#
# It waits up to WaitSeconds while another PowerPoint runs, and touches none but its own. After the time it ends its own PowerPoint. The interop tests of the security formats use
# it when POWERSHARP_POWERPOINT_WRAPPER names this file (tests/PowerSharp.Tests/Security/Interop/PowerPointInterop.cs).
param([Parameter(Mandatory)] [string] $ScriptPath, [string[]] $ArgumentList = @(), [int] $TimeoutSeconds = 600, [int] $WaitSeconds = 40, [switch] $AllowMacros)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Common.ps1')

$end = [DateTime]::UtcNow.AddSeconds($WaitSeconds)
while (Get-Process -Name POWERPNT -ErrorAction SilentlyContinue) {
    if ([DateTime]::UtcNow -gt $end) { 'PowerPoint is in use. Close it and start again.'; exit 3 }
    Start-Sleep -Milliseconds 500
}

$folder = Join-Path ([IO.Path]::GetTempPath()) ('powersharp-' + [Guid]::NewGuid().ToString('N'))
try {
    $job = [ordered]@{ id = 'script'; op = 'script'; script = (Resolve-Path -LiteralPath $ScriptPath).ProviderPath; arguments = @($ArgumentList); macros = [bool] $AllowMacros }
    $result = @(Invoke-OfficeJobs 'PowerPoint' @($job) $folder $TimeoutSeconds)[0]
    if ($result.PSObject.Properties.Name -contains 'output') { $result.output }
    if ($result.outcome -ne 'ok') { "$($result.outcome): $($result.error)"; exit 1 }
}
finally { if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue } }
