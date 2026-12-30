# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Lets PowerPoint apply the picture corrections to a test picture (T10.13.01, docs/research/picture-corrections.md, "How to settle them") and takes the baked pictures out of the deck.
# The names of the parameters of each effect go into the report, because the numbers of MsoPictureEffectType are the only thing that the script assumes.
param($app, [string] $out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, System.IO.Compression.FileSystem
$source = Join-Path $out 'corrections-source.png'
$bitmap = New-Object System.Drawing.Bitmap 270, 180
for ($y = 0; $y -lt 180; $y++) {
    for ($x = 0; $x -lt 270; $x++) {
        if ($y -lt 60) { $c = @([int] ($x * 255 / 269)) * 3 }                                                              # a gray wedge
        elseif ($y -lt 120) { $i = [int] [Math]::Floor($x / 10); $c = @((127 * ($i % 3)), (127 * ([Math]::Floor($i / 3) % 3)), (127 * [Math]::Floor($i / 9))) }   # 27 swatches
        elseif ($x -lt 135) { $c = @($(if ($x -lt 67) { 0 } else { 255 })) * 3 }                                             # a sharp edge
        else { $c = @((($x * 7 + $y * 3) % 256), (($x * 3 + $y * 11) % 256), (($x * $y) % 256)) }                             # detail
        $bitmap.SetPixel($x, $y, [System.Drawing.Color]::FromArgb([int] $c[0], [int] $c[1], [int] $c[2]))
    }
}
$bitmap.Save($source, [System.Drawing.Imaging.ImageFormat]::Png); $bitmap.Dispose()

$steps = -1.0, -0.5, -0.2, 0.2, 0.5, 1.0
$cases = @()
foreach ($v in $steps) { $cases += [ordered]@{ kind = 'brightness'; type = 3; amounts = @($v, 0) } }
foreach ($v in $steps) { $cases += [ordered]@{ kind = 'contrast'; type = 3; amounts = @(0, $v) } }
foreach ($v in 0.0, 0.33, 0.66, 2.0, 4.0) { $cases += [ordered]@{ kind = 'saturation'; type = 24; amounts = @($v) } }
foreach ($v in 4700, 5300, 5900, 7200, 8800, 11200) { $cases += [ordered]@{ kind = 'temperature'; type = 7; amounts = @($v) } }
foreach ($v in $steps) { $cases += [ordered]@{ kind = 'sharpen'; type = 25; amounts = @($v) } }

$deck = $app.Presentations.Add(0)
foreach ($case in $cases) {
    $slide = $deck.Slides.Add($deck.Slides.Count + 1, 12)
    $case.slide = $slide.SlideIndex
    try {
        $picture = $slide.Shapes.AddPicture($source, 0, -1, 60, 60, 405, 270)
        $effect = $picture.Fill.PictureEffects.Insert($case.type)
        $case.parameters = @(foreach ($parameter in $effect.EffectParameters) { $parameter.Name })
        for ($i = 0; $i -lt $case.amounts.Count; $i++) { Set-ComValue $effect.EffectParameters.Item($i + 1) 'Value' ([double] $case.amounts[$i]) }
    }
    catch { $case.problem = $_.Exception.Message }
}
$deck.RemovePersonalInformation = -1
$path = Join-Path $out 'picture-corrections.pptx'
$deck.SaveAs($path, 24)
$deck.Close()

$pictures = Join-Path $out 'picture-corrections'
$null = New-Item -ItemType Directory -Force $pictures
$zip = [IO.Compression.ZipFile]::OpenRead($path)
try {
    foreach ($case in $cases) {
        $reader = New-Object IO.StreamReader $zip.GetEntry("ppt/slides/_rels/slide$($case.slide).xml.rels").Open()
        $relations = $reader.ReadToEnd(); $reader.Dispose()
        foreach ($match in [regex]::Matches($relations, 'Target="\.\./media/([^"]+)"')) {
            $name = "slide$($case.slide)-$($match.Groups[1].Value)"
            [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('ppt/media/' + $match.Groups[1].Value), (Join-Path $pictures $name), $true)
            $case.pictures = @($case.pictures | Where-Object { $_ }) + $name
        }
    }
}
finally { $zip.Dispose() }
[IO.File]::WriteAllText((Join-Path $out 'picture-corrections.json'), (ConvertTo-Json -Depth 5 -InputObject ([ordered]@{ build = "$($app.Version).$($app.Build)"; cases = $cases })).Replace("`r`n", "`n") + "`n")
"$(@($cases | Where-Object { -not $_.Contains('problem') }).Count) of $($cases.Count) corrections"
