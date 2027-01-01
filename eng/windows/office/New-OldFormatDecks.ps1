# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Decks for the corpora of old formats (T22.26.01, T23.25.01) with what no deck of the corpus has: every layout of PowerPoint 97 to 2003 with its kinds of placeholders, notes, headers and footers.
# Office-Worker.ps1 calls it with the op "script". All texts are made up.
param($app, [string] $Folder)
$ErrorActionPreference = 'Stop'
$null = New-Item -ItemType Directory -Force -Path $Folder

# layouts: a slide for each PpSlideLayout that PowerPoint still makes, with a text in the placeholders that take one.
# layouts-empty: the same with the prompts of the placeholders.
foreach ($name in 'layouts', 'layouts-empty') {
    $deck = $app.Presentations.Add(0)
    try {
        $deck.PageSetup.SlideSize = 1
        foreach ($layout in 1..36) {
            try { $slide = $deck.Slides.Add($deck.Slides.Count + 1, $layout) } catch { continue }
            if ($name -ne 'layouts') { continue }
            foreach ($shape in $slide.Shapes) { if ($shape.HasTextFrame) { $shape.TextFrame.TextRange.Text = "Layout $layout, kind $($shape.PlaceholderFormat.Type)`rSecond line" } }
            $slide.NotesPage.Shapes.Placeholders.Item(2).TextFrame.TextRange.Text = "Notes of layout $layout"
            $marks = $slide.HeadersFooters
            try { $marks.Footer.Visible = -1; $marks.Footer.Text = 'A footer'; $marks.SlideNumber.Visible = -1; $marks.DateAndTime.Visible = -1; $marks.DateAndTime.UseFormat = 0; $marks.DateAndTime.Text = '1 March 2003' } catch { }
        }
        if ($name -eq 'layouts') {
            $deck.HandoutMaster.HeadersFooters.Header.Text = 'A header'
            $deck.NotesMaster.HeadersFooters.Header.Text = 'A header'
        }
        $deck.RemovePersonalInformation = -1
        $deck.SaveAs((Join-Path $Folder "$name.pptx"), 24)
        "$name`: $($deck.Slides.Count) slides"
    }
    finally { $deck.Saved = -1; $deck.Close() }
}
