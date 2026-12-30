# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the edits of SmartArt nodes in PowerPoint (T18.27.03): for each layout a deck whose slides 2n-1 and 2n show the diagram before and after one edit, and nodes.json with the
# tree that the object model reports. The decks hold definitions of PowerPoint and never go into Git.
param($app, [string] $out)
$ErrorActionPreference = 'Stop'

function Read-Nodes($smart) {
    @(foreach ($node in $smart.AllNodes) { [ordered]@{ level = $node.Level; text = $node.TextFrame2.TextRange.Text; hidden = ($node.Hidden -ne 0); type = $node.Type; shapes = @(foreach ($shape in $node.Shapes) { $shape.Name }) } })
}
$edits = [ordered]@{
    'add-after'      = { param($s) $s.AllNodes.Item(2).AddNode(3).TextFrame2.TextRange.Text = 'New' }
    'add-before'     = { param($s) $s.AllNodes.Item(2).AddNode(2).TextFrame2.TextRange.Text = 'New' }
    'add-above'      = { param($s) $s.AllNodes.Item(2).AddNode(4).TextFrame2.TextRange.Text = 'New' }
    'add-below'      = { param($s) $s.AllNodes.Item(2).AddNode(5).TextFrame2.TextRange.Text = 'New' }
    'add-assistant'  = { param($s) $s.AllNodes.Item(1).AddNode(5, 2).TextFrame2.TextRange.Text = 'New' }
    'delete'         = { param($s) $s.AllNodes.Item(2).Delete() }
    'delete-parent'  = { param($s) $s.AllNodes.Item(1).Delete() }
    'promote'        = { param($s) $s.AllNodes.Item(3).Promote() }
    'promote-middle' = { param($s) $s.AllNodes.Item(2).Promote() }
    'demote'         = { param($s) $s.AllNodes.Item(4).Demote() }
    'move-up'        = { param($s) $s.AllNodes.Item(4).ReorderUp() }
    'move-down'      = { param($s) $s.AllNodes.Item(2).ReorderDown() }
    'text'           = { param($s) $s.AllNodes.Item(2).TextFrame2.TextRange.Text = 'Other text' }
}
# PowerPoint has its lists of layouts, colors and styles only while a presentation has a window.
$window = $app.Presentations.Add(-1)
if ($app.SmartArtLayouts.Count -eq 0) { throw 'PowerPoint lists no layouts of SmartArt.' }
$all = @()
foreach ($layout in 'default', 'orgChart1', 'hierarchy2', 'process1', 'cycle2') {
    $definition = $null
    foreach ($one in $app.SmartArtLayouts) { if ($one.Id.EndsWith("/layout/$layout", [StringComparison]::OrdinalIgnoreCase)) { $definition = $one } }
    if (-not $definition) { "$layout is not in this PowerPoint"; continue }
    $deck = $app.Presentations.Add(0)
    foreach ($name in $edits.Keys) {
        $slide = $deck.Slides.Add($deck.Slides.Count + 1, 12)
        $smart = $slide.Shapes.AddSmartArt($definition, 80, 60, 560, 400).SmartArt
        for ($i = $smart.AllNodes.Count; $i -gt 1; $i--) { $smart.AllNodes.Item($i).Delete() }
        # Root, its children A and B, A1 below A, then a second root.
        $root = $smart.AllNodes.Item(1); $root.TextFrame2.TextRange.Text = 'Root'
        $a = $root.AddNode(5); $a.TextFrame2.TextRange.Text = 'A'
        $b = $root.AddNode(5); $b.TextFrame2.TextRange.Text = 'B'
        try { $a.AddNode(5).TextFrame2.TextRange.Text = 'A1'; $root.AddNode(3).TextFrame2.TextRange.Text = 'Second' } catch { }
        $before = Read-Nodes $smart
        $copy = $slide.Duplicate().Item(1)
        $edited = @($copy.Shapes | Where-Object { $_.HasSmartArt })[0].SmartArt
        $refused = ''
        try { & $edits[$name] $edited } catch { $refused = $_.Exception.Message }
        $all += [ordered]@{ layout = $definition.Id; deck = "smartart-edits-$layout"; slides = @($slide.SlideIndex, $copy.SlideIndex); edit = $name; refused = $refused; before = $before; after = (Read-Nodes $edited) }
    }
    $deck.RemovePersonalInformation = -1
    $deck.SaveAs((Join-Path $out "smartart-edits-$layout.pptx"), 24)
    $deck.Close()
}
[IO.File]::WriteAllText((Join-Path $out 'nodes.json'), (ConvertTo-Json -Depth 8 -InputObject $all).Replace("`r`n", "`n") + "`n")
"$($all.Count) edits"
$window.Saved = -1
$window.Close()
