# Runs a command of a workflow step in Windows PowerShell and, when it fails, repeats its error lines as an annotation. What annotate.sh does for bash:
# the logs of GitHub can be read only after signing in, annotations by everybody.
#
#   ./eng/ci/annotate.ps1 { dotnet run --project tools/corpus -c Release -- fetch }
#
# The command is a block, because PowerShell takes "--" out of the arguments of a script. $LASTEXITCODE is the one of the command afterwards.
# The folders of the runner and of its user are left out of the annotation: on a computer of a person they can hold the name of the account.
param([Parameter(Mandatory)][scriptblock]$Command)

# A line on standard error is no reason to stop: Windows PowerShell makes an error record of each when they are redirected.
$ErrorActionPreference = 'Continue'
$global:LASTEXITCODE = 0
$lines = [System.Collections.Generic.List[string]]::new()
& $Command 2>&1 | ForEach-Object { $lines.Add("$_"); "$_" }
$code = $LASTEXITCODE
if ($code -eq 0) { exit 0 }

# A failed test has its message in the lines below it.
$errors = [System.Collections.Generic.List[string]]::new()
$follow = 0
foreach ($line in $lines) {
    if ($line -match '^\s*$' -or $line -match '^(##|::)') { continue }
    if ($line -match '^\s*failed ' -or $line -match '(^|[\s:])error( [A-Z]+[0-9]+)?\s?:' -or $line -match '^Unhandled exception') {
        $errors.Add($line)
        $follow = if ($line -match '^\s*failed ') { 5 } else { 0 }
    }
    elseif ($follow -gt 0) { $errors.Add($line); $follow-- }
}
if ($errors.Count -eq 0) { $errors = @($lines | Where-Object { $_ -notmatch '^\s*$' } | Select-Object -Last 20) }

# An annotation holds about 4,000 characters.
$text = ($errors | Select-Object -Unique -First 40 | ForEach-Object { if ($_.Length -gt 400) { $_.Substring(0, 400) } else { $_ } }) -join "`n"
foreach ($folder in $env:GITHUB_WORKSPACE, $env:RUNNER_TEMP, $env:USERPROFILE) {
    if ($folder) { $text = $text.Replace($folder, '...') }
}
if ($text.Length -gt 3500) { $text = $text.Substring(0, 3500) }
Write-Output "::error title=Exit code ${code}::$($text.Replace('%', '%25').Replace("`r", '%0D').Replace("`n", '%0A'))"
exit $code
