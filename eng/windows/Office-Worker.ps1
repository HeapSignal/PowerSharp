# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Starts one PowerPoint or Excel and does the jobs of <Folder>/jobs.json in it. Invoke-OfficeJobs of Common.ps1 starts this script, watches its time and ends it; do not run it by hand.
#
# A job: id, op, and what the op needs. seconds is the limit of the job, when it differs from that of the call.
#   open      file, slides (optional): opens the file read-only with OpenAndRepair off, so that a file that needs a repair is refused. refuse = true: it has to be refused.
#   pictures  file, out, width, only (numbers of slides, optional): slide<n>.png for each page. average = 6: drawn six times as large, and each pixel is the mean of 36
#   save      file, out, format: saves a copy in a format of PpSaveAsFileType, without personal information
#   pdf       file, out, handout (a PpPrintOutputType, optional), order (1: down, 2: across), pictures and width (optional): a folder that gets slide<n>.png for each page
#   pages     file, out, width, handout (a PpPrintOutputType: 1 slides, 5 notes pages): slide<n>.png for each page of a PDF file, which stays beside them as pages.pdf. For what
#             Slide.Export cannot do: it refuses notes pages, and draws another font in place of an embedded one
#   print     file, out, color (a PpPrintColorType: 2 gray scale, 3 black and white): prints the slides into a PDF with the printer "Microsoft Print to PDF" of Windows. pictures and width (optional) as for pdf, cut to the slide
#   book      file: opens a workbook without a repair, and counts its sheets
#   script    script, arguments: calls the script with the program as its first argument. macros = true lets the macros of a file run, for files that this folder made.
#
# state.json names the job at hand and the program that was started; results.jsonl gets a line for each job: id, outcome (ok, refused, slides, opened, failed) and what was measured.
# The program "None" stands for no Office: the self tests use it with the ops echo, sleep, fail and exit.
param([Parameter(Mandatory)] [ValidateSet('PowerPoint', 'Excel', 'None')] [string] $Program, [Parameter(Mandatory)] [string] $Folder)
Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Common.ps1')

$log = Join-Path $Folder 'results.jsonl'
$state = Join-Path $Folder 'state.json'
$names = @{ PowerPoint = 'POWERPNT'; Excel = 'EXCEL' }
$app = $null
$programId = 0
$programStart = ''
$excelIsReady = $false

function Get-Member2($Object, [string] $Name, $Default) {
    if ($Object.PSObject.Properties.Name -contains $Name) { return $Object.$Name }
    $Default
}

function Set-State([string] $Id, [int] $Seconds) {
    Write-JsonFile "$state.new" ([ordered]@{ id = $Id; seconds = $Seconds; programId = $programId; programStart = $programStart })
    Move-Item -LiteralPath "$state.new" -Destination $state -Force
}

function Open-Deck([string] $Path, [int] $ReadOnly) { $app.Presentations.Open2007($Path, $ReadOnly, 0, 0, 0) }

function Close-Deck($Deck) {
    try { $Deck.Saved = -1 } catch { }   # a deck that is marked as final refuses it
    $Deck.Close()
}

