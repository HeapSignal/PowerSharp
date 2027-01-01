# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes legacy, threaded legacy and modern comment decks with PowerPoint (TR-DOM-005, TR-DOM-012). The first comment of each is placed at 72 pt, 36 pt.
# Run through a script that passes a PowerPoint Application and an output folder: & make.ps1 $app $out
# The decks stay out of git (FR-TST-040); add them to the corpus with the manual tag feature:fixture-comment.
# Modern (p188) comments need PowerPoint for Microsoft 365. Its object model writes legacy comments into a new deck, and modern ones into a deck that already has one. So the script puts
# comments on a shape, on words, on a table and on a connector into the file of the second slide, which the object model cannot do either: it always anchors to the slide. PowerPoint then
# opens the deck, adds the comments of the first slide and saves everything again. The output says where PowerPoint sees each comment, in points.
param($app, $out)

$p = $app.Presentations.Add(0)
$s = $p.Slides.Add(1, 12)
[void]$s.Comments.Add(72, 36, 'PowerSharp team', 'PT', 'At 72 by 36 points')
[void]$s.Comments.Add(300, 200, 'PowerSharp team', 'PT', "Two`rlines")
$p.RemovePersonalInformation = -1
$p.SaveAs("$out\comments-legacy.pptx", 24)
$p.Close()

$p = $app.Presentations.Add(0)
$s = $p.Slides.Add(1, 12)
try {
    $c = $s.Comments.Add2(72, 36, 'PowerSharp team', 'PT', 'Parent', 'None', 'team')
    [void]$c.Replies.Add2(72, 36, 'PowerSharp team', 'PT', 'First reply', 'None', 'team')
    [void]$c.Replies.Add2(72, 36, 'PowerSharp team', 'PT', 'Second reply', 'None', 'team')
    $p.RemovePersonalInformation = -1
    $p.SaveAs("$out\comments-threaded-legacy.pptx", 24)
}
catch { "threaded: $($_.Exception.Message)" }
$p.Close()

