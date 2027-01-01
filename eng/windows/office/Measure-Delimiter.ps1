# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Measures how high PowerPoint draws the brackets of two equations, and says in which session: they are larger in a remote session (docs/research/math/equation-deck.md, T19.21.01).
#
#   ./eng/windows/Invoke-PowerPoint.ps1 -ScriptPath eng/windows/office/Measure-Delimiter.ps1
#
# It needs the files of the corpus (the step "corpus") and takes about 15 seconds.
param($app, [string] $Repository = (Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))))
. (Join-Path $PSScriptRoot '../Common.ps1')
Add-Type -AssemblyName System.Drawing

# The height in points of the first sign of a shape: the columns with ink up to the first empty one.
function Measure-FirstSign([string] $Picture, $Shape, [double] $Scale) {
    $bitmap = New-Object System.Drawing.Bitmap $Picture
    try {
        $right = [Math]::Min($bitmap.Width, [int] (($Shape.Left + $Shape.Width) * $Scale)); $bottom = [Math]::Min($bitmap.Height, [int] (($Shape.Top + $Shape.Height) * $Scale))
        $top = $bottom; $low = -1; $started = $false
        for ($x = [int] ($Shape.Left * $Scale); $x -lt $right; $x++) {
            $ink = $false
            for ($y = [int] ($Shape.Top * $Scale); $y -lt $bottom; $y++) {
                if ($bitmap.GetPixel($x, $y).GetBrightness() -lt 0.5) { $ink = $true; $top = [Math]::Min($top, $y); $low = [Math]::Max($low, $y) }
            }
            if ($ink) { $started = $true } elseif ($started) { break }
        }
        if ($low -lt 0) { throw "No ink in $($Shape.Name)." }
        ($low - $top + 1) / $Scale
    }
    finally { $bitmap.Dispose() }
}

$files = @{}
foreach ($file in Get-CorpusFiles $Repository) { $files[$file.Id] = $file.Path }
$session = Get-SessionInfo
"session: $($session.session), $($session.dpi) dpi, PowerPoint build $($app.Build)"
$folder = Join-Path ([IO.Path]::GetTempPath()) ('delimiter-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $folder
try {
    foreach ($case in @('team-authored/math-structures-1', 4, 'd-asym', 47.0, 60.5), @('team-authored/math-structures-2', 5, 'dv-sum', 71.0, 89.0)) {
        if (-not $files[$case[0]] -or -not (Test-Path -LiteralPath $files[$case[0]])) { throw "$($case[0]) is not in corpus/.cache. Run the step corpus first." }
        $copy = Join-Path $folder "$($case[2]).pptx"
        Copy-Item -LiteralPath $files[$case[0]] -Destination $copy
        $deck = $app.Presentations.Open2007($copy, -1, 0, 0, 0)
        try {
            $slide = $deck.Slides($case[1]); $picture = Join-Path $folder "$($case[2]).png"
            $slide.Export($picture, 'PNG', 3840, [int] (3840 * $deck.PageSetup.SlideHeight / $deck.PageSetup.SlideWidth))
            $height = Measure-FirstSign $picture $slide.Shapes($case[2]) (3840 / $deck.PageSetup.SlideWidth)
            $like = if ([Math]::Abs($height - $case[3]) -le 1.5) { 'small, as in the references' } elseif ([Math]::Abs($height - $case[4]) -le 1.5) { 'large, as in a remote session at 192 dpi' } else { 'neither of the known heights' }
            '{0}: {1} pt, {2}' -f $case[2], $height.ToString('0.0', [Globalization.CultureInfo]::InvariantCulture), $like
        }
        finally { $deck.Saved = -1; $deck.Close() }
    }
}
finally { Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue }
