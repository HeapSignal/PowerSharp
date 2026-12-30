# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Puts comments at known places and reads the positions that PowerPoint writes (T07.16.07): the unit of p188:pos in modern comments, which only Microsoft 365 writes, and of p:pos in
# legacy ones. The report has the attributes of each position beside the points that were asked for.
param($app, [string] $out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$points = @(@(0, 0), @(72, 36), @(300, 200), @(500.5, 100.25))
$deck = $app.Presentations.Add(0)
$slide = $deck.Slides.Add(1, 12)
$shape = $slide.Shapes.AddShape(1, 200, 150, 200, 100)
$shape.TextFrame.TextRange.Text = 'A shape with text'
$number = 0
foreach ($point in $points) {
    $number++
    $comment = $slide.Comments.Add2($point[0], $point[1], 'PowerSharp team', 'PT', "Comment $number", 'None', 'team')
    if ($number -eq 2) { $null = $comment.Replies.Add2($point[0], $point[1], 'PowerSharp team', 'PT', 'Reply', 'None', 'team') }
}
$read = @(foreach ($comment in $slide.Comments) { [ordered]@{ text = $comment.Text; left = $comment.Left; top = $comment.Top } })
$deck.RemovePersonalInformation = -1
$path = Join-Path $out 'comments-positions.pptx'
$deck.SaveAs($path, 24)
$deck.Close()
$positions = @()
$zip = [IO.Compression.ZipFile]::OpenRead($path)
try {
    foreach ($entry in $zip.Entries) {
        if ($entry.FullName -notlike 'ppt/comments/*') { continue }
        $reader = New-Object IO.StreamReader $entry.Open()
        $xml = $reader.ReadToEnd(); $reader.Dispose()
        foreach ($match in [regex]::Matches($xml, '<(\w+):pos x="([^"]*)" y="([^"]*)"')) { $positions += [ordered]@{ part = $entry.FullName; element = $match.Groups[1].Value + ':pos'; x = $match.Groups[2].Value; y = $match.Groups[3].Value } }
        foreach ($match in [regex]::Matches($xml, '<(\w+:\w*(?:Mk|MkLst))\b')) { $positions += [ordered]@{ part = $entry.FullName; element = $match.Groups[1].Value } }
    }
}
finally { $zip.Dispose() }
$isModern = @($positions | Where-Object { $_.part -match 'modern' }).Count -gt 0
[IO.File]::WriteAllText((Join-Path $out 'comments-positions.json'), (ConvertTo-Json -Depth 5 -InputObject ([ordered]@{ build = "$($app.Version).$($app.Build)"; modern = $isModern; asked = $points; read = $read; written = $positions })).Replace("`r`n", "`n") + "`n")
"modern comments: $isModern"
