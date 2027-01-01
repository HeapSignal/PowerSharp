# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Changes whole diagrams and formats nodes in PowerPoint (T18.27.03): another layout, the reversal, colors, quick styles, and the format of a node, each alone and before an edit that
# has to keep it or take it away. For each layout a deck whose slides 2n-1 and 2n show the diagram before and after one change, and changes-<layout>.json with the list.
# The decks hold definitions of PowerPoint and never go into Git.
param($app, [string] $out, [string] $layouts = 'default,orgChart1,hierarchy1,hierarchy2,process1,cycle2')
$ErrorActionPreference = 'Stop'

# PowerPoint has its lists of layouts, colors and styles only while a presentation has a window, and changes the nodes of a graphic only in a presentation with one.
$window = $app.Presentations.Add(-1)
if ($app.SmartArtLayouts.Count -eq 0) { throw 'PowerPoint lists no layouts of SmartArt.' }
function Find-One($collection, [string] $end) {
    foreach ($one in $collection) { if ($one.Id.EndsWith($end, [StringComparison]::OrdinalIgnoreCase)) { return $one } }
    throw "$end is not in this PowerPoint"
}
$targets = @{}
foreach ($name in 'default', 'orgChart1', 'hierarchy1', 'hierarchy2', 'process1', 'cycle2', 'vList5', 'radial1') { $targets[$name] = Find-One $app.SmartArtLayouts "/layout/$name" }
$color = Find-One $app.SmartArtColors '/colors/accent2_2'
$style = Find-One $app.SmartArtQuickStyles '/quickstyle/simple5'

# A shape of a graphic that shows no node: a line to a child or an arrow to the next node. In some layouts the object model counts it among the shapes of a node, after the first one.
function Find-Link($frame) {
    foreach ($count in 9, 1) {
        $own = @(foreach ($node in $frame.SmartArt.AllNodes) { $i = 0; foreach ($shape in $node.Shapes) { $i++; if ($i -le $count) { "$($shape.Left) $($shape.Top)" } } })
        foreach ($shape in $frame.GroupItems) { if ($own -notcontains "$($shape.Left) $($shape.Top)") { return $shape } }
    }
    throw 'The graphic has no shape between nodes.'
}

# A step takes the SmartArt and its first node, which has a shape in every layout. The object model has no way to move a shape of a graphic or to give it another geometry.
$steps = @{
    'reverse'  = { param($s, $n) $s.Reverse = -1 }
    'forward'  = { param($s, $n) $s.Reverse = 0 }
    'color'    = { param($s, $n) $s.Color = $color }
    'style'    = { param($s, $n) $s.QuickStyle = $style }
    'fill'     = { param($s, $n) $n.Shapes.Item(1).Fill.ForeColor.RGB = 255 }
    'second'   = { param($s, $n, $f) $n.Shapes.Item(2).Fill.ForeColor.RGB = 255 }
    'link'     = { param($s, $n, $f) $shape = Find-Link $f; $shape.Line.Weight = 3; $shape.Fill.ForeColor.RGB = 255 }
    'line'     = { param($s, $n) $n.Shapes.Item(1).Line.Weight = 3 }
    'shadow'   = { param($s, $n) $shadow = $n.Shapes.Item(1).Shadow; $shadow.Visible = -1; $shadow.OffsetX = 5 }
    'bevel'    = { param($s, $n) $n.Shapes.Item(1).ThreeD.BevelTopType = 3 }
    'textfill' = { param($s, $n) $n.TextFrame2.TextRange.Font.Fill.ForeColor.RGB = 255 }
    'turn'     = { param($s, $n) $n.Shapes.Item(1).Rotation = 30 }
    'larger'   = { param($s, $n) $n.Larger() }
    'smaller'  = { param($s, $n) $n.Smaller() }
    'textsize' = { param($s, $n) $n.TextFrame2.TextRange.Font.Size = 20 }
    'bold'     = { param($s, $n) $n.TextFrame2.TextRange.Font.Bold = -1 }
    'reset'    = { param($s, $n) $s.Reset() }
    'hang'     = { param($s, $n) $n.OrgChartLayout = 3 }
    'both'     = { param($s, $n) $n.OrgChartLayout = 2 }
    'down'     = { param($s, $n) $n.ReorderDown() }
    'demote'   = { param($s, $n) $s.AllNodes.Item(5).Demote() }
    'add'      = { param($s, $n) $n.AddNode(2).TextFrame2.TextRange.Text = 'New' }
}
foreach ($name in $targets.Keys) { $steps["to-$name"] = [scriptblock]::Create("param(`$s, `$n) `$s.Layout = `$targets['$name']") }

