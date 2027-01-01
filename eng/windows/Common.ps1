# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Functions of eng/windows that need no Office: files, privacy, the log of results and the supervision of the worker. Test-WindowsTasks.ps1 tests them.
# Everything here runs in Windows PowerShell 5.1 and in PowerShell 7. The files have ASCII characters only, because 5.1 reads a file without a mark as ANSI.

function Write-TextFile([string] $Path, [string] $Text) {
    $folder = Split-Path -Parent $Path
    if ($folder -and -not (Test-Path -LiteralPath $folder)) { $null = New-Item -ItemType Directory -Force -Path $folder }
    [IO.File]::WriteAllText($Path, $Text.Replace("`r`n", "`n"), (New-Object System.Text.UTF8Encoding $false))
}

function Write-JsonFile([string] $Path, $Value) {
    Write-TextFile $Path ((ConvertTo-Json -InputObject $Value -Depth 12) + "`n")
}

function Read-JsonFile([string] $Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    ConvertFrom-Json ([IO.File]::ReadAllText($Path))
}

# The objects of a file with one JSON object a line. A last line that was cut off when the computer stopped is left out.
function Read-JsonLines([string] $Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return }
    foreach ($line in [IO.File]::ReadAllLines($Path)) {
        if (-not $line.Trim()) { continue }
        try { ConvertFrom-Json $line } catch { Write-Verbose 'A line of the log is incomplete.' }
    }
}

function Add-JsonLine([string] $Path, $Value) {
    [IO.File]::AppendAllText($Path, (ConvertTo-Json -InputObject $Value -Depth 8 -Compress) + "`n", (New-Object System.Text.UTF8Encoding $false))
}

# Pairs of text and placeholder: what must not come into a result. The longest comes first, so that a folder is replaced before the name inside it.
function Get-PrivateTexts([string] $Repository, [string] $Results, [string[]] $Names = @()) {
    $pairs = @()
    foreach ($entry in @(@($Results, '<results>'), @($Repository, '<repository>'), @($env:USERPROFILE, '<home>'), @($env:TEMP, '<temp>'), @($env:COMPUTERNAME, '<computer>'), @($env:USERNAME, '<user>'))) {
        if ($entry[0] -and $entry[0].Length -ge 3) { $pairs += , $entry }
    }
    foreach ($name in $Names) { if ($name -and $name.Length -ge 3) { $pairs += , @($name, '<user>') } }
    , @($pairs | Sort-Object { - $_[0].Length })
}

