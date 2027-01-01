# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Tests everything of eng/windows that needs no Office: the syntax of all scripts, the supervision of the worker, resuming, the choice of steps, privacy and the summary.
# Runs in Windows PowerShell 5.1 and in PowerShell 7, on every system, without other modules:
#
#   powershell -ExecutionPolicy Bypass -File eng/windows/Test-WindowsTasks.ps1
#
# Exit code 1 when a test failed.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Common.ps1')
. (Join-Path $PSScriptRoot 'Steps.ps1')
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$shell = (Get-Process -Id $PID).Path
$work = Join-Path ([IO.Path]::GetTempPath()) ('windows-tasks-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $work
$script:failures = 0
$script:tests = 0

function Assert-Equal($Expected, $Actual, [string] $What) {
    $script:tests++
    if ([string] $Expected -ceq [string] $Actual) { return }
    $script:failures++
    "FAILED $What`n  expected: $Expected`n  actual:   $Actual"
}

try {
    # Syntax, and characters that Windows PowerShell 5.1 would read as ANSI.
    foreach ($file in @(Get-ChildItem -LiteralPath $PSScriptRoot, (Join-Path $repository 'eng/interop') -Recurse -Filter *.ps1)) {
        $tokens = $null; $problems = $null
        $null = [System.Management.Automation.Language.Parser]::ParseFile($file.FullName, [ref] $tokens, [ref] $problems)
        Assert-Equal '' (@($problems | Where-Object { $_ } | ForEach-Object { "$($_.Extent.StartLineNumber): $($_.Message)" }) -join '; ') "syntax of $($file.Name)"
        if ($file.DirectoryName -notlike '*interop') { Assert-Equal $false ([IO.File]::ReadAllText($file.FullName) -match '[^\x00-\x7F]') "$($file.Name) has ASCII characters only" }
    }

    # Every step names tasks of the backlog, requirements that exist, and scripts that exist.
    $steps = @(Get-Steps)
    $backlog = (Get-ChildItem -LiteralPath (Join-Path $repository 'docs/backlog') -Filter 'E*.md' | ForEach-Object { [IO.File]::ReadAllText($_.FullName) }) -join "`n"
    $needs = 'Windows', 'Sdk', 'PowerPoint', 'Excel', 'Store', 'Corpus', 'Build', 'Decks', 'VbaTrust', 'Escrow'
    foreach ($step in $steps) {
        foreach ($task in $step.Tasks) { Assert-Equal $true $backlog.Contains("#### $task ") "$($step.Id): $task is in the backlog" }
        foreach ($need in $step.Needs) { Assert-Equal $true ($needs -contains $need) "$($step.Id): requirement $need" }
        foreach ($match in [regex]::Matches([string] $step.Run, "'((?:eng|corpus|tools)[/\\][\w/\\.-]+\.ps1)'")) { Assert-Equal $true (Test-Path -LiteralPath (Join-Path $repository $match.Groups[1].Value)) "$($step.Id): $($match.Groups[1].Value) exists" }
    }
    Assert-Equal $steps.Count @($steps | ForEach-Object { $_.Id } | Select-Object -Unique).Count 'the names of the steps differ'

    # The decks of the visual tests say how PowerPoint gives their pages.
    foreach ($deck in (Read-JsonFile (Join-Path $repository 'corpus/visual/generated-decks.json')).decks) {
        $kind = Get-Value $deck 'windows' 'slides'
        $lacks = switch ($kind) { 'handout' { 'output', 'order' } 'print' { 'color' } default { @() } }
        Assert-Equal $true ('slides', 'notes', 'pdf', 'handout', 'print', 'none' -contains $kind) "$($deck.name): $kind is known"
        foreach ($name in $lacks) { Assert-Equal $true ((Get-Value $deck $name 0) -gt 0) "$($deck.name): $name" }
        Assert-Equal $true ((Get-Value $deck 'width' 1280) -ge 1280) "$($deck.name): width"
    }

    # The choice of steps.
    $sample = @([pscustomobject]@{ Id = 'a'; Tasks = @('T01.01.01'); Needs = @('X') }, [pscustomobject]@{ Id = 'b'; Tasks = @(); Needs = @() }, [pscustomobject]@{ Id = 'c'; Tasks = @('T01.01.01', 'T02.02.02'); Needs = @('X', 'Y') })
    Assert-Equal 'a b c' (@(Select-Steps $sample @() @() | ForEach-Object { $_.Id }) -join ' ') 'all steps'
    Assert-Equal 'a c' (@(Select-Steps $sample @('T01.01.01') @() | ForEach-Object { $_.Id }) -join ' ') 'steps of a task'
    Assert-Equal 'b c' (@(Select-Steps $sample @() @('a') | ForEach-Object { $_.Id }) -join ' ') 'without a step'
    $message = ''; try { $null = @(Select-Steps $sample @('nothing') @()) } catch { $message = $_.Exception.Message }
    Assert-Equal $true ($message -like "Unknown step*") 'an unknown step is an error'
    Assert-Equal 'Y' (@(Get-Lacking $sample[2] @{ X = [pscustomobject]@{ ok = $true }; Y = [pscustomobject]@{ ok = $false } }) -join ' ') 'what a step lacks'

    # Privacy.
    $pairs = @(@('C:\Users\anna\code', '<repository>'), @('C:\Users\anna', '<home>'), @('anna', '<user>'))
    Assert-Equal '<repository>\x <home> <repository>/y "<home>\\z" <user> Hannah' (Protect-Text 'C:\Users\Anna\code\x C:\Users\anna C:/Users/anna/code/y "C:\\Users\\anna\\z" ANNA Hannah' $pairs) 'names and paths are replaced'
    Assert-Equal '<user> <user>' (Protect-Text 'user User' @(, @('user', '<user>'))) 'a name that is in its placeholder'

    # Files of the corpus.
    $fake = Join-Path $work 'repository'
    $text = Join-Path $work 'content'; Write-TextFile $text 'deck'
    $hash = (Get-FileHash -LiteralPath $text -Algorithm SHA256).Hash.ToLowerInvariant()
    $gone = '0' * 64
    Write-JsonFile (Join-Path $fake 'corpus/manifest/team.json') @{ entries = @(@{ id = 'team/a'; sha256 = $hash; format = 'pptx'; status = 'active'; tags = @(); manualTags = @() }, @{ id = 'team/b'; sha256 = $gone; format = 'pptx'; status = 'active'; tags = @('macros'); manualTags = @() }) }
    Write-JsonFile (Join-Path $fake 'corpus/manifest/hostile.json') @{ entries = @(@{ id = 'hostile/x'; sha256 = ('1' * 64); format = 'pptx'; status = 'active'; tags = @(); manualTags = @() }) }
    $null = New-Item -ItemType Directory -Force -Path (Join-Path $work "store/$($hash.Substring(0, 2))")
    Copy-Item -LiteralPath $text -Destination (Join-Path $work "store/$($hash.Substring(0, 2))/$hash")
    $count = Copy-CorpusFiles $fake (Join-Path $work 'store')
    Assert-Equal '0 1 1 team/b' "$($count.present) $($count.copied) $($count.missing) $($count.missingIds -join ' ')" 'files are copied, and hostile ones are not asked for'
    Assert-Equal 'True False' (@(Get-CorpusFiles $fake | ForEach-Object { Test-IsQuiet $_ }) -join ' ') 'decks that ask something'

    # A PDF file as pictures: a page of 60 by 40 points whose left half is red. The PDF engine of Windows loads in Windows PowerShell 5.1 only.
    if ($PSVersionTable.PSVersion.Major -eq 5) {
        $objects = '<</Type/Catalog/Pages 2 0 R>>', '<</Type/Pages/Kids[3 0 R]/Count 1>>', '<</Type/Page/Parent 2 0 R/MediaBox[0 0 60 40]/Contents 4 0 R/Resources<<>>>>', "<</Length 24>>stream`n1 0 0 rg 0 0 30 40 re f  `nendstream"
        $pdf = "%PDF-1.4`n"; $places = @(); $n = 0
        foreach ($object in $objects) { $n++; $places += $pdf.Length; $pdf += "$n 0 obj$object endobj`n" }
        $start = $pdf.Length
        $pdf += "xref`n0 5`n0000000000 65535 f `n" + (($places | ForEach-Object { '{0:0000000000} 00000 n ' -f $_ }) -join "`n") + "`ntrailer<</Size 5/Root 1 0 R>>`nstartxref`n$start`n%%EOF"
        Write-TextFile (Join-Path $work 'half.pdf') $pdf
        Assert-Equal 1 (Save-PdfPages (Join-Path $work 'half.pdf') (Join-Path $work 'half') 120) 'pages of a PDF file'
        $bitmap = New-Object System.Drawing.Bitmap (Join-Path $work 'half/slide1.png')
        try { Assert-Equal '120 80 ffff0000 ffff0000 ffffffff' "$($bitmap.Width) $($bitmap.Height) $($bitmap.GetPixel(5, 5).Name) $($bitmap.GetPixel(58, 70).Name) $($bitmap.GetPixel(62, 5).Name)" 'the picture of a PDF page' }
        finally { $bitmap.Dispose() }
        # A slide twice as wide as high in the middle of that page: 60 by 30 points.
        $null = Save-PdfPages (Join-Path $work 'half.pdf') (Join-Path $work 'slide') 120 2
        $bitmap = New-Object System.Drawing.Bitmap (Join-Path $work 'slide/slide1.png')
        try { Assert-Equal '120 60 ffff0000 ffffffff' "$($bitmap.Width) $($bitmap.Height) $($bitmap.GetPixel(58, 58).Name) $($bitmap.GetPixel(62, 2).Name)" 'the slide of a printed page' }
        finally { $bitmap.Dispose() }
    }

    # The supervision: a job that hangs, one that ends the worker and one that fails do not stop the others.
    $jobs = @([ordered]@{ id = 'one'; op = 'echo'; text = 'hello' }, [ordered]@{ id = 'hang'; op = 'sleep'; time = 60; seconds = 3 }, [ordered]@{ id = 'bad'; op = 'fail' }, [ordered]@{ id = 'crash'; op = 'exit' }, [ordered]@{ id = 'last'; op = 'echo'; text = 'end' })
    $results = @(Invoke-OfficeJobs 'None' $jobs (Join-Path $work 'jobs') 30 $shell)
    Assert-Equal 'one=ok hang=timeout bad=failed crash=crashed last=ok' (@($results | ForEach-Object { "$($_.id)=$($_.outcome)" }) -join ' ') 'outcomes of the jobs'
    Assert-Equal 'hello' ($results[0].output -join '') 'output of a job'
    # A second call does nothing again, also with an incomplete last line, and does what is new.
    [IO.File]::AppendAllText((Join-Path $work 'jobs/results.jsonl'), '{"id":"new","outc')
    [IO.File]::AppendAllText((Join-Path $work 'jobs/results.jsonl'), "`n")
    $results = @(Invoke-OfficeJobs 'None' ($jobs + [ordered]@{ id = 'new'; op = 'echo'; text = 'x' }) (Join-Path $work 'jobs') 30 $shell)
    Assert-Equal '6 1' "$($results.Count) $(@($results | Where-Object { $_.id -eq 'one' }).Count)" 'a stopped run goes on'
    $script = Join-Path $work 'strict.ps1'; Write-TextFile $script 'param($app, $a, $b) $table = @{}; "$a-$b-$($table.missing)"'
    $results = @(Invoke-OfficeJobs 'None' @([ordered]@{ id = 's'; op = 'script'; script = $script; arguments = @('x y', 'z') }) (Join-Path $work 'script') 30 $shell)
    Assert-Equal 'ok x y-z-' "$($results[0].outcome) $($results[0].output)" 'a script gets its arguments'

    # The session: what this one is, when its pictures of equations are refused, and what the pictures say about it.
    $session = Get-SessionInfo
    Assert-Equal $true ($(if ($env:OS -eq 'Windows_NT') { 'console', 'remote', 'disconnected' } else { 'none' }) -contains $session.session) "the kind of the session: $($session.session)"
    Assert-Equal $true ($env:OS -ne 'Windows_NT' -or $session.dpi -ge 96) "the dots an inch of the session: $($session.dpi)"
    if (Get-Command qwinsta.exe -ErrorAction SilentlyContinue) {
        $state = @(qwinsta.exe | Where-Object { $_ -match '^>' })   # the line of this session; the words in it are in the language of Windows
        Assert-Equal ($session.session -eq 'console') ($state[0] -match '^>console\s') 'qwinsta names the same session'
    }
    $console = [pscustomobject]@{ id = 'a/1'; outcome = 'ok'; session = 'console'; dpi = 96; version = '16.0'; build = '1' }
    $remote = [pscustomobject]@{ id = 'a/2'; outcome = 'ok'; session = 'remote'; dpi = 192; version = '16.0'; build = '1' }
    $failed = [pscustomobject]@{ id = 'a/3'; outcome = 'timeout' }
    Assert-Equal '' (Get-SessionProblem @($console, $failed) $false) 'equations at the screen of the PC'
    Assert-Equal $true ((Get-SessionProblem @($console, $remote) $false) -like '*This session: remote, 192 dpi.*-RemoteSession.') 'equations in a remote session are refused'
    Assert-Equal $true ((Get-SessionProblem @([pscustomobject]@{ session = 'disconnected'; dpi = 96 }) $false) -like '*disconnected, 96 dpi*') 'and in a disconnected one'
    Assert-Equal '' (Get-SessionProblem @($remote) $true) 'the switch allows them'
    Assert-Equal 'PowerPoint 16.0 build 1|console, 96 dpi; remote, 192 dpi' "$((New-MadeWith @($failed, $console, $console, $remote)).program)|$((New-MadeWith @($failed, $console, $console, $remote)).sessions -join '; ')" 'made-with.json names the sessions'
    Assert-Equal '' (New-MadeWith @($failed)) 'no picture, no made-with.json'
    $visual = $steps | Where-Object { $_.Id -eq 'visual-corpus' }
    function Get-SessionInfo { $remote }
    $outcome = @(& $visual.Run ([pscustomobject]@{ RemoteSession = $false }))[-1]
    Assert-Equal $true ($outcome.status -eq 'failed' -and $outcome.note -like '*remote, 192 dpi*') 'the step with the equations stops before it starts PowerPoint'

    # Only the recorded process is stopped.

    $other = Start-Process -FilePath $shell -ArgumentList '-NoProfile -Command "Start-Sleep 60"' -PassThru
    try {
        Assert-Equal $false (Stop-OwnProcess $other.Id '2000-01-01T00:00:00.0000000Z') 'a process with another start is left alone'
        Assert-Equal $false $other.HasExited 'it still runs'
        Assert-Equal $true (Stop-OwnProcess $other.Id (Get-StartText $other)) 'the recorded process is stopped'
        Assert-Equal $true $other.WaitForExit(10000) 'it ended'
    }
    finally { if (-not $other.HasExited) { $other.Kill() } }

    # The archives have the names of their files with slashes, also those that Windows PowerShell 5.1 writes.
    $null = New-Item -ItemType Directory -Path (Join-Path $work 'packed/b')
    foreach ($name in 'packed/b/slide1.png', 'packed/a.json') { [IO.File]::WriteAllText((Join-Path $work $name), $name) }
    New-ZipFile (Join-Path $work 'packed') (Join-Path $work 'packed.zip')
    $zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $work 'packed.zip'))
    try { Assert-Equal 'a.json|b/slide1.png' (@($zip.Entries | ForEach-Object { $_.FullName }) -join '|') 'the names in an archive' } finally { $zip.Dispose() }

    # Programs, outcomes and the summary.
    $code = Invoke-Program $shell @('-NoProfile', '-Command', 'Write-Output $env:PS_PROBE; exit 4') (Join-Path $work 'program.txt') 60 @{ PS_PROBE = 'seen' }
    Assert-Equal '4 seen' "$code $([IO.File]::ReadAllText((Join-Path $work 'program.txt')).Trim())" 'exit code, output and environment of a program'
    Assert-Equal '' ([string] $env:PS_PROBE) 'the environment is as before'
    Assert-Equal '-1' (Invoke-Program $shell @('-NoProfile', '-Command', 'Start-Sleep 60') (Join-Path $work 'slow.txt') 2) 'a program that hangs is ended'
    $open = New-Object IO.FileStream((Join-Path $work 'open.txt'), [IO.FileMode]::Create, [IO.FileAccess]::Write, [IO.FileShare]::ReadWrite)
    try {
        $open.Write([Text.Encoding]::ASCII.GetBytes("total: 5`nfailed: 1"), 0, 18); $open.Flush()
        Assert-Equal 'total: 5|failed: 1' (@(Read-LogLines $open.Name) -join '|') 'a log that a program still has open'
    }
    finally { $open.Dispose() }
    $outcome = Get-StepOutcome @([pscustomobject]@{ id = 'a'; outcome = 'ok' }, [pscustomobject]@{ id = 'b'; outcome = 'refused'; error = 'x' }) 'files'
    Assert-Equal 'partly 1 of 2 files' "$($outcome.status) $($outcome.note)" 'a step with one bad file'
    $out = Join-Path $work 'results'
    Write-JsonFile (Join-Path $out 'steps/a/step.json') @{ status = 'done'; note = 'x | y'; data = @{ n = 1 } }
    Write-Summary $sample $out
    Assert-Equal 'a=done c=not run' (@((Read-JsonFile (Join-Path $out 'tasks/T01.01.01.json')).steps | ForEach-Object { "$($_.step)=$($_.status)" }) -join ' ') 'the log of a task'
    Assert-Equal $true ([IO.File]::ReadAllText((Join-Path $out 'summary.md')).Contains('| a | done | x / y | T01.01.01 |')) 'the summary'
}
finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
"$($script:tests) checks, $($script:failures) failed"
if ($script:failures) { exit 1 }
