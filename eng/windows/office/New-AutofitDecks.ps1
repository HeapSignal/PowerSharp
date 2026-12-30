# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Lets PowerPoint shrink text until it fits, with one more line on each slide (T12.25.04, TR-LYT-007), and reads fontScale and lnSpcReduction from the file.
# PowerPoint computes the fit while a window shows the slide, so the deck has one, and each slide is shown before its text comes.
param($app, [string] $out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$total = 0; $scales = @()
foreach ($font in 'Arial', 'Times New Roman') {
    foreach ($spacing in 1.0, 0.9) {
        $deck = $app.Presentations.Add(-1)
        $deck.PageSetup.SlideWidth = 960; $deck.PageSetup.SlideHeight = 540
        foreach ($lines in 1..30) {
            $slide = $deck.Slides.Add($deck.Slides.Count + 1, 12)
            $app.ActiveWindow.View.GotoSlide($slide.SlideIndex)
            $box = $slide.Shapes.AddTextbox(1, 60, 40, 600, 300)
            $frame = $box.TextFrame2
            $frame.AutoSize = 0; $frame.WordWrap = -1; $box.Height = 300
            $frame.AutoSize = 2   # msoAutoSizeTextToFitShape
            $frame.TextRange.Text = 'Line 1'
            $frame.TextRange.Font.Name = $font; $frame.TextRange.Font.Size = 28
            $frame.TextRange.ParagraphFormat.LineRuleWithin = -1; $frame.TextRange.ParagraphFormat.SpaceWithin = $spacing
            for ($i = 2; $i -le $lines; $i++) { $null = $frame.TextRange.InsertAfter("`rLine $i") }
        }
        $name = 'autofit-{0}-{1}' -f ($font -replace ' ', '').ToLowerInvariant(), [int] ($spacing * 100)
        $path = Join-Path $out "$name.pptx"
        $deck.RemovePersonalInformation = -1
        $deck.SaveAs($path, 24)
        $deck.Close()
        $zip = [IO.Compression.ZipFile]::OpenRead($path)
        try {
            foreach ($lines in 1..30) {
                $reader = New-Object IO.StreamReader $zip.GetEntry("ppt/slides/slide$lines.xml").Open()
                $xml = $reader.ReadToEnd(); $reader.Dispose()
                $fit = [regex]::Match($xml, '<a:normAutofit[^>]*>').Value
                $scales += [ordered]@{ deck = $name; lines = $lines; fontScale = [regex]::Match($fit, 'fontScale="(\d+)').Groups[1].Value; lnSpcReduction = [regex]::Match($fit, 'lnSpcReduction="(\d+)').Groups[1].Value }
                if ($fit -match 'fontScale') { $total++ }
            }
        }
        finally { $zip.Dispose() }
    }
}
[IO.File]::WriteAllText((Join-Path $out 'autofit.json'), (ConvertTo-Json -Depth 4 -InputObject ([ordered]@{ build = "$($app.Version).$($app.Build)"; bodies = $scales })).Replace("`r`n", "`n") + "`n")
if ($total -eq 0) { throw 'PowerPoint shrank no text. A person has to type: docs/dev/windows-tasks.md, "Text that shrinks".' }
"$total bodies shrank"