function Protect-Text([string] $Text, $Pairs) {
    foreach ($pair in $Pairs) {
        foreach ($form in @(@($pair[0], $pair[0].Replace('\', '\\'), $pair[0].Replace('\', '/')) | Select-Object -Unique)) {
            $pattern = [regex]::Escape($form)
            # A name is replaced as a whole word only, and never inside a placeholder.
            if ($form -notmatch '[\\/]') { $pattern = '(?<![\w<])' + $pattern + '(?![\w>])' }
            $Text = [regex]::Replace($Text, $pattern, $pair[1], 'IgnoreCase')
        }
    }
    $Text
}

function Protect-Folder([string] $Folder, $Pairs) {
    foreach ($file in Get-ChildItem -LiteralPath $Folder -Recurse -File | Where-Object { '.json', '.jsonl', '.md', '.txt', '.tsv', '.log' -contains $_.Extension }) {
        # A program that was ended lets go of its log a moment later.
        for ($i = 0; ; $i++) { try { $old = [IO.File]::ReadAllText($file.FullName); break } catch { if ($i -ge 20) { throw }; Start-Sleep -Milliseconds 500 } }
        $new = Protect-Text $old $Pairs
        if ($new -cne $old) { Write-TextFile $file.FullName $new }
    }
}

# The files of the corpus manifests that were copied to the cache. Hostile and damaged files never are (FR-TST-500).
function Get-CorpusFiles([string] $Repository) {
    foreach ($manifest in Get-ChildItem -LiteralPath (Join-Path $Repository 'corpus/manifest') -Filter *.json | Sort-Object Name) {
        if ('hostile.json', 'malformed.json' -contains $manifest.Name) { continue }
        foreach ($entry in (Read-JsonFile $manifest.FullName).entries) {
            if ($entry.status -ne 'active') { continue }
            $asks = $false
            if (($entry.PSObject.Properties.Name -contains 'expectations') -and $entry.expectations -and ($entry.expectations.PSObject.Properties.Name -contains 'opensWithoutRepair')) { $asks = $entry.expectations.opensWithoutRepair -eq $false }
            $tags = @($entry.tags) + @($entry.manualTags | Where-Object { $_ })
            [pscustomobject]@{
                Id = $entry.id; Name = ($entry.id -replace '^.*/', ''); Format = $entry.format; Sha256 = $entry.sha256; Tags = $tags; NeedsRepair = $asks
                Path = Join-Path $Repository ('corpus/.cache/' + $entry.sha256.Substring(0, 2) + '/' + $entry.sha256)
            }
        }
    }
}

# Copies the files of the manifests from the store to the cache and checks each hash. Gives the numbers of files that are there, were copied, are missing and are damaged.
function Copy-CorpusFiles([string] $Repository, [string] $Store) {
    $count = [ordered]@{ present = 0; copied = 0; missing = 0; damaged = 0; missingIds = @() }
    foreach ($file in Get-CorpusFiles $Repository) {
        if (Test-Path -LiteralPath $file.Path) { $count.present++; continue }
        $source = Join-Path $Store ($file.Sha256.Substring(0, 2) + '/' + $file.Sha256)
        if (-not (Test-Path -LiteralPath $source)) { $count.missing++; $count.missingIds += $file.Id; continue }
        if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant() -ne $file.Sha256) { $count.damaged++; continue }
        $null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $file.Path)
        Copy-Item -LiteralPath $source -Destination $file.Path
        $count.copied++
    }
    [pscustomobject] $count
}

# Tells whether a file is of the corpora that Old-Formats.ps1 makes, whose conversions and pictures it makes too.
function Test-IsOldFormat($File) {
    [bool] @($File.Tags | Where-Object { 'feature:ppt-corpus', 'feature:odf-corpus' -contains $_ }).Count
}

# Whether an Office question or a hang must not wait: decks with these tags ask something when they open.
function Test-IsQuiet($File) {
    if ($File.NeedsRepair) { return $false }
    foreach ($tag in $File.Tags) { if ($tag -match 'encrypt|password|macro|activex|linked|hostile|malformed') { return $false } }
    $File.Name -notmatch 'activex|password|encrypt|linked|cd-audio|macro'
}

# Stops a process only when it is the one that was recorded: the number of a process is used again after its end.
function Stop-OwnProcess([int] $Id, [string] $StartedAt) {
    if ($Id -le 0) { return $false }
    $process = Get-Process -Id $Id -ErrorAction SilentlyContinue
    if (-not $process) { return $false }
    try { $started = $process.StartTime.ToUniversalTime().ToString('o') } catch { return $false }
    if ($started -ne $StartedAt) { return $false }
    Stop-Process -Id $Id -Force -ErrorAction SilentlyContinue
    $true
}

# Windows starts a PowerPoint again that ended with an error: without a file on its command line and seconds later. It would keep the next one from starting. One that a person has open is older than the job.
function Stop-RestartedPowerPoint([DateTime] $Since) {
    if ($env:OS -ne 'Windows_NT') { return }
    $crash = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Id = 1000; StartTime = $Since.ToLocalTime() } -ErrorAction SilentlyContinue | Where-Object { $_.Message -match 'POWERPNT\.EXE' })
    if ($crash.Count -eq 0) { return }
    $crashed = ($crash | Sort-Object TimeCreated | Select-Object -Last 1).TimeCreated
    for ($i = 0; $i -lt 20; $i++) {
        foreach ($process in @(Get-Process -Name POWERPNT -ErrorAction SilentlyContinue)) {
            $line = [string] (Get-CimInstance Win32_Process -Filter "ProcessId = $($process.Id)" -ErrorAction SilentlyContinue).CommandLine
            if ($process.StartTime -ge $crashed.AddSeconds(-5) -and $process.StartTime -le $crashed.AddSeconds(30) -and $line -match 'POWERPNT\.EXE"?\s*$') { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue; return }
        }
        Start-Sleep -Milliseconds 500
    }
}

