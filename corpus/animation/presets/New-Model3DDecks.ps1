# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes animations-model3d-<effect>.pptx with PowerPoint for Microsoft 365 on Windows (T20.15.07): a slide for each combination of the
# direction with the intensity or amount of an effect of 3D models, around both centers, named for
# example arrive-right-moderate-viewcenter. The model is a box that this script writes. See README.md.
# Run through a script that passes a PowerPoint Application, an output folder and one of arrive, turntable, swing, jump, leave: & make.ps1 $app $out arrive
#
# The object model adds the effects (MsoAnimEffect 151 Arrive, 152 Turntable, 153 Swing, 154 Jump & Turn; Arrive with Exit is Leave), but refuses every option: EffectParameters.Direction,
# Amount and Size answer "Invalid request". So the script chooses them in the menu Effect Options of the ribbon, with UI Automation and without the mouse. The window must be there, in English.
# The decks stay out of git (FR-TST-040); add them to the corpus with the manual tag feature:fixture-animation-presets.
param($app, $out, $effect, $limit = 85)
if (-not $out -or -not (Test-Path -LiteralPath $out)) { throw 'The output folder is missing.' }
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$element = [System.Windows.Automation.AutomationElement]; $scope = [System.Windows.Automation.TreeScope]; $type = [System.Windows.Automation.ControlType]
$selection = [System.Windows.Automation.SelectionItemPattern]::Pattern; $expand = [System.Windows.Automation.ExpandCollapsePattern]::Pattern; $invoke = [System.Windows.Automation.InvokePattern]::Pattern
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
$axis = 'Rotation Axis'
$clock = [Diagnostics.Stopwatch]::StartNew()

# A box of 2 by 1 by 1 in one color, as binary glTF.
function New-Box($path) {
  $points = New-Object IO.MemoryStream; $normals = New-Object IO.MemoryStream; $corners = New-Object IO.MemoryStream
  $p = New-Object IO.BinaryWriter $points; $n = New-Object IO.BinaryWriter $normals; $c = New-Object IO.BinaryWriter $corners
  $first = 0
  foreach ($f in @(1, 0, 0), @(-1, 0, 0), @(0, 1, 0), @(0, -1, 0), @(0, 0, 1), @(0, 0, -1)) {
    $a = @($f[1], $f[2], $f[0])
    $b = @(($f[1] * $a[2] - $f[2] * $a[1]), ($f[2] * $a[0] - $f[0] * $a[2]), ($f[0] * $a[1] - $f[1] * $a[0]))
    foreach ($s in @(-1, -1), @(1, -1), @(1, 1), @(-1, 1)) {
      for ($i = 0; $i -lt 3; $i++) { $p.Write([single](($f[$i] + $s[0] * $a[$i] + $s[1] * $b[$i]) * $(if ($i) { 0.5 } else { 1 }))); $n.Write([single]$f[$i]) }
    }
    foreach ($i in 0, 1, 2, 0, 2, 3) { $c.Write([uint16]($first + $i)) }
    $first += 4
  }
  $data = $points.ToArray() + $normals.ToArray() + $corners.ToArray()
  $json = '{"asset":{"version":"2.0","generator":"PowerSharp team"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0}],"materials":[{"pbrMetallicRoughness":{"baseColorFactor":[0.2,0.5,0.8,1],"metallicFactor":0,"roughnessFactor":0.8}}],' +
    '"meshes":[{"primitives":[{"attributes":{"POSITION":0,"NORMAL":1},"indices":2,"material":0}]}],"buffers":[{"byteLength":648}],"bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":288,"target":34962},{"buffer":0,"byteOffset":288,"byteLength":288,"target":34962},{"buffer":0,"byteOffset":576,"byteLength":72,"target":34963}],' +
    '"accessors":[{"bufferView":0,"componentType":5126,"count":24,"type":"VEC3","min":[-1,-0.5,-0.5],"max":[1,0.5,0.5]},{"bufferView":1,"componentType":5126,"count":24,"type":"VEC3"},{"bufferView":2,"componentType":5123,"count":36,"type":"SCALAR"}]}'
  $json = $json.PadRight([Math]::Ceiling($json.Length / 4) * 4)
  $file = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $file
  $w.Write([uint32]0x46546C67); $w.Write([uint32]2); $w.Write([uint32](28 + $json.Length + $data.Length))
  $w.Write([uint32]$json.Length); $w.Write([uint32]0x4E4F534A); $w.Write([Text.Encoding]::ASCII.GetBytes($json))
  $w.Write([uint32]$data.Length); $w.Write([uint32]0x004E4942); $w.Write([byte[]]$data); $w.Flush()
  [IO.File]::WriteAllBytes($path, $file.ToArray())
}

function Find-Named($root, $property, $value) { $root.FindFirst($scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition($property, $value))) }
function Get-Items { @($script:menu.FindAll($scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition($element::ControlTypeProperty, $type::ListItem)))) }

# Opens the menu Effect Options and gives its items. Choosing a 3D model can bring another tab to the front.
function Open-Menu {
  $script:menu = $null
  for ($i = 0; $i -lt 30 -and -not $script:menu; $i++) {
    $tab = Find-Named $tabs $element::NameProperty 'Animations'
    if ($tab -and -not $tab.GetCurrentPattern($selection).Current.IsSelected) { $tab.GetCurrentPattern($selection).Select(); Start-Sleep -Milliseconds 300 }
    $ribbon = Find-Named $root $element::NameProperty 'Lower Ribbon'
    if ($ribbon) { $script:menu = Find-Named $ribbon $element::AutomationIdProperty 'EffectOptionsMenu' }
    if (-not $script:menu) { Start-Sleep -Milliseconds 200 }
  }
  $script:menu.GetCurrentPattern($expand).Expand()
  for ($i = 0; $i -lt 20; $i++) { $items = Get-Items; if ($items.Count -and $items.Count -ge $script:total) { return $items }; Start-Sleep -Milliseconds 100 }
}

