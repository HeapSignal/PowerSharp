# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
<#
.SYNOPSIS
    Makes the corpora of old formats: PPT, PPS and POT (T22.26.01), ODP, OTP and FODP (T23.25.01).

.DESCRIPTION
    PowerPoint and LibreOffice save decks of the corpus, and decks that our tests build, in the old formats. Of each file PowerPoint makes a PPTX file, and the program that
    counts for the format draws pictures: PowerPoint for PPT, LibreOffice for ODF. Nothing is downloaded. docs/corpus/ppt.md and docs/corpus/odf.md say what comes out.

    The stages are done in this order, and each goes on where it stopped:
      plan          chooses the sources: <Work>/plan.json
      libreoffice   LibreOffice saves each source as PPT and ODP, and some as OTP, FODP, PPS and POT
      choose        chooses the files of both programs by their features: <Work>/files.json. Needs the tool of the corpus (-Tool)
      session       PowerPoint draws slides again of which the corpus has pictures. The next stage starts only when they are equal or nearly so, and again in each other kind of session: <Work>/session.json
      powerpoint    PowerPoint saves its files, converts all of them to PPTX and draws the PPT files. It works for -Budget seconds, so that others can use PowerPoint in between;
                    call it again until it says that nothing is left
      draw          LibreOffice draws the ODF files. Needs pdftoppm
      collect       leaves out what holds a name (-Names), makes the archives of the references and <Work>/collected/list.json for "powersharp-corpus add-list"

.PARAMETER Work
    The folder for everything that is made.
.PARAMETER Decks
    A folder with PPTX files that our tests built (POWERSHARP_POWERPOINT_DECKS, its subfolder features).
.PARAMETER Extra
    A folder with more sources made by the team, such as those of New-OldFormatDecks.ps1.
.PARAMETER Names
    A text file with the names of persons, accounts and computers that no file may hold, one in a line. They are never printed.
.PARAMETER Few
    Only so many sources, for a trial.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('plan', 'libreoffice', 'choose', 'session', 'powerpoint', 'draw', 'collect')] [string] $Stage, [Parameter(Mandatory)] [string] $Work, [string] $Decks = '', [string] $Extra = '', [int] $Few = 0,
    [string] $Tool = '', [string] $Names = '', [int] $Budget = 90, [string] $LibreOffice = "$env:ProgramFiles\LibreOffice\program", [string] $PdfToPng = 'pdftoppm')
Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Common.ps1')
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$planFile = Join-Path $Work 'plan.json'
$filesFile = Join-Path $Work 'files.json'
$loLog = Join-Path $Work 'libreoffice.jsonl'
$officeFolder = Join-Path $Work 'office'
$null = New-Item -ItemType Directory -Force -Path $Work

$width = 960        # of a picture
$mostPictures = 8   # of a file; of more slides, so many at even distances
$saveAs = @{ ppt = 1; pot = 5; pps = 7; odp = 35 }

# How many files each program makes of each format. The first ones are chosen so that every feature is there three times, if there are so many; the others evenly from the rest.
$wanted = @(
    @{ App = 'powerpoint'; Format = 'ppt'; Count = 290 }, @{ App = 'powerpoint'; Format = 'pps'; Count = 8 }, @{ App = 'powerpoint'; Format = 'pot'; Count = 8 }, @{ App = 'libreoffice'; Format = 'ppt'; Count = 170 },
    @{ App = 'libreoffice'; Format = 'odp'; Count = 260 }, @{ App = 'libreoffice'; Format = 'otp'; Count = 35 }, @{ App = 'libreoffice'; Format = 'fodp'; Count = 45 }, @{ App = 'powerpoint'; Format = 'odp'; Count = 130 })

function Invoke-LibreOffice([string] $Jobs, [string] $Log, [string[]] $Options = @()) {
    # The script starts a LibreOffice with a profile of its own. A file at which it ends is noted, and the next call goes on behind it.
    for ($try = 0; $try -lt 30; $try++) {
        & (Join-Path $LibreOffice 'python.exe') (Join-Path $repository 'eng/interop/libreoffice-odf.py') --soffice (Join-Path $LibreOffice 'soffice.exe') batch @Options $Jobs $Log | Out-Host
        if (-not (Test-Path -LiteralPath "$Log.started")) { return }
    }
}