# The session of this process: console (the screen of the PC), remote (Remote Desktop) or disconnected (nobody is there, after
# a Remote Desktop connection ended or while another person uses the screen), and the dots an inch of its main display. PowerPoint sizes the
# delimiters of equations by it (docs/research/math/equation-deck.md).
function Get-SessionInfo {
    if ($env:OS -ne 'Windows_NT') { return [pscustomobject]@{ session = 'none'; dpi = 0 } }
    if (-not ('PowerSharpKit.Session' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace PowerSharpKit
{
    public static class Session
    {
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("kernel32.dll")] static extern uint WTSGetActiveConsoleSessionId();
        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode)] static extern bool WTSQuerySessionInformation(IntPtr server, int session, int what, out IntPtr text, out int bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr text);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(long point, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

        // A session that was remote still says so after its connection ended, so the state of the connection comes first.
        public static string Kind()
        {
            IntPtr state; int bytes;
            if (WTSQuerySessionInformation(IntPtr.Zero, -1, 8, out state, out bytes))   // WTSConnectState of this session
            {
                try { if (bytes >= 4 && Marshal.ReadInt32(state) == 4) { return "disconnected"; } }   // WTSDisconnected
                finally { WTSFreeMemory(state); }
            }

            if (GetSystemMetrics(0x1000) != 0) { return "remote"; }   // SM_REMOTESESSION
            return WTSGetActiveConsoleSessionId() == (uint)Process.GetCurrentProcess().SessionId ? "console" : "disconnected";
        }

        // A process that does not know about scaled displays is told 96, so the thread says for a moment that it does.
        public static int Dpi()
        {
            IntPtr old = SetThreadDpiAwarenessContext(new IntPtr(-4));
            try { uint x, y; return GetDpiForMonitor(MonitorFromPoint(0, 1), 0, out x, out y) == 0 ? (int)x : 0; }
            finally { if (old != IntPtr.Zero) { SetThreadDpiAwarenessContext(old); } }
        }
    }
}
'@
    }
    [pscustomobject]@{ session = [PowerSharpKit.Session]::Kind(); dpi = [PowerSharpKit.Session]::Dpi() }
}

# Why pictures of equations must not be made in these sessions, or nothing. Each has session and dpi, as Get-SessionInfo gives them; a result of the worker has them too.
function Get-SessionProblem([object[]] $Sessions, [bool] $AllowRemote) {
    if ($AllowRemote) { return }
    $other = @($Sessions | Where-Object { $_ -and ($_.PSObject.Properties.Name -contains 'session') -and $_.session -ne 'console' } | ForEach-Object { "$($_.session), $($_.dpi) dpi" } | Select-Object -Unique)
    if ($other) { "PowerPoint has drawn some brackets of equations larger in remote sessions than at the screen of the PC, and the references are those of the screen. This session: $($other -join '; '). Sign in at the PC and run the step again, or ask for it with -RemoteSession." }
}

# What made-with.json says about a folder of pictures: the program, the system, the session or sessions in which they were drawn, and the day.
function New-MadeWith([object[]] $Results) {
    $first = $Results | Where-Object { $_.PSObject.Properties.Name -contains 'build' } | Select-Object -First 1
    if (-not $first) { return }
    $drawn = @($Results | Where-Object { $_.PSObject.Properties.Name -contains 'session' })
    [ordered]@{
        program = "PowerPoint $($first.version) build $($first.build)"; system = [Environment]::OSVersion.VersionString
        sessions = @($drawn | ForEach-Object { "$($_.session), $($_.dpi) dpi" } | Select-Object -Unique)
        date = (Get-Date).ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
    }
}

function Get-StartText(
$Process) { $Process.StartTime.ToUniversalTime().ToString('o') }

# A date from JSON: PowerShell 7 makes a DateTime of it and 5.1 leaves the text.
function ConvertTo-StartText($Value) {
    if ($Value -is [DateTime]) { return $Value.ToUniversalTime().ToString('o') }
    [string] $Value
}