foreach ($layout in $layouts -split ',') {
    $others = @('default', 'orgChart1', 'hierarchy2', 'process1', 'cycle2', 'vList5', 'radial1' | Where-Object { $_ -ne $layout })
    $changes = @('reverse', 'reverse forward', 'color', 'style', 'color style', 'fill', 'line', 'shadow', 'bevel', 'textfill', 'turn', 'larger', 'smaller', 'textsize', 'bold', 'hang', 'both', 'second', 'link', 'fill second')
    $changes += @($others | ForEach-Object { "to-$_" })
    $changes += @('reverse', 'hang', 'color', 'style', 'fill', 'second', 'link', 'turn', 'larger', 'textsize' | ForEach-Object { "$_ to-$($others[0])"; "$_ to-$($others[1])" })
    $changes += @("to-$($others[0]) to-$layout", "to-$($others[1]) to-$layout", "fill to-$($others[1]) to-$layout", "reverse to-$($others[1]) to-$layout", "larger to-$($others[1]) to-$layout", "turn to-$($others[1]) to-$layout", "hang to-$($others[1]) to-$layout")
    foreach ($format in 'fill', 'line', 'shadow', 'bevel', 'textfill', 'second', 'link', 'turn', 'larger', 'textsize') { $changes += "$format color", "$format style", "$format reverse", "$format down", "$format demote", "$format add", "$format reset" }
    $changes += 'color reset', 'reverse reset', 'hang reset'
    # Only an organization chart hangs its nodes, and only one of these layouts has two shapes for a node.
    if ($layout -ne 'orgChart1') { $changes = @($changes | Where-Object { $_ -notmatch 'hang|both' }) }
    if ($layout -ne 'hierarchy1') { $changes = @($changes | Where-Object { $_ -notmatch 'second' }) }
    $deck = $app.Presentations.Add(-1)
    $list = @()
    foreach ($change in $changes) {
        $slide = $deck.Slides.Add($deck.Slides.Count + 1, 12)
        $smart = $slide.Shapes.AddSmartArt($targets[$layout], 80, 60, 560, 400).SmartArt
        Set-SmartArtOutline $smart '1 Root', '2 A', '3 A1', '2 B', '1 Second'
        $copy = $slide.Duplicate().Item(1)
        $frame = @($copy.Shapes | Where-Object { $_.HasSmartArt })[0]
        $edited = $frame.SmartArt
        $refused = ''
        foreach ($step in $change -split ' ') {
            try { $null = & $steps[$step] $edited $edited.AllNodes.Item(1) $frame } catch { $refused = "$step`: $(($_.Exception.Message -replace '\s+', ' '))"; break }
        }
        $list += [ordered]@{ deck = "smartart-changes-$layout"; slides = @($slide.SlideIndex, $copy.SlideIndex); change = $change; refused = $refused }
    }
    $deck.RemovePersonalInformation = -1
    $deck.SaveAs((Join-Path $out "smartart-changes-$layout.pptx"), 24)
    $deck.Close()
    [IO.File]::WriteAllText((Join-Path $out "changes-$layout.json"), (ConvertTo-Json -Depth 4 -InputObject $list).Replace("`r`n", "`n") + "`n")
    "$layout $($list.Count) changes, $(@($list | Where-Object { $_.refused }).Count) refused"
}
# One list of all layouts, those of an earlier call for the same folder too.
$all = @(foreach ($file in Get-ChildItem -LiteralPath $out -Filter changes-*.json | Sort-Object Name) { Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json | ForEach-Object { $_ } })
[IO.File]::WriteAllText((Join-Path $out "changes.json"), "[`n" + (@($all | ForEach-Object { "  " + (ConvertTo-Json -Depth 4 -Compress -InputObject $_) }) -join ",`n") + "`n]`n")
$window.Saved = -1
$window.Close()