function Get-Numbers([int] $Slides) {
    if ($Slides -le $mostPictures) { return 1..$Slides }
    @(0..($mostPictures - 1) | ForEach-Object { 1 + [int] [Math]::Floor($_ * ($Slides - 1) / ($mostPictures - 1)) } | Select-Object -Unique)
}

# The numbers of the slides that hold what a pattern finds.
function Get-SlidesWith([string] $Path, [string] $Pattern) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $read = { param($name) $entry = $zip.GetEntry($name); if ($entry) { $reader = New-Object IO.StreamReader $entry.Open(); try { $reader.ReadToEnd() } finally { $reader.Dispose() } } }
        $targets = @{}
        foreach ($match in [regex]::Matches([string] (& $read 'ppt/_rels/presentation.xml.rels'), '<[^<>]*\bRelationship\b[^<>]*>')) {
            if ($match.Value -match '\bId="([^"]*)"') { $id = $Matches[1]; if ($match.Value -match '\bTarget="([^"]*)"') { $targets[$id] = $Matches[1] } }
        }
        $number = 0
        foreach ($match in [regex]::Matches([string] (& $read 'ppt/presentation.xml'), '<(?:\w+:)?sldId\b[^<>]*?\s\w+:id="([^"]*)"')) {
            $number++
            $target = [string] $targets[$match.Groups[1].Value]
            $part = if ($target.StartsWith('/')) { $target.Substring(1) } else { 'ppt/' + $target }
            if ([string] (& $read $part) -match $Pattern) { $number }
        }
    }
    finally { $zip.Dispose() }
}

function Get-SourcePlan {
    foreach ($manifest in Get-ChildItem -LiteralPath (Join-Path $repository 'corpus/manifest') -Filter *.json | Sort-Object Name) {
        if ('hostile.json', 'malformed.json' -contains $manifest.Name) { continue }
        foreach ($entry in (Read-JsonFile $manifest.FullName).entries) {
            if ($entry.status -ne 'active' -or 'pptx', 'pptm', 'potx', 'potm', 'ppsx', 'ppsm' -notcontains $entry.format) { continue }
            $tags = @($entry.tags) + @($entry.manualTags)
            $name = $entry.id -replace '^.*/', ''

            # No files that came out of an old format, no second copies in another form of the same deck, and none that ask something when they are opened.
            if ($name -match '-converted$|-strict$|^math-structures-\d$|^flatopc|^protection|activex|password' -or $tags -match '^encrypted' -or -not $entry.expectations.opensWithoutRepair) { continue }
            # A license without derived works would forbid a conversion.
            if ($entry.license -match '-ND') { continue }
            [pscustomobject][ordered]@{
                name = $name; source = $entry.id; file = (Join-Path $repository ('corpus/.cache/' + $entry.sha256.Substring(0, 2) + '/' + $entry.sha256)); extension = $entry.format
                license = $entry.license; attribution = $entry.attribution; url = $entry.source
            }
        }
    }
    foreach ($folder in @(@{ Path = $Decks; From = 'tests/PowerSharp.Conformance/PowerPoint/FeatureDecks.cs, deck '; Prefix = 'built-' }, @{ Path = $Extra; From = 'PowerSharp team, deck '; Prefix = 'old-' })) {
        if (-not $folder.Path) { continue }
        foreach ($file in Get-ChildItem -LiteralPath $folder.Path -File | Where-Object { '.pptx', '.pptm' -contains $_.Extension } | Sort-Object Name) {
            [pscustomobject][ordered]@{
                name = $folder.Prefix + ($file.BaseName.ToLowerInvariant() -replace '[^a-z0-9]+', '-'); source = $folder.From + $file.BaseName; file = $file.FullName; extension = $file.Extension.Substring(1)
                license = 'MIT'; attribution = 'PowerSharp team'; url = 'team'
            }
        }
    }
}

# The tags of each file below a folder that the scanner of the corpus finds.
function Get-Tags([string] $Folder) {
    $tags = @{}
    $file = $null
    foreach ($line in & $Tool scan $Folder) {
        if ($line -match '^(\S.*)\.(ppt|pps|pot|odp|otp|fodp)$') { $file = $Matches[1] -replace '^.*[\\/]', ''; $tags[$file] = @() }
        elseif ($file) { $tags[$file] += $line.Trim() }
    }
    $tags
}