# Runs jobs in Office-Worker.ps1, one after another in one program, and gives their results. A job is an ordered table with id and op; see the worker.
# A job that takes longer than its time is ended with the worker and the program that the worker started, gets the outcome "timeout", and the others go on in a new worker.
# Results of an earlier call with the same folder count, so that a run that was stopped goes on.
function Invoke-OfficeJobs([string] $Program, [object[]] $Jobs, [string] $Folder, [int] $Seconds = 120, [string] $PowerShell = '') {
    if (-not $Jobs -or $Jobs.Count -eq 0) { return }
    $null = New-Item -ItemType Directory -Force -Path $Folder
    $jobsFile = Join-Path $Folder 'jobs.json'
    $log = Join-Path $Folder 'results.jsonl'
    $state = Join-Path $Folder 'state.json'
    if (-not $PowerShell) { $PowerShell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe' }
    $worker = Join-Path $PSScriptRoot 'Office-Worker.ps1'
    Write-JsonFile $jobsFile @($Jobs)
    $failedStarts = 0
    while ($true) {
        $done = @{}
        foreach ($result in Read-JsonLines $log) { $done[[string] $result.id] = $true }
        $open = @($Jobs | Where-Object { -not $done.ContainsKey([string] $_.id) })
        if ($open.Count -eq 0) { break }
        if (Test-Path -LiteralPath $state) { Remove-Item -LiteralPath $state -Force }
        $before = $done.Count
        $arguments = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "{0}" -Program {1} -Folder "{2}"' -f $worker, $Program, $Folder
        $start = @{ FilePath = $PowerShell; ArgumentList = $arguments; PassThru = $true; RedirectStandardError = (Join-Path $Folder 'worker-errors.txt'); RedirectStandardOutput = (Join-Path $Folder 'worker-output.txt') }
        if ($env:OS -eq 'Windows_NT') { $start.WindowStyle = 'Hidden' }
        $process = Start-Process @start
        $null = $process.Handle
        $current = $null
        $since = [DateTime]::UtcNow
        $timedOut = $false
        while (-not $process.HasExited) {
            Start-Sleep -Milliseconds 250
            $now = $null
            try { $now = Read-JsonFile $state } catch { continue }
            $id = if ($now) { [string] $now.id } else { '' }
            if ($id -ne [string] $current) { $current = $id; $since = [DateTime]::UtcNow }
            $limit = $Seconds
            if ($now -and $now.seconds -gt 0) { $limit = [int] $now.seconds }
            if (([DateTime]::UtcNow - $since).TotalSeconds -gt $limit) { $timedOut = $true; break }
        }
        $last = $null
        try { $last = Read-JsonFile $state } catch { }
        if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue; $null = $process.WaitForExit(10000) }
        if ($last -and $last.programId) { $null = Stop-OwnProcess ([int] $last.programId) (ConvertTo-StartText $last.programStart) }
        if ($Program -eq 'PowerPoint') { Stop-RestartedPowerPoint $since }
        $after = @{}
        foreach ($result in Read-JsonLines $log) { $after[[string] $result.id] = $true }
        if ($last -and $last.id -and -not $after.ContainsKey([string] $last.id)) {
            $outcome = if ($timedOut) { 'timeout' } else { 'crashed' }
            Add-JsonLine $log ([ordered]@{ id = $last.id; outcome = $outcome; error = 'The program did not answer in time or ended. A question may have been on its screen.' })
            $failedStarts = 0
        }
        elseif ($after.Count -eq $before) {
            $failedStarts++
            if ($failedStarts -ge 2) {
                $message = ''
                foreach ($name in 'worker-output.txt', 'worker-errors.txt') { $path = Join-Path $Folder $name; if (Test-Path -LiteralPath $path) { try { $message += [IO.File]::ReadAllText($path).Trim() + ' ' } catch { } } }
                throw "$Program did not start. $($message.Trim())"
            }
        }
        else { $failedStarts = 0 }
    }
    $wanted = @{}
    foreach ($job in $Jobs) { $wanted[[string] $job.id] = $true }
    Read-JsonLines $log | Where-Object { $wanted.ContainsKey([string] $_.id) }
}

# Writes a value into a cell of Excel. Windows PowerShell keeps the type of the first value that a line assigns to a COM property, and then refuses a number where a text was ("Unable to cast object of type
# System.Int32 to type System.String"), so the property is set by its name.
# Some layouts, such as the timelines with bullets, give each new node an empty one below it.
function Remove-EmptyNode($SmartArt) {
    for ($i = $SmartArt.AllNodes.Count; $i -gt 1; $i--) {
        $node = $SmartArt.AllNodes.Item($i)
        if ($node.TextFrame2.TextRange.Text -eq '') { $node.Delete() }
    }
}

