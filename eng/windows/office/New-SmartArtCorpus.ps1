# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes a slide of every SmartArt layout that this PowerPoint has with 1, 3, 7 and 12 nodes (T18.27.01, T18.28.01): <name>.pptx with eight layouts each, <name>/slide<n>.png, and <name>.json, which
# says what each slide has. 1 and 3 nodes are on one level; 7 are three nodes with 2, 1 and 1 below them; 12 are four with two each. A layout that takes one node on the first level has the others below it. Pictures go into the layouts of the category Picture.
# PowerPoint writes its own definitions into these decks: they never go into Git (docs/smartart/authoring.md). A deck whose <name>.json is there is not made again.
param($app, [string] $out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$picture = Join-Path $out 'picture.png'
$bitmap = New-Object System.Drawing.Bitmap 320, 240
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.Clear([System.Drawing.Color]::FromArgb(60, 120, 184))
$graphics.FillEllipse([System.Drawing.Brushes]::Orange, 40, 20, 160, 160)
$graphics.FillRectangle([System.Drawing.Brushes]::White, 200, 150, 90, 60)
$graphics.Dispose()
$bitmap.Save($picture, [System.Drawing.Imaging.ImageFormat]::Png)
$bitmap.Dispose()

$children = @{ 1 = @(0); 3 = @(0, 0, 0); 7 = @(2, 1, 1); 12 = @(2, 2, 2, 2) }

function Set-Nodes($smart, [int] $count) {
    $number = 0
    $outline = @(foreach ($below in $children[$count]) {
        $number++
        "1 Node $number"
        for ($i = 1; $i -le $below; $i++) { "2 Child $number.$i" }
    })
    try { Set-SmartArtOutline $smart $outline }
    catch {
        # Layouts around a center and trees with one root have a single node on the first level: the others go below it.
        if ($count -eq 1) { throw }
        $below = @('1 Node 1') + @(2..$count | ForEach-Object { "2 Node $_" })
        Set-SmartArtOutline $smart $below
    }
}

function Set-Pictures($smart) {
    $set = 0
    foreach ($node in $smart.AllNodes) {
        # The shape for the picture is the one without the text of the node.
        $shapes = @(foreach ($shape in $node.Shapes) { $shape })
        $target = @($shapes | Where-Object { -not $_.HasTextFrame -or -not $_.TextFrame2.HasText })
        if ($target.Count -eq 0) { continue }
        try { $target[0].Fill.UserPicture($picture); $set++ } catch { }
    }
    $set
}

# PowerPoint has its lists of layouts, colors and styles only while a presentation has a window, and changes the nodes of a graphic only in a presentation with one.
$window = $app.Presentations.Add(-1)
if ($app.SmartArtLayouts.Count -eq 0) { throw 'PowerPoint lists no layouts of SmartArt.' }
$layouts = @(foreach ($layout in $app.SmartArtLayouts) { $layout })
$made = 0
for ($first = 0; $first -lt $layouts.Count; $first += 8) {
    $name = 'smartart-corpus-{0:00}' -f ($first / 8 + 1)
    if (Test-Path -LiteralPath (Join-Path $out "$name.json")) { "$name is there"; continue }
    $deck = $app.Presentations.Add(-1)
    $deck.PageSetup.SlideWidth = 960; $deck.PageSetup.SlideHeight = 540
    $list = @()
    foreach ($layout in $layouts[$first..([Math]::Min($first + 7, $layouts.Count - 1))]) {
        foreach ($count in 1, 3, 7, 12) {
            $slide = $deck.Slides.Add($deck.Slides.Count + 1, 12)
            $problem = ''
            $pictures = 0
            $nodes = 0
            try {
                $smart = $slide.Shapes.AddSmartArt($layout, 80, 60, 800, 420).SmartArt
                Set-Nodes $smart $count
                if ($layout.Category -eq 'Picture') { $pictures = Set-Pictures $smart }
                $nodes = $smart.AllNodes.Count
            }
            catch { $problem = $_.Exception.Message }
            if ($slide.Shapes.Count -eq 0) { $slide.Delete(); "$($layout.Id) with $count nodes: $problem"; continue }
            $list += [ordered]@{ slide = $slide.SlideIndex; layout = $layout.Id; category = $layout.Category; case = $count; nodes = $nodes; pictures = $pictures; error = $problem }
        }
    }
    $folder = Join-Path $out $name
    $null = New-Item -ItemType Directory -Force $folder
    foreach ($slide in $deck.Slides) { $slide.Export((Join-Path $folder "slide$($slide.SlideIndex).png"), 'PNG', 1280, 720) }
    $deck.RemovePersonalInformation = -1
    $deck.SaveAs((Join-Path $out "$name.pptx"), 24)
    $deck.Close()
    [IO.File]::WriteAllText((Join-Path $out "$name.json"), (ConvertTo-Json -Depth 4 -InputObject @($list)).Replace("`r`n", "`n") + "`n")
    $made += $list.Count
}
Remove-Item -LiteralPath $picture
"$($layouts.Count) layouts, $made slides made"
$window.Saved = -1
$window.Close()
