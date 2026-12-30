# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Saves shapes, text, a table, a chart and a slide as EMF and WMF, as "Save as Picture" does (T14.26.02, TR-IMG-010): powerpoint-<name>.emf and .wmf in the output folder.
param($app, [string] $out)
$ErrorActionPreference = 'Stop'
$deck = $app.Presentations.Add(0)
$deck.PageSetup.SlideWidth = 960; $deck.PageSetup.SlideHeight = 540
$slide = $deck.Slides.Add(1, 12)
$shapes = [ordered]@{}
$star = $slide.Shapes.AddShape(92, 20, 20, 160, 160); $star.TextFrame2.TextRange.Text = 'Star'; $shapes.star = $star
$gradient = $slide.Shapes.AddShape(5, 200, 20, 200, 120); $gradient.Fill.TwoColorGradient(1, 1); $gradient.Line.Weight = 4; $gradient.Line.DashStyle = 4; $shapes.gradient = $gradient
$text = $slide.Shapes.AddTextbox(1, 420, 20, 260, 120); $text.TextFrame2.TextRange.Text = "Plain and bold text`rwith a second line"; $text.TextFrame2.TextRange.Font.Name = 'Arial'
$text.TextFrame2.TextRange.Words(3).Font.Bold = -1; $shapes.text = $text
$curve = $slide.Shapes.BuildFreeform(1, 40, 300); $curve.AddNodes(1, 1, 100, 220, 180, 400, 240, 300); $curve.AddNodes(0, 0, 40, 300)
$shape = $curve.ConvertToShape(); $shape.Fill.ForeColor.RGB = 0x2878D0; $shape.Fill.Transparency = 0.4; $shapes.curve = $shape
$table = $slide.Shapes.AddTable(2, 3, 300, 240, 260, 80); $table.Table.Cell(1, 1).Shape.TextFrame2.TextRange.Text = 'Cell'; $shapes.table = $table
foreach ($name in $shapes.Keys) {
    foreach ($format in @{ kind = 'emf'; number = 5 }, @{ kind = 'wmf'; number = 4 }) {
        try { $shapes[$name].Export((Join-Path $out "powerpoint-$name.$($format.kind)"), $format.number); "powerpoint-$name.$($format.kind)" }
        catch { "powerpoint-$name.$($format.kind): $($_.Exception.Message)" }
    }
}
foreach ($kind in 'emf', 'wmf') { $slide.Export((Join-Path $out "powerpoint-slide.$kind"), $kind.ToUpperInvariant()) }
$deck.Saved = -1
$deck.Close()
