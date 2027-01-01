# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Writes small sound and film files for New-MediaDecks.ps1 (T15.21.01): SampleMedia.cs writes tone.wav, tone.aiff, tune.mid, film.avi, film.mpg and silence.ogg field by field, and the
# encoders of Windows make tone.mp3, .m4a, .wma and .flac and film.mp4, .wmv and .mov from them. Nothing is recorded: the sound is a computed tone or silence, the film a moving bar.
# Windows PowerShell 5.1 only, which can call the Windows Runtime: powershell -File New-SampleMedia.ps1 C:\out
param($out)
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'SampleMedia.cs')))
$made = [ordered]@{ 'tone.wav' = 'Wave'; 'tone.aiff' = 'Aiff'; 'tune.mid' = 'Midi'; 'film.avi' = 'Avi'; 'film.mpg' = 'Mpeg'; 'silence.ogg' = 'Ogg' }
foreach ($name in $made.Keys) { [IO.File]::WriteAllBytes("$out\$name", [SampleMedia]::($made[$name])()) }

Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Storage.StorageFolder, Windows.Storage, ContentType = WindowsRuntime]
$null = [Windows.Storage.StorageFile, Windows.Storage, ContentType = WindowsRuntime]
$null = [Windows.Media.Transcoding.MediaTranscoder, Windows.Media, ContentType = WindowsRuntime]
$profiles = [Windows.Media.MediaProperties.MediaEncodingProfile, Windows.Media, ContentType = WindowsRuntime]
$tasks = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 }
function Wait-For($operation, $kind, $type) {
    $task = @($tasks | Where-Object { $_.GetParameters()[0].ParameterType.Name -eq $kind })[0].MakeGenericMethod($type).Invoke($null, @($operation))
    if (-not $task.Wait(30000)) { throw 'The encoder did not end.' }
    if ($kind -notlike '*Action*') { $task.Result }
}
function Wait-Result($operation, $type) { Wait-For $operation 'IAsyncOperation`1' $type }

$folder = Wait-Result ([Windows.Storage.StorageFolder]::GetFolderFromPathAsync($out)) ([Windows.Storage.StorageFolder])
$sound = [Windows.Media.MediaProperties.AudioEncodingQuality]::Medium; $film = [Windows.Media.MediaProperties.VideoEncodingQuality]::Qvga
$targets = [ordered]@{
    'tone.mp3' = $profiles::CreateMp3($sound); 'tone.m4a' = $profiles::CreateM4a($sound); 'tone.wma' = $profiles::CreateWma($sound); 'tone.flac' = $profiles::CreateFlac($sound)
    'film.mp4' = $profiles::CreateMp4($film); 'film.wmv' = $profiles::CreateWmv($film)
}
foreach ($name in $targets.Keys) {
    $source = if ($name -like 'tone*') { 'tone.wav' } else { 'film.avi' }
    $from = Wait-Result ([Windows.Storage.StorageFile]::GetFileFromPathAsync("$out\$source")) ([Windows.Storage.StorageFile])
    $to = Wait-Result ($folder.CreateFileAsync($name, [Windows.Storage.CreationCollisionOption]::ReplaceExisting)) ([Windows.Storage.StorageFile])
    $plan = Wait-Result ((New-Object Windows.Media.Transcoding.MediaTranscoder).PrepareFileTranscodeAsync($from, $to, $targets[$name])) ([Windows.Media.Transcoding.PrepareTranscodeResult])
    if (-not $plan.CanTranscode) { "$name`: this Windows cannot encode it ($($plan.FailureReason))."; continue }
    Wait-For ($plan.TranscodeAsync()) 'IAsyncActionWithProgress`1' ([double])
}

# QuickTime is the same box structure with a brand of its own.
$data = [IO.File]::ReadAllBytes("$out\film.mp4")
if ($data.Length) {
    $brands = [BitConverter]::ToInt32($data[3..0], 0)
    for ($i = 8; $i -lt $brands; $i += 4) { if ($i -ne 12) { [Text.Encoding]::ASCII.GetBytes('qt  ').CopyTo($data, $i) } }
    [IO.File]::WriteAllBytes("$out\film.mov", $data)
}
Get-ChildItem -LiteralPath $out | ForEach-Object { '{0,-12} {1,9}' -f $_.Name, $_.Length }
