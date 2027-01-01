# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the decks of corpus/fixtures/comments/New-CommentDecks.ps1 and reads the positions that PowerPoint writes (T07.16.07, TR-DOM-012): EMU from the corner of the slide or of the anchored
# object in p188:pos of modern comments, eighths of a point in p:pos of legacy ones. The report has each position beside the point at which the object model sees the comment.
param($app, [string] $out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$null = & (Join-Path $PSScriptRoot '..\..\..\corpus\fixtures\comments\New-CommentDecks.ps1') $app $out
$comments = @(foreach ($name in 'comments-legacy', 'comments-threaded-legacy', 'comments-modern') {
    $path = Join-Path $out "$name.pptx"
    $written = @{}
    $zip = [IO.Compression.ZipFile]::OpenRead($path)
    try {
        foreach ($entry in $zip.Entries) {
            if ($entry.FullName -notlike 'ppt/comments/*') { continue }
            $reader = New-Object IO.StreamReader $entry.Open(); $xml = [xml]$reader.ReadToEnd(); $reader.Dispose()
            foreach ($comment in $xml.SelectNodes('/*/*[local-name()="cm"]')) {
                $position = $comment.SelectSingleNode('*[local-name()="pos"]'); $anchor = $comment.SelectSingleNode('*[substring(local-name(), string-length(local-name()) - 4) = "MkLst"]')
                $text = ($comment.SelectNodes('*[local-name()="text"] | *[local-name()="txBody"]//*[local-name()="t"]') | ForEach-Object { $_.InnerText }) -join ''
                $written[($text -replace '\s', '')] = [ordered]@{ element = $(if ($position) { $position.Name } else { $null }); x = $(if ($position) { $position.x } else { $null }); y = $(if ($position) { $position.y } else { $null }); anchor = $(if ($anchor) { $anchor.LastChild.Name } else { $null }) }
            }
        }
    }
    finally { $zip.Dispose() }
    $deck = $app.Presentations.Open2007($path, -1, 0, 0, 0)
    try { foreach ($slide in $deck.Slides) { foreach ($comment in $slide.Comments) { [ordered]@{ deck = $name; slide = $slide.SlideIndex; text = $comment.Text; left = $comment.Left; top = $comment.Top; written = $written[($comment.Text -replace '\s', '')] } } } }
    finally { $deck.Saved = -1; $deck.Close() }
})
$isModern = @($comments | Where-Object { $_.written.element -eq 'p188:pos' }).Count -gt 0
[IO.File]::WriteAllText((Join-Path $out 'comments-positions.json'), (ConvertTo-Json -Depth 5 -InputObject ([ordered]@{ build = "$($app.Version).$($app.Build)"; modern = $isModern; comments = $comments })).Replace("`r`n", "`n") + "`n")
"modern comments: $isModern"
