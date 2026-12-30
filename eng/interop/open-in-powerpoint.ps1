# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Opens every file of a folder in PowerPoint (T22.26.03, T23.22.03) and ends with an error when PowerPoint refuses one:
#
#   eng/reference-runner/Invoke-PowerPoint.ps1 -ScriptPath eng/interop/open-in-powerpoint.ps1 -ArgumentList artifacts/odp/corpus -TimeoutSeconds 600
#
# PowerPoint can open an ODP file and drop shapes without a word, so for ODP files the shapes on each slide are counted, too. $AllowedLoss names the
# decks whose loss is known: "<part of the file name>=<number of shapes>", separated by semicolons.
param([Parameter(Mandatory)]$Application, [Parameter(Mandatory)][string]$Folder, [string]$AllowedLoss = '')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$draw = 'urn:oasis:names:tc:opendocument:xmlns:drawing:1.0'

function Get-OdpShapeCount([string]$path) {
    $zip = [System.IO.Compression.ZipFile]::OpenRead($path)
    try {
        $stream = $zip.GetEntry('content.xml').Open()
        try { $xml = [xml]::new(); $xml.Load($stream) } finally { $stream.Dispose() }
    }
    finally { $zip.Dispose() }
    foreach ($page in $xml.GetElementsByTagName('page', $draw)) {
        @($page.ChildNodes | Where-Object NamespaceURI -EQ $draw).Count
    }
}

$allowed = @{}
foreach ($entry in $AllowedLoss -split ';' | Where-Object { $_ }) { $name, $count = $entry -split '='; $allowed[$name] = [int]$count }
$files = @(Get-ChildItem -LiteralPath $Folder -File | Where-Object Extension -In '.pptx', '.ppt', '.odp' | Sort-Object Name)
if ($files.Count -eq 0) { throw "No file in $Folder." }
$errors = @()
foreach ($file in $files) {
    try { $presentation = $Application.Presentations.Open2007($file.FullName, -1, 0, 0, 0) }
    catch { $errors += "refused: $($file.Name): $($_.Exception.Message -replace '\s+', ' ')"; continue }
    try {
        if ($file.Extension -ne '.odp') { continue }
        $lost = 0
        $index = 0
        foreach ($count in Get-OdpShapeCount $file.FullName) {
            $index++
            $present = if ($index -le $presentation.Slides.Count) { $presentation.Slides.Item($index).Shapes.Count } else { 0 }
            $lost += [Math]::Max($count - $present, 0)
        }
        $known = @($allowed.Keys | Where-Object { $file.Name.Contains($_) } | ForEach-Object { $allowed[$_] }) + 0 | Measure-Object -Maximum
        if ($lost -gt $known.Maximum) { $errors += "lost $lost shapes: $($file.Name)" }
    }
    finally { $presentation.Close(); $presentation = $null }
}
if ($errors.Count -gt 0) { throw "PowerPoint did not take $($errors.Count) of $($files.Count) files:`n$($errors -join "`n")" }
"PowerPoint opened $($files.Count) files."