Add-Type -AssemblyName System.IO.Compression.FileSystem
$p = $app.Presentations.Add(0)
$null = $p.Slides.Add(1, 12)
$s = $p.Slides.Add(2, 12)
$b = $s.Shapes.AddShape(1, 200, 150, 200, 100); $b.Name = 'Box'; $b.TextFrame.TextRange.Text = 'A shape with text'
$t = $s.Shapes.AddTable(2, 2, 500, 300, 300, 100); $t.Name = 'Table'
$l = $s.Shapes.AddConnector(1, 100, 400, 300, 450); $l.Name = 'Line'
$p.RemovePersonalInformation = -1
$p.SaveAs("$out\comments-modern.pptx", 24)
$p.Close()
$zip = [IO.Compression.ZipFile]::Open("$out\comments-modern.pptx", 'Update')
try {
    function Read-Part($name) { $r = New-Object IO.StreamReader $zip.GetEntry($name).Open(); try { $r.ReadToEnd() } finally { $r.Dispose() } }
    function Write-Part($name, $text) {
        $e = $zip.GetEntry($name); if ($e) { $e.Delete() }
        $w = New-Object IO.StreamWriter ($zip.CreateEntry($name).Open()), (New-Object Text.UTF8Encoding $false); try { $w.Write($text) } finally { $w.Dispose() }
    }
    $slide = [xml](Read-Part 'ppt/slides/slide2.xml')
    $id = @{}; $creation = @{}
    foreach ($e in $slide.SelectNodes('//*[local-name()="cNvPr"]')) { $c = $e.SelectSingleNode('.//*[local-name()="creationId"]'); if ($c) { $id[$e.name] = $e.id; $creation[$e.name] = $c.id } }
    $slideId = $slide.SelectSingleNode('//*[local-name()="cSld"]/*[local-name()="extLst"]//*[local-name()="creationId"]').val
    $ns = 'xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:p188="http://schemas.microsoft.com/office/powerpoint/2018/8/main"'
    $mk = 'xmlns:pc="http://schemas.microsoft.com/office/powerpoint/2013/main/command" xmlns:ac="http://schemas.microsoft.com/office/drawing/2013/main/command"'
    $author = '{11111111-2222-4333-8444-555555555555}'; $head = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
    $script:number = 0
    function New-Comment($text, $list, $mark, $name, $range, $position, $attributes) {
        $script:number++
        "<p188:cm id=`"{11111111-2222-4333-8444-66666666666$($script:number)}`" authorId=`"$author`"$attributes created=`"2026-12-31T12:00:00.000`"><ac:$list $mk><pc:docMk/><pc:sldMk cId=`"$slideId`" sldId=`"257`"/><ac:$mark id=`"$($id[$name])`" creationId=`"$($creation[$name])`"/>$range</ac:$list>$position" +
            "<p188:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=`"en-US`"/><a:t>$text</a:t></a:r></a:p></p188:txBody></p188:cm>"
    }
    $at = '<p188:pos x="254000" y="127000"/>'
    $all = (New-Comment 'On the shape' 'deMkLst' 'spMk' 'Box' '' $at '') + (New-Comment 'On words' 'txMkLst' 'spMk' 'Box' '<ac:txMk cp="2" len="5"/>' $at '') +
        (New-Comment 'On the table' 'deMkLst' 'graphicFrameMk' 'Table' '' $at '') + (New-Comment 'On the line' 'deMkLst' 'cxnSpMk' 'Line' '' $at '') +
        (New-Comment 'Without a position' 'deMkLst' 'spMk' 'Box' '' '' '') + (New-Comment 'Resolved' 'deMkLst' 'spMk' 'Box' '' $at ' status="resolved"')
    Write-Part 'ppt/authors.xml' "$head<p188:authorLst $ns><p188:author id=`"$author`" name=`"PowerSharp team`" initials=`"PT`" userId=`"team`" providerId=`"None`"/></p188:authorLst>"
    Write-Part 'ppt/comments/modernComment_101_0.xml' "$head<p188:cmLst $ns>$all</p188:cmLst>"
    Write-Part '[Content_Types].xml' ((Read-Part '[Content_Types].xml') -replace '</Types>', '<Override PartName="/ppt/authors.xml" ContentType="application/vnd.ms-powerpoint.authors+xml"/><Override PartName="/ppt/comments/modernComment_101_0.xml" ContentType="application/vnd.ms-powerpoint.comments+xml"/></Types>')
    Write-Part 'ppt/_rels/presentation.xml.rels' ((Read-Part 'ppt/_rels/presentation.xml.rels') -replace '</Relationships>', '<Relationship Id="rIdAuthors" Type="http://schemas.microsoft.com/office/2018/10/relationships/authors" Target="authors.xml"/></Relationships>')
    Write-Part 'ppt/slides/_rels/slide2.xml.rels' ((Read-Part 'ppt/slides/_rels/slide2.xml.rels') -replace '</Relationships>', '<Relationship Id="rIdComments" Type="http://schemas.microsoft.com/office/2018/10/relationships/comments" Target="../comments/modernComment_101_0.xml"/></Relationships>')
}
finally { $zip.Dispose() }
$p = $app.Presentations.Open2007("$out\comments-modern.pptx", 0, 0, 0, 0)
try {
    $s = $p.Slides(1)
    $c = $s.Comments.Add2(72, 36, 'PowerSharp team', 'PT', 'Parent', 'None', 'team')
    [void]$c.Replies.Add2(72, 36, 'PowerSharp team', 'PT', 'First reply', 'None', 'team')
    [void]$c.Replies.Add2(72, 36, 'PowerSharp team', 'PT', 'Second reply', 'None', 'team')
    foreach ($point in @(0, 0), @(300, 200), @(500.5, 100.25)) { [void]$s.Comments.Add2($point[0], $point[1], 'PowerSharp team', 'PT', "At $($point -join ' by ') points", 'None', 'team') }
    foreach ($s in $p.Slides) { foreach ($c in $s.Comments) { "modern: slide $($s.SlideIndex), $($c.Text): $($c.Left) $($c.Top)" } }
    $p.RemovePersonalInformation = -1
    $p.Save()
}
catch { "modern: $($_.Exception.Message)" }
finally { $p.Saved = -1; $p.Close() }
