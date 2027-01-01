# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the decks of T15.21.01 that PowerPoint for Microsoft 365 on Windows writes itself, one for each name: narration, cameo, captions, controls, containers.
# The sounds and films come from New-SampleMedia.ps1: a computed tone, silence and a moving bar. Nothing is recorded, no camera is used, and the clipboard is not touched.
# Run through a script that passes a PowerPoint Application, the folder of the samples and an output folder: & New-MediaDecks.ps1 $app C:\samples C:\out captions
# The decks stay out of git (FR-TST-040).
param($app, $samples, $out, $name)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $out) -or -not (Test-Path -LiteralPath $samples)) { throw 'The folder of the samples or of the output is missing.' }
$app.Visible = -1
$p = $app.Presentations.Add(-1); $p.RemovePersonalInformation = -1
function Add-Slide($title) { $s = $p.Slides.Add($p.Slides.Count + 1, 11); $s.Shapes(1).TextFrame.TextRange.Text = $title; $s }

# The object model has no member for captions. The command of the Playback tab asks for a file, and a second process fills in that dialog, which belongs to this script:
# it writes the path into the name box and presses the button, and touches no other window.
$choose = @'
param([int]$process, $path)
Add-Type -Name Dialog -Namespace PowerSharp -UsingNamespace System.Text -MemberDefinition '
public delegate bool Each(IntPtr h, IntPtr l);
[DllImport("user32.dll")] static extern bool EnumWindows(Each e, IntPtr l);
[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
[DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
[DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr h, int id);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, string l);
[DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
static string Text(IntPtr h) { var s = new StringBuilder(260); GetWindowText(h, s, 260); return s.ToString(); }
public static IntPtr Find(int process, string title) { IntPtr r = IntPtr.Zero; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == process && IsWindowVisible(h) && Text(h) == title) { r = h; return false; } return true; }, IntPtr.Zero); return r; }
public static bool Fill(IntPtr d, string path) { IntPtr n = GetDlgItem(d, 1148), b = GetDlgItem(d, 1); if (n == IntPtr.Zero || b == IntPtr.Zero) return false; SendMessage(n, 0x000C, IntPtr.Zero, path); System.Threading.Thread.Sleep(400); PostMessage(b, 0x00F5, IntPtr.Zero, IntPtr.Zero); return true; }'
for ($i = 0; $i -lt 40; $i++) { Start-Sleep -Milliseconds 400; $d = [PowerSharp.Dialog]::Find($process, 'Insert Captions'); if ($d -ne [IntPtr]::Zero) { Start-Sleep -Milliseconds 800; if ([PowerSharp.Dialog]::Fill($d, $path)) { exit 0 } } }
exit 1
'@

function Add-Captions($slide, $shape, $file) {
    $id = @(Get-CimInstance Win32_Process -Filter "Name = 'POWERPNT.EXE'" | ForEach-Object { Get-Process -Id $_.ProcessId } | Where-Object { $_.MainWindowHandle -eq $app.HWND })[0].Id
    $app.Activate(); $app.ActiveWindow.View.GotoSlide($slide.SlideIndex); $shape.Select(); Start-Sleep 2
    if (-not $app.CommandBars.GetEnabledMso('InsertClosedCaption')) { throw 'PowerPoint does not offer captions for this film.' }
    $script = Join-Path $env:TEMP 'powersharp-captions.ps1'; Set-Content -LiteralPath $script -Value $choose
    try {
        $helper = Start-Process powershell.exe -WindowStyle Hidden -PassThru -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$script`" $id `"$file`""; $null = $helper.Handle
        $app.CommandBars.ExecuteMso('InsertClosedCaption')
        if (-not $helper.WaitForExit(25000) -or $helper.ExitCode) { throw 'The dialog for the captions did not come.' }
        Start-Sleep 2
    }
    finally { Remove-Item -LiteralPath $script }
}

