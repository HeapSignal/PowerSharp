# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the decks of the color and quick styles of SmartArt (T18.28.04) and of the layouts that PowerPoint for macOS does not have or draws in another way (T18.16.01, .03, .04),
# with slide<n>.png of each. PowerPoint writes its own definitions into these decks: they never go into Git (docs/smartart/authoring.md).
param($app, [string] $out)
$ErrorActionPreference = 'Stop'

function Find-One($collection, [string] $end) {
    foreach ($one in $collection) { if ($one.Id.EndsWith($end, [StringComparison]::OrdinalIgnoreCase)) { return $one } }
}
function Set-Texts($smart, [int] $count) {
    for ($i = $smart.AllNodes.Count; $i -gt $count; $i--) { $smart.AllNodes.Item($i).Delete() }
    while ($smart.AllNodes.Count -lt $count) { $null = $smart.AllNodes.Add() }
    for ($i = 1; $i -le $smart.AllNodes.Count; $i++) { $smart.AllNodes.Item($i).TextFrame2.TextRange.Text = "Node $i" }
}
function Save-Deck($deck, [string] $name, $list) {
    $folder = Join-Path $out $name
    $null = New-Item -ItemType Directory -Force $folder
    foreach ($slide in $deck.Slides) { $slide.Export((Join-Path $folder "slide$($slide.SlideIndex).png"), 'PNG', 1280, 720) }
    $deck.RemovePersonalInformation = -1
    $deck.SaveAs((Join-Path $out "$name.pptx"), 24)
    $deck.Close()
    [IO.File]::WriteAllText((Join-Path $out "$name.json"), (ConvertTo-Json -Depth 4 -InputObject @($list)).Replace("`r`n", "`n") + "`n")
    "$name $(@($list).Count) slides"
}

# PowerPoint has its lists of layouts, colors and styles only while a presentation has a window.
$window = $app.Presentations.Add(-1)
if ($app.SmartArtLayouts.Count -eq 0) { throw 'PowerPoint lists no layouts of SmartArt.' }
foreach ($layout in 'default', 'orgChart1') {
    foreach ($kind in 'colors', 'quickstyles') {
        $collection = if ($kind -eq 'colors') { $app.SmartArtColors } else { $app.SmartArtQuickStyles }
        $deck = $app.Presentations.Add(0)
        $deck.PageSetup.SlideWidth = 960; $deck.PageSetup.SlideHeight = 540
        $list = @()
        foreach ($style in $collection) {
            $slide = $deck.Slides.Add($deck.Slides.Count + 1, 12)
            $smart = $slide.Shapes.AddSmartArt((Find-One $app.SmartArtLayouts "/layout/$layout"), 80, 60, 800, 420).SmartArt
            Set-Texts $smart 5
            if ($kind -eq 'colors') { $smart.Color = $style } else { $smart.QuickStyle = $style }
            $list += [ordered]@{ slide = $slide.SlideIndex; layout = $smart.Layout.Id; style = $style.Id }
        }
        Save-Deck $deck "smartart-$kind-$layout" $list
    }
}

foreach ($layout in 'pictureOrgChart', 'radial2', 'radial5', 'RadialCluster', 'hierarchy4', 'hierarchy5', 'hierarchy6') {
    $definition = Find-One $app.SmartArtLayouts "/layout/$layout"
    if (-not $definition) { "$layout is not in this PowerPoint"; continue }
    $deck = $app.Presentations.Add(0)
    $deck.PageSetup.SlideWidth = 960; $deck.PageSetup.SlideHeight = 540
    $list = @()
    # A flat list of n nodes, then a root with n children of which the first has two of its own.
    foreach ($shape in 'flat', 'tree') {
        foreach ($n in 1..6) {
            $slide = $deck.Slides.Add($deck.Slides.Count + 1, 12)
            $smart = $slide.Shapes.AddSmartArt($definition, 80, 60, 800, 420).SmartArt
            $error1 = ''
            try {
                Set-Texts $smart 1
                $root = $smart.AllNodes.Item(1)
                if ($shape -eq 'flat') { for ($i = 2; $i -le $n; $i++) { ($root.AddNode(3)).TextFrame2.TextRange.Text = "Node $i" } }   # 3: after, on the same level
                else {
                    for ($i = 1; $i -le $n; $i++) { ($root.AddNode(5)).TextFrame2.TextRange.Text = "Child $i" }   # 5: below
                    foreach ($i in 1, 2) { ($root.Nodes.Item(1).AddNode(5)).TextFrame2.TextRange.Text = "Grandchild $i" }
                }
            }
            catch { $error1 = $_.Exception.Message }
            $list += [ordered]@{ slide = $slide.SlideIndex; layout = $definition.Id; case = "$shape-$n"; nodes = $smart.AllNodes.Count; error = $error1 }
        }
    }
    Save-Deck $deck "smartart-layout-$layout" $list
}
$window.Saved = -1
$window.Close()
