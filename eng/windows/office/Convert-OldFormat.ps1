# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# One deck of the corpora of old formats (T22.26.01, T23.25.01): saves it in an old format, and makes of an old file the PPTX file and the pictures of PowerPoint.
# Office-Worker.ps1 calls it with the op "script" and gives it Open-Deck, Close-Deck and Export-Page. Old-Formats.ps1 makes the jobs.
#
#   Source, Target, Format   a deck, the file to make of it and its PpSaveAsFileType. Without Source the file Target is there already
#   Converted                the PPTX file that PowerPoint makes of Target
#   Pictures, Width, Only    a folder for slide<n>.png as PowerPoint draws Target, their width, and the numbers of the slides, separated by commas
#
# Writes slides=<n>, and blank=<n> for each picture of one colour of a slide that shows something: PowerPoint can draw nothing while nobody looks at the session, so that picture is deleted.
param($app, [string] $Source, [string] $Target, [int] $Format, [string] $Converted, [string] $Pictures, [int] $Width, [string] $Only)
$ErrorActionPreference = 'Stop'

function Save-Deck([string] $From, [string] $To, [int] $As) {
    $deck = Open-Deck $From 0
    try {
        $deck.RemovePersonalInformation = -1
        $deck.SaveAs($To, $As)
    }
    finally { Close-Deck $deck }
}

# Whether something on the slide itself would be seen: an empty placeholder is not.
function Test-ShowsSomething($Slide) {
    foreach ($shape in $Slide.Shapes) {
        if (-not $shape.Visible) { continue }
        if ($shape.Type -ne 14 -or ($shape.HasTextFrame -and $shape.TextFrame.HasText)) { return $true }
    }
    $false
}

foreach ($path in @($Target, $Converted) + @(if ($Only) { Join-Path $Pictures 'x' })) { $null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path) }
if ($Source) { Save-Deck $Source $Target $Format }
Save-Deck $Target $Converted 24
$deck = Open-Deck $Target -1
try {
    $numbers = @($Only -split ',' | Where-Object { $_ } | ForEach-Object { [int] $_ } | Where-Object { $_ -le $deck.Slides.Count })
    $height = [int] [Math]::Round($Width * $deck.PageSetup.SlideHeight / $deck.PageSetup.SlideWidth, [MidpointRounding]::AwayFromZero)
    foreach ($number in $numbers) {
        $picture = Join-Path $Pictures "slide$number.png"
        Export-Page $deck.Slides.Item($number) $picture $Width $height 4
        if ((Test-OneColour $picture) -and (Test-ShowsSomething $deck.Slides.Item($number))) {
            Remove-Item -LiteralPath $picture
            "blank=$number"
        }
    }
    "slides=$($deck.Slides.Count)"
}
finally { Close-Deck $deck }