# Names with each feature three times, the rarest features first, and then others at even distances.
function Select-Names($Tags, [int] $Count) {
    $number = @{}
    foreach ($name in $Tags.Keys) { foreach ($tag in $Tags[$name]) { $number[$tag] = 1 + [int] $number[$tag] } }
    $chosen = New-Object System.Collections.Generic.HashSet[string]
    $have = @{}
    foreach ($tag in $number.Keys | Sort-Object @{ Expression = { $number[$_] } }, @{ Expression = { $_ } }) {
        foreach ($name in $Tags.Keys | Where-Object { $Tags[$_] -contains $tag } | Sort-Object @{ Expression = { $Tags[$_].Count }; Descending = $true }, @{ Expression = { $_ } }) {
            if ([int] $have[$tag] -ge 3 -or $chosen.Count -ge $Count) { break }
            if ($chosen.Add($name)) { foreach ($other in $Tags[$name]) { $have[$other] = 1 + [int] $have[$other] } }
        }
    }
    $rest = @($Tags.Keys | Where-Object { -not $chosen.Contains($_) } | Sort-Object)
    $missing = [Math]::Min($Count - $chosen.Count, $rest.Count)
    for ($i = 0; $i -lt $missing; $i++) { $null = $chosen.Add($rest[[int] [Math]::Floor($i * $rest.Count / $missing)]) }
    @($chosen | Sort-Object)
}

# What the privacy scan finds, for each file name below a folder. It prints no name that it was asked for.
function Get-Findings([string] $Folder) {
    $arguments = @('privacy-scan', $Folder)
    foreach ($name in Get-Content -LiteralPath $Names -Encoding UTF8) { if ($name.Trim()) { $arguments += '--person', $name.Trim() } }
    $found = @{}
    $read = $false
    foreach ($line in & $Tool @arguments) {
        if ($line -match '^(.*?\.\w+): (warning|error) (PRV\d+): (.*)$') {
            $name = $Matches[1] -replace '^.*[\\/]', ''
            if (-not $found[$name]) { $found[$name] = @() }
            $found[$name] += [pscustomobject]@{ Code = $Matches[3]; Error = $Matches[2] -eq 'error'; Text = $Matches[4] }
        }
        elseif ($line -match 'privacy-scan: \d+ files') { $read = $true }
    }
    if (-not $read) { throw "The privacy scan of $Folder did not end." }
    $found
}

# Whether a finding keeps a file out. A name that the account or the computer could have given always does; an invented name that the source holds too does not.
function Test-IsNewFinding($Finding, $Known) {
    if (-not $Finding) { return $false }
    if ($Finding.Error -or 'PRV011', 'PRV012', 'PRV099' -contains $Finding.Code) { return $true }
    if ('PRV007', 'PRV009', 'PRV010' -contains $Finding.Code) { return $false }   # custom properties, a picture of the first slide, content that the scan looks into for the names only
    if ($Finding.Text -match '^Current User: last-modified-by user name C\*\*\* U\*\*\*$') { return $false }   # LibreOffice writes the words "Current User"
    if ($Finding.Text -match ': link to a local file N\*\*\*$') { return $false }                          # PowerPoint writes NULL for the workbook that a chart has not
    $value = $Finding.Text -replace '^.*: ', ''
    -not ($Known | Where-Object { $_ -and $_.Code -eq $Finding.Code -and ($_.Text -replace '^.*: ', '') -eq $value })
}