# Gives a SmartArt graphic the nodes of an outline: '1 Root', '2 Child', '3 Grandchild', '2 Other child', each with its level. Hierarchies add a node below (5) or after (2) another one. Layouts of lists
# refuse 5; there each node is added at the end and demoted, which hierarchies refuse. The object of a node is of no use after it was demoted, so it is asked for again.
function Set-SmartArtOutline($SmartArt, [string[]] $Outline) {
    for ($i = $SmartArt.AllNodes.Count; $i -gt 1; $i--) { $SmartArt.AllNodes.Item($i).Delete() }
    if ($SmartArt.AllNodes.Count -eq 0) { $null = $SmartArt.AllNodes.Add() }
    $last = @{ 1 = $SmartArt.AllNodes.Item(1) }
    $last[1].TextFrame2.TextRange.Text = $Outline[0].Substring(2)
    $isList = $false
    foreach ($line in $Outline | Select-Object -Skip 1) {
        $level = [int] $line.Substring(0, 1)
        $node = $null
        if (-not $isList) {
            if ($level -eq 1) { $node = $last[1].AddNode(2) }
            else { try { $node = $last[$level - 1].AddNode(5) } catch { $isList = $true } }
        }
        if ($isList) {
            $node = $SmartArt.AllNodes.Add()
            $node.TextFrame2.TextRange.Text = $line.Substring(2)
            Remove-EmptyNode $SmartArt
            for ($i = $SmartArt.AllNodes.Item($SmartArt.AllNodes.Count).Level; $i -lt $level; $i++) { $SmartArt.AllNodes.Item($SmartArt.AllNodes.Count).Demote() }
        }
        else { $node.TextFrame2.TextRange.Text = $line.Substring(2); Remove-EmptyNode $SmartArt }
        $last[$level] = $node
    }
    $is = @(foreach ($node in $SmartArt.AllNodes) { "$($node.Level) $($node.TextFrame2.TextRange.Text)" }) -join ', '
    if ($is -ne ($Outline -join ', ')) { throw "The nodes are $is" }
}
function Set-ComValue($Object, [string] $Name, $Value) { $null = [__ComObject].InvokeMember($Name, [Reflection.BindingFlags]::SetProperty, $null, $Object, @(, $Value)) }
function Set-CellValue($Cell, $Value) { Set-ComValue $Cell 'Value2' $Value }

# Closes the workbook that PowerPoint opened in Excel for a chart. Excel ends with its last workbook, with an access violation when nobody holds the program any more, and sometimes PowerPoint ends with it
# (16.0 build 20729: 4 of 4 times, and never when the program is held for a second).
function Close-ChartBook($Chart) {
    $book = $Chart.ChartData.Workbook
    $excel = $book.Application
    try { $book.RemovePersonalInformation = $true } catch { }   # the workbook names the account as its author otherwise
    $book.Close()
    $book = $null
    Start-Sleep -Seconds 1
    $excel = $null
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
}

# The number of results with each outcome.
function Get-Outcomes([object[]] $Results) {
    $count = [ordered]@{}
    foreach ($group in $Results | Group-Object outcome | Sort-Object Name) { $count[$group.Name] = $group.Count }
    $count
}

# Runs a program, writes everything it says to a log and gives the exit code. After the time the program and those that it started are ended.
# The lines of a log that a program which was left running, such as a build server, may still hold open for writing.
function Read-LogLines([string] $Path) {
    $stream = New-Object IO.FileStream($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]'ReadWrite, Delete')
    $reader = New-Object IO.StreamReader($stream)
    try { @($reader.ReadToEnd() -split '\r?\n') } finally { $reader.Dispose() }
}

function Invoke-Program([string] $File, [string[]] $Arguments, [string] $Log, [int] $Seconds = 3600, [hashtable] $Environment = @{}) {
    $old = @{}
    foreach ($name in $Environment.Keys) { $old[$name] = [Environment]::GetEnvironmentVariable($name); [Environment]::SetEnvironmentVariable($name, [string] $Environment[$name]) }
    try {
        $quoted = @($Arguments | ForEach-Object { if ($_ -match '[\s|&<>()]') { '"' + $_ + '"' } else { $_ } }) -join ' '
        $process = Start-Process -FilePath $File -ArgumentList $quoted -PassThru -NoNewWindow -RedirectStandardOutput $Log -RedirectStandardError "$Log.errors.txt"
        $null = $process.Handle
        if (-not $process.WaitForExit($Seconds * 1000)) {
            if ($env:OS -eq 'Windows_NT') { & taskkill.exe /PID $process.Id /T /F 2>&1 | Out-Null } else { Stop-Process -Id $process.Id -Force }
            return -1
        }
        $process.WaitForExit()
        return $process.ExitCode
    }
    finally { foreach ($name in $old.Keys) { [Environment]::SetEnvironmentVariable($name, $old[$name]) } }
}

# Writes a PDF file of a deck: slides, notes pages or handouts.
# The printer of Windows writes the name of the account as the author. Spaces take its place, so that nothing in the file moves.
function Clear-PdfAuthor([string] $Path) {
    $latin = [Text.Encoding]::GetEncoding(28591)   # a byte for each character
    $text = $latin.GetString([IO.File]::ReadAllBytes($Path))
    $clear = [regex]::Replace($text, '(?s)/Author\s*\((?:\\.|[^\\)])*\)', { param($m) '/Author ()'.PadRight($m.Value.Length) })
    if ($clear -ne $text) { [IO.File]::WriteAllBytes($Path, $latin.GetBytes($clear)) }
}

