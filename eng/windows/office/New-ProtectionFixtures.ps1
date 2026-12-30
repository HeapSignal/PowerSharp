# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes a deck with each form of write protection that the object model sets (T32.15.01). The password is a made-up test value.
param($app, [string] $out)
$ErrorActionPreference = 'Stop'
$cases = [ordered]@{
    'write-password'        = { param($deck) $deck.WritePassword = 'PowerSharp-Test-Write-1' }
    'both-passwords'        = { param($deck) $deck.Password = 'PowerSharp-Test-Open-1'; $deck.WritePassword = 'PowerSharp-Test-Write-1' }
    'read-only-recommended' = { param($deck) $deck.ReadOnlyRecommended = -1 }
    'marked-final'          = { param($deck) $deck.Final = $true }
}
$report = @()
foreach ($format in @(@('pptx', 24), @('ppt', 1))) {
    foreach ($name in $cases.Keys) {
        $deck = $app.Presentations.Add(0)
        $slide = $deck.Slides.Add(1, 11)
        $slide.Shapes.Item(1).TextFrame.TextRange.Text = 'PowerSharp protection fixture'
        $deck.RemovePersonalInformation = -1
        $problem = ''
        $path = Join-Path $out "$name.$($format[0])"
        try {
            if ($name -eq 'marked-final') { $deck.SaveAs($path, $format[1]); & $cases[$name] $deck; $deck.Save() }
            else { & $cases[$name] $deck; $deck.SaveAs($path, $format[1]) }
        }
        catch { $problem = $_.Exception.Message }
        try { $deck.Saved = -1 } catch { }   # a deck that is marked as final refuses it, and has nothing to save
        $deck.Close()
        $report += [ordered]@{ file = "$name.$($format[0])"; problem = $problem }
        "$name.$($format[0]) $problem"
    }
}
[IO.File]::WriteAllText((Join-Path $out 'protection.json'), (ConvertTo-Json -Depth 3 -InputObject ([ordered]@{ build = "$($app.Version).$($app.Build)"; writePassword = 'PowerSharp-Test-Write-1'; openPassword = 'PowerSharp-Test-Open-1'; files = $report })).Replace("`r`n", "`n") + "`n")
