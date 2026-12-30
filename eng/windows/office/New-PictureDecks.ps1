# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Pictures as PowerPoint itself writes them (T14.25.01): crops, negative crops, crops to a shape, linked pictures with and without a copy, SVG, artistic effects, placeholders and the same picture twice.
# The sources of the links are in a folder of the public account, so that no name of a person gets into a deck; the folder is deleted at the end.
param($app, [string] $out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sources = Join-Path $env:PUBLIC 'powersharp-pictures'
$null = New-Item -ItemType Directory -Force -Path $sources
try {
    $bitmap = New-Object System.Drawing.Bitmap 600, 400
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.Clear([System.Drawing.Color]::FromArgb(228, 234, 242))
    for ($i = 0; $i -lt 6; $i++) { $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(40 + 35 * $i, 120, 200 - 30 * $i)); $graphics.FillRectangle($brush, 100 * $i, 0, 100, 200); $graphics.FillEllipse($brush, 100 * $i, 220, 90, 160); $brush.Dispose() }
    $graphics.Dispose()
    $png = Join-Path $sources 'picture.png'; $jpeg = Join-Path $sources 'picture.jpg'; $svg = Join-Path $sources 'picture.svg'
    $bitmap.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Save($jpeg, [System.Drawing.Imaging.ImageFormat]::Jpeg)
    $bitmap.Dispose()
    [IO.File]::WriteAllText($svg, '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 300 200"><rect width="300" height="200" fill="#E4EAF2"/><circle cx="100" cy="100" r="70" fill="#3C78B8"/><path d="M170 170 L230 40 L290 170 Z" fill="#D07828"/></svg>')

    function New-Deck {
        $deck = $app.Presentations.Add(0)
        $deck.PageSetup.SlideWidth = 960; $deck.PageSetup.SlideHeight = 540
        $deck
    }
    function Save-Deck($deck, [string] $name) {
        $slides = $deck.Slides.Count
        $deck.RemovePersonalInformation = -1
        $deck.SaveAs((Join-Path $out "$name.pptx"), 24)
        $deck.Close()
        "$name $slides slides"
    }

    $deck = New-Deck
    $slide = $deck.Slides.Add(1, 12)
    $at = 20
    foreach ($crop in @(0, 0, 0, 0), @(60, 0, 0, 0), @(30, 40, 50, 60), @(-40, -30, -40, -30), @(-60, 40, 30, -20), @(0, 0, 200, 0)) {
        $shape = $slide.Shapes.AddPicture($png, 0, -1, 20 + ($at % 3) * 300, 20 + [Math]::Floor(($at - 20) / 3) * 250, 270, 180)
        $shape.PictureFormat.CropLeft = $crop[0]; $shape.PictureFormat.CropTop = $crop[1]; $shape.PictureFormat.CropRight = $crop[2]; $shape.PictureFormat.CropBottom = $crop[3]
        $shape.Name = "crop $($crop -join ' ')"
        $at++
    }
    $slide = $deck.Slides.Add(2, 12)
    $shape = $slide.Shapes.AddPicture($jpeg, 0, -1, 40, 40, 300, 200); $shape.AutoShapeType = 9; $shape.Name = 'crop to an ellipse'
    $shape = $slide.Shapes.AddPicture($jpeg, 0, -1, 400, 40, 300, 200); $shape.LockAspectRatio = 0; $shape.Rotation = 30; $shape.Flip(0); $shape.Name = 'turned and mirrored'
    $shape = $slide.Shapes.AddShape(1, 40, 280, 300, 200); $shape.Fill.UserPicture($png); $shape.Name = 'fill'
    $shape = $slide.Shapes.AddShape(1, 400, 280, 300, 200); $shape.Fill.UserTextured($png); $shape.Fill.TextureHorizontalScale = 0.3; $shape.Fill.TextureVerticalScale = 0.3; $shape.Name = 'tiles'
    Save-Deck $deck 'powerpoint-crops'

    $deck = New-Deck
    $slide = $deck.Slides.Add(1, 12)
    $shape = $slide.Shapes.AddPicture($png, -1, 0, 40, 40, 300, 200); $shape.Name = 'link only'
    $shape = $slide.Shapes.AddPicture($png, -1, -1, 400, 40, 300, 200); $shape.Name = 'link and copy'
    Save-Deck $deck 'powerpoint-linked-pictures'

    $deck = New-Deck
    $slide = $deck.Slides.Add(1, 12)
    try { $shape = $slide.Shapes.AddPicture($svg, 0, -1, 40, 40, 300, 200); $shape.Name = 'svg'; $shape = $slide.Shapes.AddPicture($svg, 0, -1, 400, 40, 300, 200); $shape.PictureFormat.CropLeft = 40; $shape.Name = 'svg cropped' } catch { "SVG: $($_.Exception.Message)" }
    $slide = $deck.Slides.Add(2, 12)
    $first = $slide.Shapes.AddPicture($png, 0, -1, 40, 40, 300, 200)
    $null = $first.Duplicate()
    $null = $slide.Shapes.AddPicture($png, 0, -1, 400, 280, 300, 200)
    $slide = $deck.Slides.Add(3, 36)   # 36: picture with caption
    $null = $slide.Shapes.AddPicture($jpeg, 0, -1, 0, 0)
    Save-Deck $deck 'powerpoint-picture-kinds'

    $deck = New-Deck
    foreach ($effect in 2..27) {   # 28 and 29 end PowerPoint 16.0 build 20729 with an access violation
        $slide = $deck.Slides.Add($deck.Slides.Count + 1, 12)
        $shape = $slide.Shapes.AddPicture($jpeg, 0, -1, 180, 70, 600, 400); $shape.Name = "effect $effect"
        try { $null = $shape.Fill.PictureEffects.Insert($effect) } catch { "effect ${effect}: $($_.Exception.Message)"; $slide.Delete() }
    }
    Save-Deck $deck 'powerpoint-artistic-effects'
}
finally { Remove-Item -LiteralPath $sources -Recurse -Force -ErrorAction SilentlyContinue }