# PowerPoint moves lines and edges to whole pixels of the picture that it draws, so a reference is drawn larger and made smaller here.
# The large picture needs a whole number of pixels for a point, because the widths of lines are rounded too: 7680 pixels are 8 a point on a slide of 960 points, but 5120 are 5.33.
function Export-Page($Page, [string] $Path, [int] $Width, [int] $Height, [int] $Average) {
    if ($Average -le 1) { $Page.Export($Path, 'PNG', $Width, $Height); return }
    if (-not ('PowerSharpKit.Picture' -as [type])) {
        Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace PowerSharpKit
{
    public static class Picture
    {
        // The mean of each block of by x by pixels, rounded to the nearest value. The pages of PowerPoint are opaque.
        public static void Reduce(string source, string target, int width, int height, int by)
        {
            using (var large = new Bitmap(source))
            using (var small = new Bitmap(width, height, PixelFormat.Format24bppRgb))
            {
                if (large.Width != width * by || large.Height != height * by) { throw new InvalidOperationException("The picture has " + large.Width + " x " + large.Height + " pixels."); }
                BitmapData from = large.LockBits(new Rectangle(0, 0, large.Width, large.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                BitmapData to = small.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
                var row = new byte[from.Stride];
                var line = new byte[to.Stride];
                var sums = new int[width * 3];
                int count = by * by;
                for (int y = 0; y < height; y++)
                {
                    Array.Clear(sums, 0, sums.Length);
                    for (int j = 0; j < by; j++)
                    {
                        Marshal.Copy(IntPtr.Add(from.Scan0, ((y * by) + j) * from.Stride), row, 0, row.Length);
                        for (int x = 0, at = 0; x < width; x++)
                        {
                            for (int i = 0; i < by; i++, at += 3) { sums[3 * x] += row[at]; sums[(3 * x) + 1] += row[at + 1]; sums[(3 * x) + 2] += row[at + 2]; }
                        }
                    }
                    for (int k = 0; k < sums.Length; k++) { line[k] = (byte)((sums[k] + (count / 2)) / count); }
                    Marshal.Copy(line, 0, IntPtr.Add(to.Scan0, y * to.Stride), line.Length);
                }
                large.UnlockBits(from);
                small.UnlockBits(to);
                small.Save(target, ImageFormat.Png);
            }
        }
    }
}
'@
    }
    $large = "$Path.large.png"
    try {
        $Page.Export($large, 'PNG', $Width * $Average, $Height * $Average)
        [PowerSharpKit.Picture]::Reduce($large, $Path, $Width, $Height, $Average)
    }
    finally { Remove-Item -LiteralPath $large -Force -ErrorAction SilentlyContinue }
}

function Invoke-Job($Job) {
    $result = [ordered]@{ id = $Job.id; outcome = 'ok' }
    switch ($Job.op) {
        'open' {
            $mustRefuse = Get-Member2 $Job 'refuse' $false
            try { $deck = Open-Deck $Job.file -1 }
            catch {
                $result.outcome = if ($mustRefuse) { 'ok' } else { 'refused' }
                $result.error = $_.Exception.Message
                return $result
            }
            try {
                $result.slides = [int] $deck.Slides.Count
                $wanted = Get-Member2 $Job 'slides' $null
                if ($mustRefuse) { $result.outcome = 'opened' }
                elseif ($null -ne $wanted -and [int] $wanted -ne $result.slides) { $result.outcome = 'slides' }
            }
            finally { Close-Deck $deck }
        }
        'pictures' {
            $null = New-Item -ItemType Directory -Force -Path $Job.out
            $deck = Open-Deck $Job.file -1
            try {
                $width = [int] $Job.width
                $height = [int] [Math]::Round($width * $deck.PageSetup.SlideHeight / $deck.PageSetup.SlideWidth, [MidpointRounding]::AwayFromZero)
                $only = @(Get-Member2 $Job 'only' @())
                foreach ($slide in $deck.Slides) {
                    if ($only.Count -and $only -notcontains $slide.SlideIndex) { continue }
                    Export-Page $slide (Join-Path $Job.out "slide$($slide.SlideIndex).png") $width $height ([int] (Get-Member2 $Job 'average' 1))
                }
                $result.pages = [int] $deck.Slides.Count
                $session = Get-SessionInfo   # of each deck: a person can come or go during the run
                $result.session = $session.session
                $result.dpi = $session.dpi
            }
            finally { Close-Deck $deck }
        }
        'save' {
            $deck = Open-Deck $Job.file 0
            try {
                $deck.RemovePersonalInformation = -1
                $deck.SaveAs($Job.out, [int] $Job.format)
                $result.slides = [int] $deck.Slides.Count
            }
            finally { Close-Deck $deck }
        }
        'pdf' {
            $deck = Open-Deck $Job.file -1
            try {
                $handout = [int] (Get-Member2 $Job 'handout' 1)
                $order = [int] (Get-Member2 $Job 'order' 2)
                Export-DeckPdf $deck $Job.out $handout $order
                $result.bytes = (Get-Item -LiteralPath $Job.out).Length
                if ($folder = Get-Member2 $Job 'pictures' '') { $result.pages = Save-PdfPages $Job.out $folder ([int] $Job.width) }
            }
            finally { Close-Deck $deck }
        }
        'pages' {
            $deck = Open-Deck $Job.file -1
            try { $result.pages = [int] (Export-PdfPages $deck $Job) }
            finally { Close-Deck $deck }
        }
        'print' {
            $deck = Open-Deck $Job.file -1
            try {
                $options = $deck.PrintOptions
                $options.ActivePrinter = 'Microsoft Print to PDF'   # of this deck only: the printer of the account stays
                $options.PrintInBackground = 0
                $options.OutputType = 1
                $options.PrintColorType = [int] $Job.color
                $options.FitToPage = -1
                $options.FrameSlides = -1
                if (Test-Path -LiteralPath $Job.out) { Remove-Item -LiteralPath $Job.out }
                $deck.PrintOut(1, $deck.Slides.Count, $Job.out, 1, 0)
                # The printer writes after PrintOut came back. The file is ready when nobody holds it.
                while ($true) {
                    Start-Sleep -Milliseconds 500
                    if (-not (Test-Path -LiteralPath $Job.out)) { continue }
                    try { $stream = [IO.File]::Open($Job.out, 'Open', 'Read', 'None') } catch { continue }
                    $result.bytes = $stream.Length
                    $stream.Dispose()
                    if ($result.bytes -gt 0) { break }
                }
                Clear-PdfAuthor $Job.out
                if ($folder = Get-Member2 $Job 'pictures' '') { $result.pages = Save-PdfPages $Job.out $folder ([int] $Job.width) ($deck.PageSetup.SlideWidth / $deck.PageSetup.SlideHeight) }
            }
            finally { Close-Deck $deck }
        }
        'book' {
            # Excel refuses every file in its first seconds, so a refusal counts only when a file was opened before, or after 20 seconds.
            $book = $null
            for ($try = 0; -not $book; $try++) {
                try { $book = $app.Workbooks.Open($Job.file, 0, $true, [Type]::Missing, [Type]::Missing, [Type]::Missing, $true, [Type]::Missing, [Type]::Missing, $false, $false, [Type]::Missing, $false, $false, 0) }
                catch {
                    if ($script:excelIsReady -or $try -ge 40) { $result.outcome = 'refused'; $result.error = $_.Exception.Message; return $result }
                    Start-Sleep -Milliseconds 500
                }
            }
            $script:excelIsReady = $true
            try { $result.sheets = [int] $book.Worksheets.Count } finally { $book.Close($false) }
        }
        'script' {
            $arguments = @(Get-Member2 $Job 'arguments' @())
            $macros = Get-Member2 $Job 'macros' $false
            if ($macros) { $app.AutomationSecurity = 1 }
            try { $result.output = @(& { Set-StrictMode -Off; & $Job.script $app @arguments } | ForEach-Object { [string] $_ }) }
            finally { if ($macros) { $app.AutomationSecurity = 3 } }
        }
        'echo' { $result.output = @([string] $Job.text) }
        'sleep' { Start-Sleep -Seconds ([int] $Job.time) }
        'fail' { throw 'This job fails on purpose.' }
        'exit' { [Environment]::Exit(9) }
        default { throw "Unknown op '$($Job.op)'." }
    }
    $result
}

$done = @{}
foreach ($entry in Read-JsonLines $log) { $done[[string] $entry.id] = $true }

if ($Program -ne 'None') {
    # The PowerPoint of the step before can need some seconds to end.
    $end = [DateTime]::UtcNow.AddSeconds(30)
    while ($Program -eq 'PowerPoint' -and [DateTime]::UtcNow -lt $end -and (Get-Process -Name $names[$Program] -ErrorAction SilentlyContinue)) { Start-Sleep -Milliseconds 500 }
    $running = @(Get-Process -Name $names[$Program] -ErrorAction SilentlyContinue)
    # A second PowerPoint does not start: the automation would take the one that a person has open.
    if ($Program -eq 'PowerPoint' -and $running.Count -gt 0) { 'PowerPoint runs already. Close it and start again.'; exit 3 }
    $known = @($running | ForEach-Object { $_.Id })
    $app = New-Object -ComObject "$Program.Application"
    $own = @(Get-Process -Name $names[$Program] | Where-Object { $known -notcontains $_.Id })
    if ($own.Count -ne 1) { "The $Program that was started cannot be told from others."; exit 3 }
    $programId = $own[0].Id
    $programStart = Get-StartText $own[0]
    $app.AutomationSecurity = 3   # no macro of a file runs
    if ($Program -eq 'PowerPoint') { $app.DisplayAlerts = 1 } else { $app.DisplayAlerts = $false; $app.AskToUpdateLinks = $false }
}

try {
    foreach ($job in @(Read-JsonFile (Join-Path $Folder 'jobs.json') | ForEach-Object { $_ })) {
        if ($done.ContainsKey([string] $job.id)) { continue }
        Set-State ([string] $job.id) ([int] (Get-Member2 $job 'seconds' 0))
        try { $result = Invoke-Job $job }
        catch { $result = [ordered]@{ id = $job.id; outcome = 'failed'; error = ($_.Exception.Message -replace '\s+', ' ') } }
        if ($app) { $result.version = [string] $app.Version; $result.build = [string] $app.Build }
        Add-JsonLine $log $result
        # A script that failed can leave its deck open.
        if ($Program -eq 'PowerPoint') { while ($app.Presentations.Count -gt 0) { Close-Deck $app.Presentations.Item(1) } }
        if ($Program -eq 'Excel') { while ($app.Workbooks.Count -gt 0) { $app.Workbooks.Item(1).Close($false) } }
    }
    Set-State '' 0
}
finally {
    if ($app) {
        try { $app.Quit() } catch { 'The program did not end by itself.' }
        $null = [Runtime.InteropServices.Marshal]::ReleaseComObject($app)
        $app = $null
        [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    }
}
