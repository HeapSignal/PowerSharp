# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Lets WPF save strokes with known points as Ink Serialized Format (T22.28.03, D-200). The published description leaves out the tables of the Huffman coding; these samples have
# the points next to the bytes. Run it in Windows PowerShell with -STA; it needs no Office. The report is a list of { "name", "points": [[x, y, pressure 0 to 1023], ...] in 1/1000 cm, "plain", "packed": base64 }.
param([Parameter(Mandatory)] [string] $Out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

# One step that is repeated, so that every size of a number stands alone in a stream.
function Get-Line([int] $dx, [int] $dy, [int] $count) {
    $x = 0; $y = 0
    for ($i = 0; $i -lt $count; $i++) { , @($x, $y, 512); $x += $dx; $y += $dy }
}

# The second difference changes by a known amount with each point: value, minus value, and so on.
function Get-Zigzag([int] $size, [int] $count) {
    $x = 0
    for ($i = 0; $i -lt $count; $i++) { , @($x, (3 * $i), 512); if ($i % 2) { $x -= $size } else { $x += $size } }
}

# A fixed sequence of numbers, the same on each computer.
function Get-Walk([int] $size, [int] $count, [bool] $pressure) {
    $seed = [long] 12345; $x = 0; $y = 0; $p = 512
    for ($i = 0; $i -lt $count; $i++) {
        , @($x, $y, $p)
        $seed = ($seed * 1103515245 + 12345) % 2147483648; $x += [int] ([Math]::Floor($seed / 65536) % (2 * $size + 1)) - $size
        $seed = ($seed * 1103515245 + 12345) % 2147483648; $y += [int] ([Math]::Floor($seed / 65536) % (2 * $size + 1)) - $size
        if ($pressure) { $seed = ($seed * 1103515245 + 12345) % 2147483648; $p = [Math]::Max(0, [Math]::Min(1023, $p + [int] ([Math]::Floor($seed / 65536) % 41) - 20)) }
    }
}

function ConvertTo-Isf($points, [bool] $compress) {
    $list = New-Object System.Windows.Input.StylusPointCollection
    foreach ($point in $points) { $list.Add((New-Object System.Windows.Input.StylusPoint ($point[0] * 96.0 / 2540.0), ($point[1] * 96.0 / 2540.0), ([single] ($point[2] / 1023.0)))) }
    $strokes = New-Object System.Windows.Ink.StrokeCollection
    $strokes.Add([System.Windows.Ink.Stroke]::new($list))
    $stream = New-Object IO.MemoryStream
    try { $strokes.Save($stream, $compress); [Convert]::ToBase64String($stream.ToArray()) } finally { $stream.Dispose() }
}

# A zigzag far from 0. The first two second differences are about the start and minus the start, which the choice of the table leaves out: so each table gets numbers of every size.
function Get-Far([int] $size, [int] $start, [int] $count) {
    for ($i = 0; $i -lt $count; $i++) { , @(($start + $(if ($i % 2) { $size } else { 0 })), (3 * $i), 512) }
}

# A line that bends by one unit at every n-th point: nearly all second differences are 0.
function Get-Bends([int] $every, [int] $count) {
    $x = 0; $step = 0
    for ($i = 0; $i -lt $count; $i++) { , @($x, 0, 512); if ($i % $every -eq $every - 1) { $step = 1 - $step }; $x += $step }
}

$samples = [ordered]@{}
$samples['one-point'] = @(, @(100, 200, 512))
$samples['still'] = @(Get-Line 0 0 40)
$samples['ramp'] = @(Get-Line 7 -5 40)
foreach ($size in 1, 2, 3, 4, 5, 6, 7, 8, 12, 15, 16, 24, 31, 32, 48, 63, 64, 96, 127, 128, 200, 255, 256, 400, 511, 512, 800, 1023, 1024, 1600, 2047, 2048, 4095, 4096, 8191, 8192, 16383, 16384) { $samples["zigzag-$size"] = @(Get-Zigzag $size 40) }
foreach ($size in 1, 3, 10, 40, 150, 600, 2500) { $samples["walk-$size"] = @(Get-Walk $size 200 $false); $samples["walk-pressure-$size"] = @(Get-Walk $size 200 $true) }

# What the first 55 strokes left open (T22.28.03): the groups of tables 2 to 7 behind those that were used. The sizes 1, 2, 3, 4, 5 and 7 give these tables in this order.
$starts = @(14, 141) + @(3..30 | ForEach-Object { [int] [Math]::Pow(2, $_); if ($_ -lt 30) { [int] (3 * [Math]::Pow(2, $_ - 1)) } })
foreach ($size in 1, 2, 3, 4, 5, 7) { foreach ($start in $starts) { $samples["far-$size-$start"] = @(Get-Far $size $start 40) } }
# And tables 0 and 1, which no stroke has used: short strokes, and strokes that hardly bend.
foreach ($count in 2..12) { $samples["short-$count"] = @(Get-Line 7 -5 $count) }
foreach ($every in 3, 5, 10, 20, 50) { $samples["bends-$every"] = @(Get-Bends $every 200) }

$report = foreach ($name in $samples.Keys) {
    [ordered]@{ name = $name; points = $samples[$name]; plain = (ConvertTo-Isf $samples[$name] $false); packed = (ConvertTo-Isf $samples[$name] $true) }
}
[IO.File]::WriteAllText($Out, (ConvertTo-Json -InputObject @($report) -Depth 5 -Compress), (New-Object Text.UTF8Encoding $false))
"$(@($report).Count) samples"