function Export-DeckPdf($Deck, [string] $Path, [int] $Handout, [int] $Order) {
    # Path, PDF, for print, no frame, the order of a handout (1: down, 2: across), what is printed, no hidden slides, the range, all, no name of a show, no document properties: they name the account.
    # A deck with fonts that may not be edited is read-only and takes no range. SaveCopyAs writes its slides, and only those.
    try { $range = $Deck.PrintOptions.Ranges.Add(1, $Deck.Slides.Count) }   # the call fails without a range, although it prints all
    catch {
        if ($Handout -ne 1) { throw }
        $Deck.SaveCopyAs($Path, 32)
        Clear-PdfAuthor $Path
        return
    }
    $Deck.ExportAsFixedFormat($Path, 2, 2, 0, $Order, $Handout, 0, $range, 1, '', $false, $true, $true, $true, $false)
}

# The pages of a deck as pictures, by way of a PDF file. The number of pages has to be that of the slides.
function Export-PdfPages($Deck, $Job) {
    $null = New-Item -ItemType Directory -Force -Path $Job.out
    $pdf = Join-Path $Job.out 'pages.pdf'
    Export-DeckPdf $Deck $pdf ([int] $Job.handout) 2
    $pages = Save-PdfPages $pdf $Job.out ([int] $Job.width)
    if ($pages -ne $Deck.Slides.Count) { throw "The PDF file has $pages pages for $($Deck.Slides.Count) slides." }
    $pages
}

# Draws the pages of a PDF file as slide<n>.png in a folder, with the PDF engine of Windows (Windows.Data.Pdf), so that no other program is needed. A page is drawn four times as large
# or larger (Windows multiplies the size by the scale of the display: 8 times at 200 %), and its pixels are averaged, because a line that is drawn at the final size can be moved to whole
# pixels. Windows PowerShell 5.1 only: PowerShell 7 cannot load the types. Gives the number of pages. With a ratio (width by height of a slide) the picture is that of the slide in the
# middle of a printed page, which is as large as the page lets it be.
function Save-PdfPages([string] $Pdf, [string] $Folder, [int] $Width, [double] $Ratio = 0) {
    Add-Type -AssemblyName System.Drawing, System.Runtime.WindowsRuntime
    if (-not ('PowerSharp.Averaging' -as [type])) {
        Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
namespace PowerSharp {
    using System.Drawing;
    using System.Drawing.Imaging;
    using System.IO;
    using System.Runtime.InteropServices;
    public static class Averaging {
        public static void Save(Stream picture, string path, int width, int height) {
            int times;
            byte[] large;
            using (Bitmap source = new Bitmap(picture)) {
                times = source.Width / width;
                if (times < 4 || source.Width != width * times || source.Height != height * times) throw new InvalidDataException("The page has " + source.Width + " by " + source.Height + " pixels.");
                large = new byte[width * times * 3 * height * times];
                BitmapData data = source.LockBits(new Rectangle(0, 0, source.Width, source.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                for (int y = 0; y < source.Height; y++) Marshal.Copy(new System.IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), large, y * width * times * 3, width * times * 3);
                source.UnlockBits(data);
            }
            using (Bitmap small = new Bitmap(width, height, PixelFormat.Format24bppRgb)) {
                BitmapData data = small.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
                byte[] row = new byte[width * 3];
                for (int y = 0; y < height; y++) {
                    for (int x = 0; x < row.Length; x++) {
                        int sum = times * times / 2;
                        for (int j = 0; j < times; j++) for (int i = 0; i < times; i++) sum += large[((y * times + j) * width * times + x / 3 * times + i) * 3 + x % 3];
                        row[x] = (byte)(sum / (times * times));
                    }
                    Marshal.Copy(row, 0, new System.IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), row.Length);
                }
                small.UnlockBits(data);
                small.Save(path, ImageFormat.Png);
            }
        }
    }
}
'@
    }
    $null = [Windows.Storage.StorageFile, Windows.Storage, ContentType = WindowsRuntime]
    $null = [Windows.Data.Pdf.PdfDocument, Windows.Data.Pdf, ContentType = WindowsRuntime]
    $null = [Windows.Storage.Streams.InMemoryRandomAccessStream, Windows.Storage.Streams, ContentType = WindowsRuntime]
    # The calls of the Windows Runtime come back at once; a task waits for them.
    $methods = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 }
    $ofResult = $methods | Where-Object { $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' }
    $ofAction = $methods | Where-Object { $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction' }
    $file = $ofResult.MakeGenericMethod([Windows.Storage.StorageFile]).Invoke($null, @([Windows.Storage.StorageFile]::GetFileFromPathAsync((Resolve-Path -LiteralPath $Pdf).ProviderPath))).GetAwaiter().GetResult()
    $document = $ofResult.MakeGenericMethod([Windows.Data.Pdf.PdfDocument]).Invoke($null, @([Windows.Data.Pdf.PdfDocument]::LoadFromFileAsync($file))).GetAwaiter().GetResult()
    $null = New-Item -ItemType Directory -Force -Path $Folder
    for ($i = 0; $i -lt $document.PageCount; $i++) {
        $page = $document.GetPage($i)
        $stream = New-Object Windows.Storage.Streams.InMemoryRandomAccessStream
        try {
            $wide = $page.Size.Width
            $high = $page.Size.Height
            $options = New-Object Windows.Data.Pdf.PdfPageRenderOptions
            if ($Ratio -gt 0) {
                $wide = [Math]::Min($page.Size.Width, $page.Size.Height * $Ratio)
                $high = $wide / $Ratio
                $options.SourceRect = New-Object Windows.Foundation.Rect (($page.Size.Width - $wide) / 2), (($page.Size.Height - $high) / 2), $wide, $high
            }
            $height = [int] [Math]::Round($Width * $high / $wide, [MidpointRounding]::AwayFromZero)
            $options.DestinationWidth = 4 * $Width
            $options.DestinationHeight = 4 * $height
            $null = $ofAction.Invoke($null, @($page.RenderToStreamAsync($stream, $options))).GetAwaiter().GetResult()
            [PowerSharp.Averaging]::Save([System.IO.WindowsRuntimeStreamExtensions]::AsStream($stream), (Join-Path $Folder "slide$($i + 1).png"), $Width, $height)
        }
        finally { $stream.Dispose(); $page.Dispose() }
    }
    [int] $document.PageCount
}

function Initialize-PictureTest {
    if ('PowerSharpKit.PictureTest' -as [type]) { return }
    Add-Type -AssemblyName System.Drawing
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace PowerSharpKit
{
    public static class PictureTest
    {
        private static byte[] Read(string path, out int width, out int height)
        {
            using (var picture = new Bitmap(path))
            {
                width = picture.Width;
                height = picture.Height;
                BitmapData data = picture.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                var bytes = new byte[width * 3 * height];
                for (int y = 0; y < height; y++) { Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), bytes, y * width * 3, width * 3); }
                picture.UnlockBits(data);
                return bytes;
            }
        }

        public static bool IsOneColour(string path)
        {
            int width, height;
            byte[] bytes = Read(path, out width, out height);
            for (int i = 3; i < bytes.Length; i++) { if (bytes[i] != bytes[i - 3]) { return false; } }
            return true;
        }

        // The mean difference of the samples, from 0 to 255; 255 for pictures of different sizes.
        public static double Difference(string one, string other)
        {
            int width, height, width2, height2;
            byte[] a = Read(one, out width, out height), b = Read(other, out width2, out height2);
            if (width != width2 || height != height2) { return 255; }
            long sum = 0;
            for (int i = 0; i < a.Length; i++) { sum += Math.Abs(a[i] - b[i]); }
            return (double)sum / a.Length;
        }
    }

    public static class Session
    {
        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode)]
        private static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int kind, out IntPtr buffer, out int bytes);
        [DllImport("wtsapi32.dll")]
        private static extern void WTSFreeMemory(IntPtr buffer);

        private static int Get(int kind, int size)
        {
            IntPtr buffer;
            int bytes;
            if (!WTSQuerySessionInformationW(IntPtr.Zero, -1, kind, out buffer, out bytes)) { return -1; }
            int value = size == 2 ? Marshal.ReadInt16(buffer) : Marshal.ReadInt32(buffer);
            WTSFreeMemory(buffer);
            return value;
        }

        // WTSConnectState and WTSClientProtocolType of the session in which this runs.
        public static string Describe()
        {
            // Windows names the console as the client of every session that is not connected, so the kind of the last client is not known then.
            int state = Get(8, 4);
            return state == 4 ? "disconnected" : (state == 0 ? "connected" : "state " + state) + ", " + (Get(16, 2) == 2 ? "Remote Desktop" : "console");
        }
    }
}
'@
}