switch ($Stage) {
    'plan' {
        $sources = @(Get-SourcePlan)
        if ($Few) { $sources = @(0..($Few - 1) | ForEach-Object { $sources[[int] [Math]::Floor($_ * $sources.Count / $Few)] }) }
        $inputs = New-Item -ItemType Directory -Force -Path (Join-Path $Work 'inputs')
        foreach ($source in $sources) {
            $copy = Join-Path $inputs.FullName "$($source.name).$($source.extension)"
            Copy-Item -LiteralPath $source.file -Destination $copy -Force
            $source.file = $copy
            # PowerPoint draws the delimiters of equations larger in a remote session, and a slide with the date or the time of today looks different tomorrow: they get no picture.
            $source | Add-Member math @(Get-SlidesWith $copy '<(\w+:)?oMath\b')
            $source | Add-Member clock @(Get-SlidesWith $copy '<(\w+:)?fld\b[^<>]*\btype="datetime')
            # PowerPoint writes the name of the account into the workbook of each chart that it saves as PPT, where no option takes it out, so those files could not be kept.
            $source | Add-Member charts @(Get-SlidesWith $copy '<(\w+:)?graphicData\b[^<>]*/chart(ex)?"')
        }
        Write-JsonFile $planFile $sources
        "$($sources.Count) sources"
    }
    'libreoffice' {
        # LibreOffice writes ODF 1.4 or 1.3 with its extensions if it is not asked for another version: 2 is ODF 1.1, 4 is ODF 1.2 and 10 is ODF 1.3.
        $jobs = @{ 0 = @(); 2 = @(); 4 = @(); 10 = @() }
        $i = 0
        foreach ($source in Read-JsonFile $planFile | ForEach-Object { $_ }) {
            $targets = @('ppt', 'odp')
            if ($i % 3 -eq 0) { $targets += 'otp' }
            if ($i % 3 -eq 1) { $targets += 'fodp' }
            $version = switch ($i % 10) { 2 { 2 } 5 { 4 } 8 { 10 } default { 0 } }
            $i++
            $jobs[$version] += [ordered]@{ id = $source.name; source = $source.file; targets = @($targets | ForEach-Object { [ordered]@{ format = $_; path = (Join-Path $Work "libreoffice/$_/$($source.name).$_") } }) }
        }
        foreach ($version in 0, 2, 4, 10) {
            if (-not $jobs[$version].Count) { continue }
            Write-JsonFile (Join-Path $Work "libreoffice-$version.json") $jobs[$version]
            Invoke-LibreOffice (Join-Path $Work "libreoffice-$version.json") $loLog $(if ($version) { @('--odf-version', "$version") } else { @() })
        }
        Read-JsonLines $loLog | Group-Object outcome | ForEach-Object { "$($_.Name): $($_.Count)" }
    }
    'choose' {
        $slides = @{}
        foreach ($line in Read-JsonLines $loLog) { if ($line.outcome -eq 'ok') { $slides[$line.id] = [int] $line.slides } }
        $plan = @{}
        foreach ($source in Read-JsonFile $planFile | ForEach-Object { $_ }) { $plan[$source.name] = $source }
        $result = @()
        foreach ($want in $wanted) {
            # What PowerPoint writes is not known yet, so the tags of the file of LibreOffice, or of the source, choose.
            $folder = if ($want.App -eq 'libreoffice') { "libreoffice/$($want.Format)" } elseif ($want.Format -eq 'odp') { 'libreoffice/odp' } else { 'libreoffice/ppt' }
            $tags = Get-Tags (Join-Path $Work $folder)
            foreach ($name in @($tags.Keys)) { if (-not $plan.ContainsKey($name) -or -not $slides.ContainsKey($name) -or $slides[$name] -eq 0 -or ($want.App -eq 'powerpoint' -and $want.Format -ne 'odp' -and @($plan[$name].charts).Count)) { $tags.Remove($name) } else { $tags[$name] = @($tags[$name] | Where-Object { $_ -match '^(ppt:|el:|macro|embedded|conformance)' }) } }
            $count = if ($Few) { [Math]::Max(1, [int] [Math]::Ceiling($want.Count * $Few / 320)) } else { $want.Count }
            foreach ($name in Select-Names $tags $count) {
                $source = $plan[$name]
                $result += [ordered]@{
                    id = "$name-$($want.App)-$($want.Format)"; app = $want.App; format = $want.Format; source = $source.source; license = $source.license; attribution = $source.attribution; url = $source.url
                    source_file = $source.file; input = $(if ($want.App -eq 'powerpoint') { $source.file } else { '' }); file = (Join-Path $Work "$($want.App)/$($want.Format)/$name.$($want.Format)"); slides = $slides[$name]; math = @($source.math); clock = @($source.clock)
                }
            }
        }
        Write-JsonFile $filesFile $result
        $result | Group-Object { "$($_.app) $($_.format)" } | ForEach-Object { "$($_.Name): $($_.Count)" }
    }
    'session' {
        $known = @(Get-CorpusFiles $repository)
        $archive = $known | Where-Object { $_.Id -eq 'team-authored/ppt-windows-reference' }
        $folder = Join-Path $Work 'session'
        # The jobs of a former check are not to count.
        if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = [IO.Compression.ZipFile]::OpenRead($archive.Path)
        $jobs = @()
        try {
            foreach ($name in 'ppt-text-legacy', 'ppt-shape-formats') {
                # The third slide of the first deck shows the time.
                $only = if ($name -eq 'ppt-text-legacy') { 1, 2 } else { 1, 2, 3, 4 }
                $null = New-Item -ItemType Directory -Force -Path (Join-Path $folder "before/$name")
                foreach ($number in $only) {
                    $entry = $zip.Entries | Where-Object { $_.FullName.Replace('\', '/') -eq "$name/slide$number.png" }
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $folder "before/$name/slide$number.png"), $true)
                }
                $deck = Join-Path $folder "$name.ppt"
                Copy-Item -LiteralPath ($known | Where-Object { $_.Id -eq "team-authored/$name" }).Path -Destination $deck -Force
                # As the step visual-corpus draws them.
                $jobs += [ordered]@{ id = $name; op = 'pictures'; file = $deck; out = (Join-Path $folder "now/$name"); width = 1280; average = 6; only = $only; seconds = 60 }
            }
        }
        finally { $zip.Dispose() }
        $failed = @(Invoke-OfficeJobs 'PowerPoint' $jobs (Join-Path $folder 'jobs') 60 | Where-Object { $_.outcome -ne 'ok' })
        $compared = @(foreach ($job in $jobs) {
                foreach ($number in $job.only) {
                    $now = Join-Path $job.out "slide$number.png"
                    if (-not (Test-Path -LiteralPath $now)) { continue }
                    [ordered]@{ slide = "$($job.id)#$number"; meanDifference = [Math]::Round((Measure-PictureDifference (Join-Path $folder "before/$($job.id)/slide$number.png") $now), 4); oneColour = (Test-OneColour $now) }
                }
            })
        $good = $failed.Count -eq 0 -and $compared.Count -eq 6 -and -not ($compared | Where-Object { $_.meanDifference -gt 0.5 -or $_.oneColour })
        $checks = @(Read-JsonFile (Join-Path $Work 'session.json') | ForEach-Object { $_ } | Where-Object { $_ -and $_.session -ne (Get-SessionKind) })
        Write-JsonFile (Join-Path $Work 'session.json') @($checks + [ordered]@{ session = (Get-SessionKind); good = [bool] $good; compared = $compared })
        $compared | ForEach-Object { "$($_.slide): mean difference $($_.meanDifference) of 255, one colour: $($_.oneColour)" }
        "$(Get-SessionKind): $(if ($good) { 'good' } else { 'NOT good for references' })"
    }
    'powerpoint' {
        # Pictures of a session that draws differently would be wrong references. After a change of the session the check is made again.
        $session = Get-SessionKind
        if (-not (Read-JsonFile (Join-Path $Work 'session.json') | ForEach-Object { $_ } | Where-Object { $_ -and $_.good -and $_.session -eq $session })) { throw 'Run the stage "session" first: it has to say that PowerPoint draws as before in this session.' }
        $done = @{}
        foreach ($line in Read-JsonLines (Join-Path $officeFolder 'results.jsonl')) { $done[[string] $line.id] = $true }
        $jobs = @()
        $cost = 8
        $open = 0
        foreach ($file in Read-JsonFile $filesFile | ForEach-Object { $_ }) {
            # PowerPoint has no filter for flat files, and refused each template of LibreOffice that was tried.
            if ('otp', 'fodp' -contains $file.format -or $done.ContainsKey($file.id)) { continue }
            $open++
            $numbers = @(if ('ppt', 'pps', 'pot' -contains $file.format) { Get-Numbers $file.slides | Where-Object { @($file.math) -notcontains $_ -and @($file.clock) -notcontains $_ } })
            $price = 4 + (0.6 * $numbers.Count) + (0.05 * $file.slides)
            if ($jobs.Count -and $cost + $price -gt $Budget) { continue }
            $cost += $price
            $format = if ($file.input) { $saveAs[$file.format] } else { 0 }
            $arguments = @($file.input, $file.file, $format, (Join-Path $Work "converted/$($file.id).pptx"), (Join-Path $Work "pictures/$($file.id)"), $width, ($numbers -join ','))
            $jobs += [ordered]@{ id = $file.id; op = 'script'; script = (Join-Path $PSScriptRoot 'office/Convert-OldFormat.ps1'); arguments = $arguments; seconds = 60 }
        }
        if ($jobs.Count) {
            $results = @(Invoke-OfficeJobs 'PowerPoint' $jobs $officeFolder 60)
            $after = Get-SessionKind
            if ($after -ne $session) { $session += ", then $after" }
            foreach ($job in $jobs) { Add-Content -LiteralPath (Join-Path $Work 'sessions.jsonl') -Encoding UTF8 -Value (ConvertTo-Json -Compress ([ordered]@{ id = $job.id; session = $session })) }
            foreach ($result in $results | Where-Object { $_.outcome -ne 'ok' }) { "$($result.id): $($result.outcome): $($result.error)" }
        }
        if ($open -eq $jobs.Count) { 'nothing is left' } else { "$($open - $jobs.Count) files left" }
    }
    'draw' {
        $files = @(Read-JsonFile $filesFile | ForEach-Object { $_ } | Where-Object { 'odp', 'otp', 'fodp' -contains $_.format -and (Test-Path -LiteralPath $_.file) })
        Write-JsonFile (Join-Path $Work 'draw.json') @($files | ForEach-Object { [ordered]@{ id = $_.id; source = $_.file; targets = @([ordered]@{ format = 'pdf'; path = (Join-Path $Work "pdf/$($_.id).pdf") }) } })
        Invoke-LibreOffice (Join-Path $Work 'draw.json') (Join-Path $Work 'draw.jsonl')
        foreach ($file in $files) {
            $pdf = Join-Path $Work "pdf/$($file.id).pdf"
            $folder = Join-Path $Work "pictures/$($file.id)"
            if (-not (Test-Path -LiteralPath $pdf) -or (Test-Path -Path (Join-Path $folder 'slide*.png'))) { continue }
            $null = New-Item -ItemType Directory -Force -Path $folder
            foreach ($number in Get-Numbers $file.slides | Where-Object { @($file.clock) -notcontains $_ }) { & $PdfToPng -png -singlefile -f $number -l $number -scale-to-x $width -scale-to-y -1 $pdf (Join-Path $folder "slide$number") }
        }
        Read-JsonLines (Join-Path $Work 'draw.jsonl') | Group-Object outcome | ForEach-Object { "$($_.Name): $($_.Count)" }
    }
    'collect' {
        if (-not $Names) { throw 'The stage needs -Names.' }
        $out = Join-Path $Work 'collected'
        if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
        $made = @{}
        foreach ($line in Read-JsonLines (Join-Path $officeFolder 'results.jsonl')) { $made[[string] $line.id] = $line }
        $office = $made.Values | Select-Object -First 1
        $libre = @{ version = (Get-Item -LiteralPath (Join-Path $LibreOffice 'soffice.exe')).VersionInfo.FileVersion; build = 'unknown' }
        foreach ($line in Get-Content -LiteralPath (Join-Path $LibreOffice 'version.ini')) { if ($line -match '^buildid=(\w+)') { $libre.build = $Matches[1] } }
        $sessions = @{}
        foreach ($line in Read-JsonLines (Join-Path $Work 'sessions.jsonl')) { $sessions[[string] $line.id] = $line.session }
        $sourceFindings = Get-Findings (Join-Path $Work 'inputs')
        $findings = @{ converted = (Get-Findings (Join-Path $Work 'converted')) }
        foreach ($app in 'powerpoint', 'libreoffice') { foreach ($format in 'ppt', 'pps', 'pot', 'odp', 'otp', 'fodp') { if (Test-Path -LiteralPath (Join-Path $Work "$app/$format")) { $findings["$app/$format"] = Get-Findings (Join-Path $Work "$app/$format") } } }
        $programs = @{ powerpoint = @{ name = 'PowerPoint'; version = [string] $office.version; build = [string] $office.build }; libreoffice = @{ name = 'LibreOffice'; version = $libre.version; build = $libre.build } }
        $list = @()
        $left = @()
        $sets = @{}
        $root = (Resolve-Path -LiteralPath $Work).Path
        foreach ($file in Read-JsonFile $filesFile | ForEach-Object { $_ }) {
            $result = $made[$file.id]
            if (-not (Test-Path -LiteralPath $file.file)) { $left += [ordered]@{ id = $file.id; reason = "not written: $(if ($result -and $result.PSObject.Properties['error']) { $result.error })" }; continue }
            # A flat file holds its charts and pictures as Base64 without compression: three decks with many charts were 180 MB each. PowerPoint writes each cell of a table into a PPT as shapes of its own, which made 15 MB of two decks.
            $size = (Get-Item -LiteralPath $file.file).Length
            if ($size -gt 12MB) { $left += [ordered]@{ id = $file.id; reason = "too large: $([Math]::Round($size / 1MB)) MB" }; continue }
            $known = @($sourceFindings[[IO.Path]::GetFileName($file.source_file)])
            $bad = @($findings["$($file.app)/$($file.format)"][[IO.Path]::GetFileName($file.file)] | Where-Object { Test-IsNewFinding $_ $known })
            if ($bad.Count) { $left += [ordered]@{ id = $file.id; reason = 'holds a name or a path: ' + (($bad | ForEach-Object { $_.Code } | Sort-Object -Unique) -join ' ') }; continue }
            $old = 'ppt', 'pps', 'pot' -contains $file.format
            $copyleft = $file.license -ne 'MIT'
            $program = $programs[$file.app]
            # The records of a PPT, PPS and POT file are the same, so a tag says what the file was.
            $notes = "Made from $($file.source) by $($program.name) $($program.version)" + $(if ($file.app -eq 'powerpoint') { ', personal information removed' } else { '' }) + " ($(if ($old) { 'T22.26.01' } else { 'T23.25.01' }), eng/windows/Old-Formats.ps1)."
            $picture = if ($old) { 'PowerPoint' } else { 'LibreOffice' }
            $folder = Join-Path $Work "pictures/$($file.id)"
            $pictures = @(if (Test-Path -LiteralPath $folder) { Get-ChildItem -LiteralPath $folder -Filter slide*.png })
            $white = @($pictures | Where-Object { Test-IsWhite $_.FullName } | ForEach-Object { [int] ($_.BaseName -replace '\D') } | Sort-Object)
            $pictures = @($pictures | Where-Object { $white -notcontains [int] ($_.BaseName -replace '\D') })
            $numbers = @(Get-Numbers $file.slides)
            $math = @($numbers | Where-Object { @($file.math) -contains $_ })
            $clock = @($numbers | Where-Object { @($file.clock) -contains $_ })
            if ($old -and $math.Count) { $notes += " No pictures of the slides with equations ($($math -join ', ')): PowerPoint draws their delimiters larger in a remote session." }
            if ($clock.Count) { $notes += " No pictures of the slides with the date or the time of today ($($clock -join ', '))." }
            $blank = @(if ($result -and $result.PSObject.Properties['output']) { $result.output | Where-Object { $_ -match '^blank=' } | ForEach-Object { $_.Substring(6) } })
            if ($blank.Count) { $notes += " No pictures of the slides $($blank -join ', '), which PowerPoint drew blank." }
            if ($white.Count) { $notes += " No pictures of the slides $($white -join ', '), which $picture draws white all over: such a picture does not say whether something is missing." }
            # A file that PowerPoint opens and cannot save again is no refused one.
            $unsaved = $result -and $result.outcome -ne 'ok' -and [string] $result.error -like 'Presentation.SaveAs*'
            $refused = $result -and $result.outcome -ne 'ok' -and -not $unsaved
            if ($unsaved) { $notes += " PowerPoint $($office.version) build $($office.build) opens it and cannot save it as PPTX." }
            if ($refused) { $notes += " PowerPoint $($office.version) build $($office.build) does not open it." }
            if ('otp', 'fodp' -contains $file.format) { $notes += ' PowerPoint opens no file of this format, so there is no PPTX file that it made.' }
            if ($copyleft) { $notes += ' For tests only, never in Git.' }
            $group = if ($copyleft) { 'public-web' } else { 'team-authored' }
            $list += [ordered]@{
                file = $file.file.Substring($root.Length + 1).Replace('\', '/').Insert(0, '../'); group = $group; name = $file.id; license = $file.license; source = $file.url; attribution = $file.attribution
                producer = $program.name; 'producer-version' = $program.version; 'producer-build' = $program.build; 'manual-tag' = @("feature:$(if ($old) { 'ppt' } else { 'odf' })-corpus") + @(if ('pps', 'pot' -contains $file.format) { "feature:$($file.format)-file" }); notes = $notes
            }
            if ($refused) { $list[-1]['opens-without-repair'] = 'false' }

            # The references: a folder for each file, in archives of at most 60 MB, with those of a copyleft license apart.
            $set = "$(if ($old) { 'ppt' } else { 'odf' })-corpus-$(if ($copyleft) { 'copyleft-' })reference"
            if (-not $sets[$set]) { $sets[$set] = @{ Number = 1; Size = 0; Sessions = @{}; Licenses = @{}; Files = 0; Pictures = 0; Picture = $picture } }
            $state = $sets[$set]
            $give = @($pictures | ForEach-Object { $_.FullName })
            $converted = Join-Path $Work "converted/$($file.id).pptx"
            if (Test-Path -LiteralPath $converted) {
                $bad = @($findings.converted[[IO.Path]::GetFileName($converted)] | Where-Object { Test-IsNewFinding $_ $known })
                if ($bad.Count) { $left += [ordered]@{ id = "$($file.id), its PPTX file"; reason = 'holds a name or a path: ' + (($bad | ForEach-Object { $_.Code } | Sort-Object -Unique) -join ' ') } }
                else { $give += $converted }
            }
            if (-not $give.Count) { continue }
            $size = ($give | ForEach-Object { (Get-Item -LiteralPath $_).Length } | Measure-Object -Sum).Sum
            if ($state.Size + $size -gt 60MB) { $state.Number++; $state.Size = 0 }
            $state.Size += $size
            $state.Files++
            if (-not $state.Sessions[$state.Number]) { $state.Sessions[$state.Number] = [ordered]@{} }
            if ($sessions[$file.id]) { $state.Sessions[$state.Number][$file.id] = $sessions[$file.id] }
            $state.Pictures += $pictures.Count
            $state.Licenses["$($file.license)|$($file.attribution)|$($file.url -replace '/[^/]*$', '')"] = $true
            $target = New-Item -ItemType Directory -Force -Path (Join-Path $out "$set-$($state.Number)/$($file.id)")
            foreach ($path in $give) { Copy-Item -LiteralPath $path -Destination (Join-Path $target.FullName $(if ($path -eq $converted) { 'converted.pptx' } else { Split-Path -Leaf $path })) }
        }
        foreach ($set in $sets.Keys | Sort-Object) {
            $state = $sets[$set]
            foreach ($number in 1..$state.Number) {
                $folder = Join-Path $out "$set-$number"
                $session = @($state.Sessions[$number].Values | Sort-Object -Unique) -join ' or '
                $drawn = if ($state.Picture -eq 'PowerPoint') { "PowerPoint $($office.version) build $($office.build)" } else { "LibreOffice $($libre.version) and pdftoppm" }
                Write-JsonFile (Join-Path $folder 'made-with.json') ([ordered]@{ pictures = $drawn; converted = "PowerPoint $($office.version) build $($office.build)"; sessions = $state.Sessions[$number]; system = [Environment]::OSVersion.VersionString; date = (Get-Date).ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture) })
                New-ZipFile $folder (Join-Path $out "$set-$number.zip")
                $copyleft = $set -match 'copyleft'
                $program = $programs[$state.Picture.ToLowerInvariant()]
                $first = ($state.Licenses.Keys | Select-Object -First 1) -split '\|'
                $list += [ordered]@{
                    file = "$set-$number.zip"; group = $(if ($copyleft) { 'public-web' } else { 'team-authored' }); name = "$set-$number"; license = $first[0]; source = $(if ($copyleft) { $first[2] } else { 'team' }); attribution = $first[1]
                    producer = $program.name; 'producer-version' = $program.version; 'producer-build' = $program.build; 'manual-tag' = "feature:$set"; 'opens-without-repair' = 'false'; 'schema-valid' = 'false'
                    notes = "For each file of the corpus of this format the PPTX file that PowerPoint makes of it (converted.pptx), and pictures of at most $mostPictures slides by $($state.Picture), $width pixels wide (slide<n>.png). The session of Windows was $session; PowerPoint drew slides again that the corpus has pictures of, and they were equal (stage session of eng/windows/Old-Formats.ps1)." + $(if ($copyleft) { ' For tests only, never in Git.' } else { '' })
                }
            }
            "${set}: $($state.Files) files, $($state.Pictures) pictures, $($state.Number) archives"
        }

        # Pictures of one colour, to look at: PowerPoint's were compared with what is on the slide already.
        $flat = @(Get-ChildItem -LiteralPath (Join-Path $Work 'pictures') -Recurse -Filter slide*.png | Where-Object { Test-OneColour $_.FullName } | ForEach-Object { "$($_.Directory.Name)/$($_.Name)" })
        Write-JsonFile (Join-Path $out 'list.json') $list
        Write-JsonFile (Join-Path $out 'left-out.json') ([ordered]@{ files = $left; oneColour = $flat })
        $bytes = ($list | ForEach-Object { (Get-Item -LiteralPath (Join-Path $out $_.file)).Length } | Measure-Object -Sum).Sum
        "$($list.Count) entries, $([Math]::Round($bytes / 1MB)) MB, $($left.Count) left out, $($flat.Count) pictures of one colour"
    }
}