# The groups of the menu with their items, and what is chosen in each.
function Read-Menu {
  $null = Open-Menu; Start-Sleep -Milliseconds 500; $items = Get-Items; $script:total = $items.Count
  $groups = [ordered]@{}; $chosen = @{}
  foreach ($item in $items) {
    $group = $walker.GetParent($item); while ($group -and $group.Current.ControlType -ne $type::Group) { $group = $walker.GetParent($group) }
    $name = $group.Current.Name
    if (-not $groups.Contains($name)) { $groups[$name] = @() }
    $groups[$name] += $item.Current.Name
    if ($item.GetCurrentPattern($selection).Current.IsSelected) { $chosen[$name] = $item.Current.Name }
  }
  $script:menu.GetCurrentPattern($expand).Collapse()
  @{ groups = $groups; chosen = $chosen }
}

# A copy of the slide, at the end, with another option.
function Copy-With($option) {
  $script:slide = $script:slide.Duplicate().Item(1); $script:slide.MoveTo($p.Slides.Count); $window.View.GotoSlide($script:slide.SlideIndex); $script:slide.Shapes('Model').Select(); Start-Sleep -Milliseconds 150
  $items = @(Open-Menu); $item = $items | Where-Object { $_.Current.Name -eq $option } | Select-Object -First 1
  if (-not $item) { throw "The menu has no $option, but $(($items | ForEach-Object { $_.Current.Name }) -join ', ')." }
  $item.GetCurrentPattern($invoke).Invoke(); Start-Sleep -Milliseconds 250
}

function Get-Name($lists, $digits, $about) {
  $parts = @($effect); for ($i = 0; $i -lt $digits.Count; $i++) { $parts += $lists[$i][$digits[$i]] }
  (($parts + $about | ForEach-Object { $_ -replace '[^A-Za-z0-9]', '' } | Where-Object { $_ }) -join '-').ToLowerInvariant()
}

$app.Visible = -1
$p = $app.Presentations.Add(-1); $p.RemovePersonalInformation = -1
try {
  New-Box "$out\box.glb"
  $script:slide = $p.Slides.Add(1, 12)
  $shape = $script:slide.Shapes.Add3DModel("$out\box.glb", 0, -1, 200, 100, 300, 250); $shape.Name = 'Model'; $shape.AlternativeText = 'A box'
  $x = $script:slide.TimeLine.MainSequence.AddEffect($shape, @{ arrive = 151; leave = 151; turntable = 152; swing = 153; jump = 154 }[$effect], 0, 1)
  if ($effect -eq 'leave') { $x.Exit = -1 }
  $window = $app.ActiveWindow; $window.ViewType = 9; $app.WindowState = 3; $window.View.GotoSlide(1); $shape.Select(); Start-Sleep -Milliseconds 800
  $root = $element::FromHandle([IntPtr]$app.HWND); $tabs = Find-Named $root $element::NameProperty 'Ribbon Tabs'; $script:menu = $null; $script:total = 0

  # The directions of the two axes differ, so the axis is the outer loop.
  $menu = Read-Menu; $axes = @('')
  if ($menu.groups.Contains($axis)) { $axes = @($menu.chosen[$axis]) + @($menu.groups[$axis] | Where-Object { $_ -ne $menu.chosen[$axis] }) }
  foreach ($about in $axes) {
    if ($about -ne $axes[0]) { $script:slide = $p.Slides(1); Copy-With $about; $menu = Read-Menu }
    foreach ($name in $menu.groups.Keys) { "$effect $about, $name`: $($menu.groups[$name] -join ', '); chosen $($menu.chosen[$name])" }
    # Every combination of the first two groups, from what is chosen, with one change at a time (a Gray code). The items of a third group follow, each once: all combinations would take too long.
    $names = @($menu.groups.Keys | Where-Object { $_ -ne $axis }); $lists = @(); foreach ($name in $names) { $now = $menu.chosen[$name]; $lists += , @(@($now) + @($menu.groups[$name] | Where-Object { $_ -ne $now })) }
    $digits = @(0) * $names.Count; $steps = @(1) * $names.Count
    $script:slide.Name = Get-Name $lists $digits $about
    while ($true) {
      $i = [Math]::Min($names.Count, 2) - 1
      while ($i -ge 0 -and (($digits[$i] + $steps[$i]) -lt 0 -or ($digits[$i] + $steps[$i]) -ge $lists[$i].Count)) { $steps[$i] = -$steps[$i]; $i-- }
      if ($i -lt 0) { break }
      if ($clock.Elapsed.TotalSeconds -gt $limit) { throw "More than $limit seconds." }
      $digits[$i] += $steps[$i]; Copy-With $lists[$i][$digits[$i]]; $script:slide.Name = Get-Name $lists $digits $about
    }
    for ($i = 2; $i -lt $names.Count; $i++) {
      for ($k = 1; $k -lt $lists[$i].Count; $k++) { $digits[$i] = $k; Copy-With $lists[$i][$k]; $script:slide.Name = Get-Name $lists $digits $about }
    }
  }
  $p.SaveAs("$out\animations-model3d-$effect.pptx", 24)
  "animations-model3d-$effect $($p.Slides.Count) slides"
}
finally { $p.Saved = -1; $p.Close() }
