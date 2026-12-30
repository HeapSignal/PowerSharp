# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Reads the scales of the axes of every chart of the decks in a folder through the object model (T17.07.01): unlike a PDF file, it also tells what is automatic, and the minor unit.
param($app, [string] $folder, [string] $report)
$ErrorActionPreference = 'Stop'
$rows = @()
foreach ($file in Get-ChildItem -LiteralPath $folder -Filter *.pptx | Sort-Object Name) {
    $deck = $app.Presentations.Open2007($file.FullName, -1, 0, 0, 0)
    try {
        foreach ($slide in $deck.Slides) {
            foreach ($shape in $slide.Shapes) {
                if (-not $shape.HasChart) { continue }
                foreach ($kind in 1, 2) {
                    foreach ($group in 1, 2) {
                        try { if (-not $shape.Chart.HasAxis($kind, $group)) { continue }; $axis = $shape.Chart.Axes($kind, $group) } catch { continue }
                        $row = [ordered]@{ deck = $file.BaseName; slide = $slide.SlideIndex; axis = $(if ($kind -eq 1) { 'category' } else { 'value' }); group = $group }
                        # An axis of categories refuses the scale, and only an axis of dates has the units of time.
                        foreach ($name in 'MinimumScale', 'MaximumScale', 'MajorUnit', 'MinorUnit', 'MinimumScaleIsAuto', 'MaximumScaleIsAuto', 'MajorUnitIsAuto', 'MinorUnitIsAuto', 'BaseUnit', 'MajorUnitScale', 'MinorUnitScale', 'CategoryType') {
                            try { $value = $axis.$name; if ($null -ne $value) { $row[$name] = $value } } catch { }
                        }
                        if ($row.Contains('MaximumScale')) { $rows += $row }
                    }
                }
            }
        }
    }
    finally { $deck.Saved = -1; $deck.Close() }
}
$text = ConvertTo-Json -Depth 4 -InputObject ([ordered]@{ producer = "PowerPoint $($app.Version) build $($app.Build) for Windows, read through the object model"; axes = $rows })
[IO.File]::WriteAllText($report, $text.Replace("`r`n", "`n") + "`n")
"$($rows.Count) axes"