# PowerPoint and WPF can draw nothing in a session that nobody looks at.
function Test-OneColour([string] $Path) { Initialize-PictureTest; [PowerSharpKit.PictureTest]::IsOneColour($Path) }

# A picture that is white all over does not say whether the slide is empty or nothing was drawn.
function Test-IsWhite([string] $Path) {
    if (-not (Test-OneColour $Path)) { return $false }
    $picture = [Drawing.Bitmap]::new($Path)
    try { $pixel = $picture.GetPixel([int] ($picture.Width / 2), [int] ($picture.Height / 2)); [Math]::Min([Math]::Min($pixel.R, $pixel.G), $pixel.B) -ge 250 } finally { $picture.Dispose() }
}

function Measure-PictureDifference([string] $One, [string] $Other) { Initialize-PictureTest; [PowerSharpKit.PictureTest]::Difference($One, $Other) }

# The kind of the session, such as "disconnected" or "connected, Remote Desktop". A reference says it, because PowerPoint draws some things, such as the delimiters of equations, in another way there.
function Get-SessionKind { Initialize-PictureTest; [PowerSharpKit.Session]::Describe() }

function New-ZipFile([string] $Folder, [string] $Path) {
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    if (Test-Path -LiteralPath $Path) { Remove-Item -LiteralPath $Path }
    $null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Path)
    $root = (Resolve-Path -LiteralPath $Folder).ProviderPath.TrimEnd('\', '/')

    # ZipFile.CreateFromDirectory of Windows PowerShell 5.1 writes the names with backslashes, which no other program takes for folders.
    $zip = [IO.Compression.ZipFile]::Open($Path, 'Create')
    try {
        foreach ($file in [IO.Directory]::GetFiles($root, '*', 'AllDirectories') | Sort-Object) {
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file, $file.Substring($root.Length + 1).Replace('\', '/'), 'Optimal')
        }
    }
    finally { $zip.Dispose() }
}

# Which steps a run does: all, those of -Only (steps or tasks), without those of -Skip, in the order of the list. An unknown name is an error.
function Select-Steps([object[]] $Steps, [string[]] $Only, [string[]] $Skip) {
    $known = @($Steps | ForEach-Object { $_.Id; $_.Tasks })
    foreach ($name in @($Only) + @($Skip)) { if ($name -and $known -notcontains $name) { throw "Unknown step or task '$name'. -List shows them." } }
    foreach ($step in $Steps) {
        $names = @($step.Id) + @($step.Tasks)
        if ($Only -and -not ($names | Where-Object { $Only -contains $_ })) { continue }
        if ($Skip -and ($names | Where-Object { $Skip -contains $_ })) { continue }
        $step
    }
}

# What a step lacks: the names of requirements that are not met.
function Get-Lacking($Step, $Found) {
    foreach ($need in $Step.Needs) { if (-not $Found[$need].ok) { $need } }
}

# One JSON log for each task, from the results of the steps, and the summary.
function Write-Summary([object[]] $Steps, [string] $Results) {
    $byTask = [ordered]@{}
    $rows = @()
    foreach ($step in $Steps) {
        $result = Read-JsonFile (Join-Path $Results "steps/$($step.Id)/step.json")
        $status = if ($result) { $result.status } else { 'not run' }
        $rows += , @($step.Id, $status, $(if ($result) { $result.note } else { '' }), ($step.Tasks -join ', '))
        foreach ($task in $step.Tasks) {
            if (-not $byTask.Contains($task)) { $byTask[$task] = @() }
            $byTask[$task] += [ordered]@{ step = $step.Id; status = $status; note = $(if ($result) { $result.note } else { '' }); data = $(if ($result) { $result.data } else { $null }) }
        }
    }
    foreach ($task in $byTask.Keys) { Write-JsonFile (Join-Path $Results "tasks/$task.json") ([ordered]@{ task = $task; steps = @($byTask[$task]) }) }
    $lines = @('# Results of the Windows tasks', '', '| Step | Status | What | Tasks |', '|---|---|---|---|')
    foreach ($row in $rows) { $lines += '| ' + (($row | ForEach-Object { ([string] $_) -replace '\|', '/' -replace '\s+', ' ' }) -join ' | ') + ' |' }
    Write-TextFile (Join-Path $Results 'summary.md') (($lines -join "`n") + "`n")
    Write-JsonFile (Join-Path $Results 'summary.json') ([ordered]@{ steps = @($rows | ForEach-Object { [ordered]@{ step = $_[0]; status = $_[1]; note = $_[2] } }) })
}