try {
    switch ($name) {
        'narration' {
            # PowerPoint marks a sound in the timing (p:audio@isNarration) and a film in its properties (p15:isNarration).
            $x = (Add-Slide 'A sound as narration').Shapes.AddMediaObject2("$samples\tone.m4a", 0, -1, 600, 300); $x.Name = 'Narration'; $x.IsNarration = -1
            $x = (Add-Slide 'A film as narration').Shapes.AddMediaObject2("$samples\film.mp4", 0, -1, 500, 250, 320, 180); $x.Name = 'Presenter'; $x.IsNarration = -1
            $null = (Add-Slide 'A sound that is no narration').Shapes.AddMediaObject2("$samples\tone.m4a", 0, -1, 600, 300)
        }
        'cameo' {
            # Placeholder type 19 is ppPlaceholderCameo. It stays empty.
            $l = $p.SlideMaster.CustomLayouts.Add(1); $l.Name = 'Camera'; $null = $l.Shapes.AddPlaceholder(19, 600, 250, 240, 240)
            $s = $p.Slides.AddSlide(1, $l); $s.Shapes(1).TextFrame.TextRange.Text = 'An empty place for the camera'
        }
        'captions' {
            foreach ($t in @('en', "00:00.000 --> 00:01.000`nA bar moves to the right.`n`n00:01.000 --> 00:02.000`nThe film has no sound."), @('de', "00:00.000 --> 00:02.000`nEin Balken l$([char]0xE4)uft nach rechts.")) {
                [IO.File]::WriteAllText("$samples\captions.$($t[0]).vtt", "WEBVTT`n`n$($t[1])`n")
            }
            $s = Add-Slide 'One track of captions'; $x = $s.Shapes.AddMediaObject2("$samples\film.mp4", 0, -1, 300, 180, 320, 180); Add-Captions $s $x "$samples\captions.en.vtt"
            $s = Add-Slide 'Two tracks of captions'; $x = $s.Shapes.AddMediaObject2("$samples\film.mp4", 0, -1, 300, 180, 320, 180); foreach ($t in 'en', 'de') { Add-Captions $s $x "$samples\captions.$t.vtt" }
        }
        'controls' {
            # Controls that Office installs (FM20.DLL and MSCOMCTL.OCX). The first keep their state in a storage, the others in a property bag.
            $objects = @{}
            foreach ($k in 'Forms.CommandButton.1', 'Forms.CheckBox.1', 'Forms.TextBox.1', 'MSComctlLib.Slider.2', 'MSComctlLib.TreeCtrl.2', 'MSComctlLib.ListViewCtrl.2', 'MSComctlLib.SBarCtrl.2') {
                $s = Add-Slide $k; $app.ActiveWindow.View.GotoSlide($s.SlideIndex); $objects[$k] = $s.Shapes.AddOLEObject(100, 200, 260, 80, $k, '', 0)
            }
            $objects['Forms.CommandButton.1'].OLEFormat.Object.Caption = 'Go'; $objects['Forms.CheckBox.1'].OLEFormat.Object.Caption = 'Agree'; $objects['Forms.TextBox.1'].OLEFormat.Object.Text = 'Words'
            $o = $objects['MSComctlLib.Slider.2'].OLEFormat.Object; $o.Max = 50; $o.TickFrequency = 5
            # The font is a copy until it is given back, and the bag holds only what differs from the default.
            foreach ($k in 'MSComctlLib.TreeCtrl.2', 'MSComctlLib.ListViewCtrl.2') { $o = $objects[$k].OLEFormat.Object; $f = $o.Font; $f.Name = 'Georgia'; $f.Size = 14; $o.Font = $f }
        }
        'containers' {
            # PowerPoint keeps these as they are. It turns AVI, WMV, WMA and FLAC into MP4 and M4A, and refuses MPG, OGG, AIFF and MIDI.
            foreach ($f in 'film.mp4', 'film.mov', 'tone.mp3', 'tone.wav', 'tone.m4a') { $null = (Add-Slide $f).Shapes.AddMediaObject2("$samples\$f", 0, -1, 300, 200) }
        }
        default { throw "There is no deck $name." }
    }

    $p.SaveAs("$out\powerpoint-media-$name.pptx", 24)
    "$name`: $($p.Slides.Count) slides"
}
finally { $p.Saved = -1; $p.Close() }
