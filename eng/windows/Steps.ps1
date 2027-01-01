# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# The steps of Run-WindowsTasks.ps1, in their order. A step has: Id; Title; Tasks, the backlog tasks that need it; Needs, names of the requirements of Get-Requirements;
# Minutes, an estimate that nobody has measured; Run, which gets the context and gives @{ status = done|partly|failed; note = one line; data = what the log of each task holds }.
#
# The context $c: Repository, Results, Out (the folder of the step), Decks (what the tests wrote), Pictures (the decks of the visual tests), Additions (what goes to the corpus store),
# Seconds (the limit of a file), RemoteSession (whether pictures of equations may be made in a remote session). Files for Git go to their place through Publish-File, files for the store to Additions.

function New-Outcome([string] $Status, [string] $Note, $Data = $null) { @{ status = $Status; note = $Note; data = $Data } }

# done when every result is ok; partly when some are; failed when none is.
function Get-StepOutcome([object[]] $Results, [string] $What, $Data = $null) {
    $bad = @($Results | Where-Object { $_.outcome -ne 'ok' })
    $status = if ($Results.Count -eq 0) { 'failed' } elseif ($bad.Count -eq 0) { 'done' } elseif ($bad.Count -lt $Results.Count) { 'partly' } else { 'failed' }
    $first = $Results | Where-Object { $_.PSObject.Properties.Name -contains 'build' } | Select-Object -First 1
    $build = if ($first) { "$($first.version) build $($first.build)" } else { '' }
    $problems = @($bad | Select-Object id, outcome, error)
    New-Outcome $status "$($Results.Count - $bad.Count) of $($Results.Count) $What" ([ordered]@{ program = $build; outcomes = (Get-Outcomes $Results); problems = $problems; more = $Data })
}

function Publish-File($c, [string] $Source, [string] $Target) {
    if (-not (Test-Path -LiteralPath $Source)) { return }
    Write-TextFile (Join-Path $c.Repository $Target) ([IO.File]::ReadAllText($Source))
}

# A value of an object that came out of a JSON file, or the default when it has none.
function Get-Value($Object, [string] $Name, $Default) { if ($Object.PSObject.Properties.Name -contains $Name) { $Object.$Name } else { $Default } }

function New-StepFolder([string] $Path) { (New-Item -ItemType Directory -Force -Path $Path).FullName }

# One script of eng/windows/office, or any other with the parameters ($app, ...), as one job.
function Invoke-OfficeScript($c, [string] $Program, [string] $Script, [object[]] $Arguments, [int] $Seconds = 900, [string] $Id = '', [bool] $Macros = $false) {
    if (-not $Id) { $Id = [IO.Path]::GetFileNameWithoutExtension($Script) }
    $job = [ordered]@{ id = $Id; op = 'script'; script = (Join-Path $c.Repository $Script); arguments = @($Arguments); macros = $Macros; seconds = $Seconds }
    @(Invoke-OfficeJobs $Program @($job) (Join-Path $c.Out "jobs-$Id") $Seconds)
}

# Runs tests that were built by the step "build". Tests that lack something are inconclusive and do not fail the run. The log is beside the step.
function Invoke-Tests($c, [string] $Project, [string] $Filter, [hashtable] $Environment = @{}, [int] $Seconds = 5400) {
    $name = [IO.Path]::GetFileName($Project)
    $log = Join-Path $c.Out "$name.log.txt"
    $arguments = @('test', '--project', (Join-Path $c.Repository $Project), '-c', 'Release', '--no-build', '--results-directory', (Join-Path $c.Out 'tests'), '--filter', $Filter)
    $code = Invoke-Program 'dotnet' $arguments $log $Seconds $Environment
    $tail = @(Read-LogLines $log | Where-Object { $_ -match '^\s*(total|failed|succeeded|skipped):' } | ForEach-Object { $_.Trim() })
    [pscustomobject]@{ project = $name; exitCode = $code; summary = ($tail -join ', ') }
}

function Get-Steps {
    $steps = @()
    function Step([string] $Id, [string] $Title, [string] $Tasks, [string] $Needs, [int] $Minutes, [scriptblock] $Run) {
        [pscustomobject]@{ Id = $Id; Title = $Title; Tasks = @($Tasks -split '\s+' | Where-Object { $_ }); Needs = @($Needs -split '\s+' | Where-Object { $_ }); Minutes = $Minutes; Run = $Run }
    }

    $steps += Step 'build' 'Build the library, the tests and the tools' '' 'Windows Sdk' 25 {
        param($c)
        $results = @()
        foreach ($project in 'tests/PowerSharp.Conformance', 'tests/PowerSharp.Rendering.Tests', 'tests/PowerSharp.Tests', 'tests/PowerSharp.Integration.Tests', 'tools/PowerSharp.CorpusGen.Tests', 'tools/corpus', 'tools/reference-render', 'src/PowerSharp.Cli') {
            $code = Invoke-Program 'dotnet' @('build', (Join-Path $c.Repository $project), '-c', 'Release') (Join-Path $c.Out ("$project.log.txt" -replace '/', '-')) 3600
            $results += [pscustomobject]@{ id = $project; outcome = $(if ($code -eq 0) { 'ok' } else { 'failed' }); error = "exit code $code" }
        }
        Get-StepOutcome $results 'projects built'
    }

    $steps += Step 'corpus' 'Copy the corpus files from the store and check their hashes' '' 'Windows Store' 2 {
        param($c)
        $count = Copy-CorpusFiles $c.Repository $c.Store
        $status = if ($count.missing + $count.damaged -eq 0) { 'done' } else { 'partly' }
        New-Outcome $status "$($count.present + $count.copied) files there, $($count.missing) missing in the store, $($count.damaged) damaged" $count
    }

    $steps += Step 'decks' 'Let the tests write the decks that Office opens' '' 'Windows Sdk Build Corpus' 20 {
        param($c)
        $names = 'FeatureDeckTests', 'PptOpenTests', 'PptRoundTripTests', 'PptxDowngradeTests', 'LosslessPptRoundTripTests', 'StrictAcceptanceTests', 'MergeAcceptanceTests', 'CrossFormatRoundTripTests', 'DuplicateIdConformanceTests',
            'NoServiceSaveTests', 'VbaRoundTripTests', 'CorpusDeckTests', 'ConversionMatrixTests', 'ChartCalibrationTests', 'DataApiEquivalenceTests', 'WorkbookScenarioTests', 'OfficeCheckDeckTests', 'OdfSchemaValidationTests'
        $environment = @{ POWERSHARP_POWERPOINT_DECKS = $c.Decks; POWERSHARP_ODP_OUTPUT = (New-StepFolder (Join-Path $c.Decks 'odp')); POWERSHARP_CHECK_DECKS = (New-StepFolder (Join-Path $c.Results 'animations')) }
        $runs = @()
        $runs += Invoke-Tests $c 'tests/PowerSharp.Conformance' (($names | ForEach-Object { "FullyQualifiedName~$_" }) -join '|') $environment
        $runs += Invoke-Tests $c 'tests/PowerSharp.Conformance' 'FullyQualifiedName~Pdf.FileSizeTests' @{ POWERSHARP_PDF_SIZE_DECKS = (New-StepFolder (Join-Path $c.Results 'pdf-sizes')) }
        $runs += Invoke-Tests $c 'tests/PowerSharp.Integration.Tests' 'FullyQualifiedName~GenerateCheckDecks|FullyQualifiedName~Pictures.PowerPointOpenTests' $environment
        $runs += Invoke-Tests $c 'tools/PowerSharp.CorpusGen.Tests' 'FullyQualifiedName~CompatFixturesTests' $environment
        $runs += Invoke-Tests $c 'tests/PowerSharp.Tests' 'FullyQualifiedName~SignatureDeckTests' $environment
        $runs += Invoke-Tests $c 'tests/PowerSharp.Rendering.Tests' 'FullyQualifiedName~.Visual.|FullyQualifiedName~.DocumentModel.' @{ POWERSHARP_VISUAL_OUT = $c.Pictures }
        $files = @(Get-ChildItem -LiteralPath $c.Decks, $c.Pictures -Recurse -File).Count
        $status = if ($files -eq 0) { 'failed' } elseif (@($runs | Where-Object { $_.exitCode -ne 0 }).Count) { 'partly' } else { 'done' }
        New-Outcome $status "$files files written" $runs
    }

    $steps += Step 'open' 'Open every written file in PowerPoint without a repair' 'T16.02.03 T18.01.05 T22.26.03 T23.22.03 T32.17.02 T36.15.05' 'Windows PowerPoint Decks' 60 {
        param($c)
        $jobs = @(); $left = @()
        foreach ($file in Get-ChildItem -LiteralPath $c.Decks -Recurse -File | Sort-Object FullName) {
            if ('.pptx', '.pptm', '.potx', '.ppsx', '.ppt', '.pps', '.odp', '.pptxflatxml' -notcontains $file.Extension) { continue }
            $id = $file.FullName.Substring($c.Decks.Length + 1).Replace('\', '/')
            $path = $file.FullName
            if ($file.Extension -eq '.pptxflatxml') { $path = Join-Path (New-StepFolder (Join-Path $c.Out 'flat')) "$($file.BaseName).xml"; Copy-Item -LiteralPath $file.FullName -Destination $path -Force }
            # A password question or a server of a control waits for a person.
            if ($id -match 'encrypted|password|activex') { $left += $id; continue }
            # Decks that try the reader, with values that PowerPoint refuses for a reason: measures at the limit of the schema, names of guides that nobody defined, handmade ink, objects without data and frames
            # of an unknown namespace. The files that PowerSharp writes for a person have none of them. PowerPoint refuses the originals of the two strict decks too (their notes in the corpus manifest).
            if ('corpora/formatting/formatting-effects.pptx', 'corpora/objects/objects-ink.pptx', 'corpora/objects/objects-ole.pptx', 'corpora/shapes/shapes-compatibility.pptx', 'corpora/shapes/shapes-custom-geometry.pptx',
                'strict/team-authored_placeholder-patched-cameo.pptx', 'strict/team-authored_placeholder-patched-layout-header-slide-image.pptx' -contains $id) { $left += $id; continue }
            $jobs += [ordered]@{ id = $id; op = 'open'; file = $path }
        }
        # A damaged file that PowerPoint has to refuse: without it nobody knows whether the run sees a repair.
        $damaged = Join-Path $c.Out 'control-damaged.pptx'
        $good = Get-ChildItem -LiteralPath (Join-Path $c.Decks 'features') -Filter *.pptx | Select-Object -First 1
        $bytes = [IO.File]::ReadAllBytes($good.FullName)
        [IO.File]::WriteAllBytes($damaged, $bytes[0..([int] ($bytes.Length / 2))])
        $jobs += [ordered]@{ id = 'control-damaged.pptx'; op = 'open'; file = $damaged; refuse = $true }
        $results = @(Invoke-OfficeJobs 'PowerPoint' $jobs (Join-Path $c.Out 'jobs') $c.Seconds)
        $kinds = @($results | Group-Object { $_.id -replace '/?[^/]*$', '' } | ForEach-Object { [ordered]@{ folder = $_.Name; outcomes = (Get-Outcomes $_.Group) } })
        Get-StepOutcome $results 'files opened as expected' ([ordered]@{ folders = $kinds; leftOut = $left })
    }

    $steps += Step 'open-tests' 'The open checks of the test suites, as the nightly job runs them' 'T16.02.03 T18.01.05 T36.15.05 T36.15.01' 'Windows PowerPoint Build Corpus' 60 {
        param($c)
        $tool = Join-Path $c.Repository 'tools\reference-render\bin\Release\net10.0\powersharp-reference-render.dll'
        $filter = 'FullyQualifiedName~PowerSharp.Conformance.RoundTrip.PowerPointOpenCheckTests|FullyQualifiedName~ChartPowerPointOpenTests|FullyQualifiedName~MergeAcceptanceTests.EveryMerge_OpensInPowerPoint|FullyQualifiedName~NoServiceSaveTests.EveryLayout_OpensInPowerPoint|FullyQualifiedName~SmartArt.PowerPointOpenTests'
        $run = Invoke-Tests $c 'tests/PowerSharp.Conformance' $filter @{ POWERSHARP_REFERENCE_RENDER = $tool } 14400
        New-Outcome $(if ($run.exitCode -eq 0) { 'done' } else { 'failed' }) $run.summary $run
    }

    $steps += Step 'compat' 'Open the compatibility corpus in PowerPoint' 'T35.15.02' 'Windows Sdk PowerPoint Build' 3 {
        param($c)
        $log = Join-Path $c.Out 'compat.log.txt'
        $tool = Join-Path $c.Repository 'tools\reference-render\bin\Release\net10.0\powersharp-reference-render.dll'
        $code = Invoke-Program 'dotnet' @('run', (Join-Path $c.Repository 'tools/CompatRunner/PowerPointOpenCheck.cs'), '--', '--out', (Join-Path $c.Out 'decks'), '--tool', $tool) $log 1800
        New-Outcome $(if ($code -eq 0) { 'done' } else { 'failed' }) "$(@(Read-LogLines $log | Where-Object { $_ -like '| *' }) -join ' ')"
    }

    $steps += Step 'animations' 'Compare the animation pane with what the decks hold' 'T22.26.03' 'Windows PowerPoint Decks' 10 {
        param($c)
        $results = @(Invoke-OfficeScript $c 'PowerPoint' 'tools/PowerPointCheck/Check-Animations.ps1' @((Join-Path $c.Results 'animations'), (Join-Path $c.Out 'animations.tsv')) 1800)
        Get-StepOutcome $results 'runs' @($results | ForEach-Object { $_.output })
    }

    $steps += Step 'pictures' 'Reference pictures of the decks of the visual tests, and the comparison' 'T07.23.03 T09.23.01 T09.23.03 T09.23.04 T10.09.05 T10.10.06 T10.12.03 T10.13.03 T10.14.04 T10.15.04 T10.23.01 T10.23.02 T10.23.03 T10.23.04 T12.23.03 T12.23.04 T14.26.05 T15.15.06 T15.22.01 T17.09.04 T19.21.02 T24.06.08 T24.23.03 T24.24.03 T24.26.03 T24.26.04 T24.26.05 T24.26.06' 'Windows PowerPoint Decks' 30 {
        param($c)
        $folder = New-StepFolder (Join-Path $c.Out 'pictures')
        $jobs = @()
        foreach ($deck in (Read-JsonFile (Join-Path $c.Repository 'corpus/visual/generated-decks.json')).decks) {
            $file = Join-Path $c.Pictures "$($deck.name).pptx"
            $kind = Get-Value $deck 'windows' 'slides'
            if ($kind -eq 'none' -or -not (Test-Path -LiteralPath $file)) { continue }
            $pdf = Join-Path $c.Out "$($deck.name).pdf"
            switch ($kind) {
                'handout' { $jobs += [ordered]@{ id = $deck.name; op = 'pdf'; file = $file; out = $pdf; handout = $deck.output; order = $deck.order; pictures = (Join-Path $folder $deck.name); width = (Get-Value $deck 'width' 540) } }
                { $_ -in 'notes', 'pdf' } { $jobs += [ordered]@{ id = $deck.name; op = 'pages'; file = $file; out = (Join-Path $folder $deck.name); width = (Get-Value $deck 'width' 1280); handout = $(if ($kind -eq 'notes') { 5 } else { 1 }); seconds = 300 } }
                'print' { $jobs += [ordered]@{ id = $deck.name; op = 'print'; file = $file; out = $pdf; color = $deck.color; pictures = (Join-Path $folder $deck.name); width = 1280 } }
                default { $jobs += [ordered]@{ id = $deck.name; op = 'pictures'; file = $file; out = (Join-Path $folder $deck.name); width = (Get-Value $deck 'width' 1280); average = (Get-Value $deck 'average' $(if (Get-Value $deck 'width' 0) { 1 } else { 6 })); seconds = 300 } }
            }
        }
        $results = @(Invoke-OfficeJobs 'PowerPoint' $jobs (Join-Path $c.Out 'jobs') $c.Seconds)
        foreach ($result in $results | Where-Object { $_.outcome -eq 'ok' }) {
            $pictures = Join-Path $folder $result.id
            if (Test-Path -LiteralPath $pictures) { New-ZipFile $pictures (Join-Path $c.Additions "visual/$($result.id)-reference.zip") }
            else { $null = New-StepFolder (Join-Path $c.Additions 'visual'); Copy-Item -LiteralPath (Join-Path $c.Out "$($result.id).pdf") -Destination (Join-Path $c.Additions 'visual') }
        }
        $compare = Invoke-Tests $c 'tests/PowerSharp.Rendering.Tests' 'FullyQualifiedName~InPowerPoint|FullyQualifiedName~OfPowerPoint' @{ POWERSHARP_VISUAL_REFERENCE = $folder }
        Get-StepOutcome $results 'decks drawn' $compare
    }

    $steps += Step 'visual-corpus' 'Pictures of the slides that stand for a chapter: scenes, equations and old files' 'T19.21.01 T22.27.01 T24.26.01' 'Windows PowerPoint Build Corpus Decks' 60 {
        param($c)
        $problem = Get-SessionProblem @(Get-SessionInfo) $c.RemoteSession
        if ($problem) { return New-Outcome 'failed' $problem }
        $folder = New-StepFolder (Join-Path $c.Out 'pictures')
        $inputs = New-StepFolder (Join-Path $c.Out 'inputs')
        $files = @{}
        foreach ($file in Get-CorpusFiles $c.Repository) { $files[$file.Id] = $file }
        $jobs = @()
        $wanted = @()
        foreach ($deck in (Read-JsonFile (Join-Path $c.Repository 'corpus/visual/scene/manifest.json')).decks) { $wanted += [pscustomobject]@{ Set = 'scene'; Id = $deck.id; Width = 2000; Only = @($deck.slides.PSObject.Properties.Name | ForEach-Object { [int] $_ }) } }
        foreach ($n in 1..3) { $wanted += [pscustomobject]@{ Set = 'math'; Id = "team-authored/math-structures-$n"; Width = 1920; Only = @() } }
        foreach ($file in $files.Values | Where-Object { $_.Format -eq 'ppt' -and (Test-IsQuiet $_) -and -not (Test-IsOldFormat $_) } | Sort-Object Id) { $wanted += [pscustomobject]@{ Set = 'ppt'; Id = $file.Id; Width = 1280; Only = @() } }
        $missing = @()
        foreach ($one in $wanted) {
            $file = $files[$one.Id]
            if (-not $file -or -not (Test-Path -LiteralPath $file.Path)) { $missing += $one.Id; continue }
            $name = $one.Id.Substring($one.Id.IndexOf('/') + 1)
            $copy = Join-Path $inputs "$($one.Set)-$($file.Name).$($file.Format)"
            if (-not (Test-Path -LiteralPath $copy)) { Copy-Item -LiteralPath $file.Path -Destination $copy }
            $jobs += [ordered]@{ id = "$($one.Set)/$name"; op = 'pictures'; file = $copy; out = (Join-Path $folder "$($one.Set)/$name"); width = $one.Width; average = $(if ($one.Width -eq 1280) { 6 } else { 4 }); only = $one.Only; seconds = 300 }
        }
        # The files that PowerSharp wrote as PPT, for the comparison with the decks that they came from (RR-PPT-004).
        foreach ($file in Get-ChildItem -LiteralPath (Join-Path $c.Decks 'ppt/features') -Filter *.ppt -ErrorAction SilentlyContinue | Sort-Object Name) {
            $jobs += [ordered]@{ id = "ppt-written/$($file.BaseName)"; op = 'pictures'; file = $file.FullName; out = (Join-Path $folder "ppt-written/$($file.BaseName)"); width = 1280; average = 6; seconds = 300 }
            $source = Join-Path $c.Decks "features/$($file.BaseName).pptx"
            if (Test-Path -LiteralPath $source) { Copy-Item -LiteralPath $source -Destination (Join-Path (New-StepFolder (Join-Path $folder "ppt-written/$($file.BaseName)")) 'source.pptx') -Force }
        }
        $results = @(Invoke-OfficeJobs 'PowerPoint' $jobs (Join-Path $c.Out 'jobs') $c.Seconds)
        # Somebody may have connected meanwhile.
        $problem = Get-SessionProblem $results $c.RemoteSession
        if ($problem) { return New-Outcome 'failed' $problem }
        foreach ($set in 'scene', 'math', 'ppt', 'ppt-written') {
            $pictures = Join-Path $folder $set
            if (-not (Test-Path -LiteralPath $pictures)) { continue }
            $made = New-MadeWith @($results | Where-Object { $_.id -like "$set/*" })
            if ($made) { Write-JsonFile (Join-Path $pictures 'made-with.json') $made }
            New-ZipFile $pictures (Join-Path $c.Additions "visual/$set-reference.zip")
        }
        $compare = Invoke-Tests $c 'tests/PowerSharp.Rendering.Tests' 'FullyQualifiedName~SceneCorpus|FullyQualifiedName~MathVisualTests|FullyQualifiedName~PptVisualTests' @{ POWERSHARP_VISUAL_REFERENCE = $folder }
        Get-StepOutcome $results 'files drawn' ([ordered]@{ compare = $compare; notInTheStore = $missing })
    }

    $steps += Step 'metafiles' 'Windows draws the metafiles of the tests, and those that PowerPoint writes' 'T14.26.02' 'Windows PowerPoint Build Decks' 5 {
        param($c)
        $folder = New-StepFolder (Join-Path $c.Out 'pictures/metafiles')
        Copy-Item -Path (Join-Path $c.Pictures 'metafiles/*') -Destination $folder -Force
        $results = @(Invoke-OfficeScript $c 'PowerPoint' 'eng/windows/office/New-Metafiles.ps1' @($folder))
        $log = Join-Path $c.Out 'draw.log.txt'
        $code = Invoke-Program (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'office\Draw-Metafiles.ps1'), '-Folder', $folder) $log 900
        $results += [pscustomobject]@{ id = 'draw'; outcome = $(if ($code -eq 0) { 'ok' } else { 'failed' }); error = "exit code $code, see draw.log.txt" }
        New-ZipFile $folder (Join-Path $c.Additions 'visual/metafiles-reference.zip')
        $compare = Invoke-Tests $c 'tests/PowerSharp.Rendering.Tests' 'FullyQualifiedName~MetafileVisualTests' @{ POWERSHARP_VISUAL_REFERENCE = (Join-Path $c.Out 'pictures') }
        Get-StepOutcome $results 'runs' $compare
    }

    $steps += Step 'resave' 'PowerPoint saves the generated decks of pictures and charts, so that the corpus has its markup' 'T14.25.01 T16.02.01' 'Windows PowerPoint Decks' 15 {
        param($c)
        $jobs = @()
        foreach ($area in 'pictures', 'math', 'charts') {
            foreach ($file in Get-ChildItem -LiteralPath (Join-Path $c.Decks "corpora/$area"), (Join-Path $c.Decks $area) -Filter *.pptx -ErrorAction SilentlyContinue | Sort-Object Name) {
                foreach ($kind in @('', 24), @('-strict', 38)) {
                    $jobs += [ordered]@{ id = "$area/$($file.BaseName)$($kind[0])"; op = 'save'; file = $file.FullName; out = (Join-Path (New-StepFolder (Join-Path $c.Additions "resaved/$area")) "$($file.BaseName)$($kind[0]).pptx"); format = $kind[1] }
                }
            }
        }
        $folder = New-StepFolder (Join-Path $c.Additions 'pictures')
        $results = @(Invoke-OfficeJobs 'PowerPoint' $jobs (Join-Path $c.Out 'jobs') $c.Seconds)
        $results += @(Invoke-OfficeScript $c 'PowerPoint' 'eng/windows/office/New-PictureDecks.ps1' @($folder))
        Get-StepOutcome $results 'files saved' @($results | Where-Object { $_.PSObject.Properties.Name -contains 'output' } | ForEach-Object { $_.output })
    }

    $steps += Step 'chart-corpus' 'Charts with shapes of their own and with links to a workbook' 'T16.02.01' 'Windows PowerPoint Excel' 10 {
        param($c)
        $folder = New-StepFolder (Join-Path $c.Additions 'chart-corpus')
        $results = @(Invoke-OfficeScript $c 'PowerPoint' 'eng/windows/office/New-ChartCorpus.ps1' @($folder) 1200)
        Get-StepOutcome $results 'runs' @($results | ForEach-Object { $_.output })
    }

    $steps += Step 'pdf-sizes' 'The sizes of the PDF files that PowerPoint exports' 'T27.25.02' 'Windows PowerPoint Build Decks' 5 {
        param($c)
        $jobs = @()
        $folder = New-StepFolder (Join-Path $c.Out 'pdf')
        $decks = @(Get-ChildItem -LiteralPath (Join-Path $c.Results 'pdf-sizes') -Filter *.pptx -ErrorAction SilentlyContinue | Sort-Object Name)
        foreach ($file in $decks) { $jobs += [ordered]@{ id = $file.BaseName; op = 'pdf'; file = $file.FullName; out = (Join-Path $folder "$($file.BaseName).pdf"); seconds = 600 } }
        $results = @(Invoke-OfficeJobs 'PowerPoint' $jobs (Join-Path $c.Out 'jobs') $c.Seconds)
        $good = @($results | Where-Object { $_.outcome -eq 'ok' })
        if ($good.Count -eq 0) { return Get-StepOutcome $results 'decks exported' }
        $sizes = @(foreach ($result in $good) {
                $file = $decks | Where-Object { $_.BaseName -eq $result.id }
                [ordered]@{ deck = $result.id; sha256 = ([IO.File]::ReadAllText([IO.Path]::ChangeExtension($file.FullName, '.sha256'))); powerPointBytes = $result.bytes; platform = "PowerPoint $($result.version) build $($result.build) for Windows" }
            })
        $target = Join-Path $c.Out 'pdf-sizes.json'
        Write-JsonFile $target ([ordered]@{ decks = $sizes })
        Publish-File $c $target 'corpus/perf/pdf-sizes.json'
        $compare = Invoke-Tests $c 'tests/PowerSharp.Conformance' 'FullyQualifiedName~Pdf.FileSizeTests'
        Get-StepOutcome $results 'decks exported' $compare
    }

    $steps += Step 'corpus-pictures' 'Truth baselines of the decks of the corpus' 'T36.15.01' 'Windows PowerPoint Build Corpus' 90 {
        param($c)
        $tool = Join-Path $c.Repository 'tools\reference-render\bin\Release\net10.0\powersharp-reference-render.dll'
        $runs = @()
        foreach ($format in 'pptx', 'ppt') {
            $code = Invoke-Program 'dotnet' @($tool, 'render', '--query', "format:$format and not hostile and not malformed", '--root', $c.Repository, '--record', '--store', (New-StepFolder (Join-Path $c.Additions 'store')), '--timeout', [string] $c.Seconds) (Join-Path $c.Out "$format.log.txt") 14400
            $runs += [ordered]@{ format = $format; exitCode = $code }
        }
        $status = if (@($runs | Where-Object { $_.exitCode -eq 0 }).Count -eq $runs.Count) { 'done' } elseif (@($runs | Where-Object { $_.exitCode -le 1 -and $_.exitCode -ge 0 }).Count) { 'partly' } else { 'failed' }
        New-Outcome $status "exit codes $(($runs | ForEach-Object { $_.exitCode }) -join ' and ') (1: a file failed, see the log)" $runs
    }

    $steps += Step 'runner' 'Verify the settings of a reference runner' 'T36.15.02' 'Windows PowerPoint' 1 {
        param($c)
        $log = Join-Path $c.Out 'verify.txt'
        $code = Invoke-Program (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $c.Repository 'eng\reference-runner\Provision.ps1'), '-Step', 'Verify') $log 300
        New-Outcome $(if ($code -eq 0) { 'done' } else { 'partly' }) $(if ($code -eq 0) { 'the account is a reference runner' } else { 'not prepared as a reference runner; steps/runner/verify.txt says what differs' })
    }

    $steps += Step 'axes' 'Read the scales of the axes, date axes included' 'T16.16.06 T17.07.01' 'Windows PowerPoint Corpus' 15 {
        param($c)
        $decks = New-StepFolder (Join-Path $c.Out 'decks')
        $archive = Get-CorpusFiles $c.Repository | Where-Object { $_.Id -eq 'team-authored/axis-scaling' }
        Copy-Item -LiteralPath $archive.Path -Destination (Join-Path $c.Out 'axis-scaling.zip')
        Expand-Archive -LiteralPath (Join-Path $c.Out 'axis-scaling.zip') -DestinationPath $decks -Force
        foreach ($file in Get-ChildItem -LiteralPath $decks -Recurse -Filter *.pptx | Where-Object { $_.DirectoryName -ne $decks }) { Move-Item -LiteralPath $file.FullName -Destination $decks -Force }
        $results = @(Invoke-OfficeScript $c 'PowerPoint' 'eng/windows/office/Measure-Axes.ps1' @($decks, (Join-Path $c.Out 'windows.json')) 3600)
        if ($results[0].outcome -eq 'ok') { Publish-File $c (Join-Path $c.Out 'windows.json') 'corpus/charts/axis-scaling/windows.json' }
        Get-StepOutcome $results 'runs' @($results | ForEach-Object { $_.output })
    }

    $steps += Step 'smartart' 'Colors, quick styles and missing layouts of SmartArt' 'T18.16.03 T18.16.04 T18.27.01 T18.28.04' 'Windows PowerPoint' 30 {
        param($c)
        $results = @(Invoke-OfficeScript $c 'PowerPoint' 'eng/windows/office/New-SmartArtDecks.ps1' @((New-StepFolder (Join-Path $c.Additions 'smartart'))) 3600)
        Get-StepOutcome $results 'runs' @($results | ForEach-Object { $_.output })
    }

    $steps += Step 'smartart-corpus' 'Every layout of SmartArt with 1, 3, 7 and 12 nodes, and the comparison' 'T18.27.01 T18.28.01' 'Windows PowerPoint Build' 90 {
        param($c)
        $folder = New-StepFolder (Join-Path $c.Additions 'smartart-corpus')
        $results = @(Invoke-OfficeScript $c 'PowerPoint' 'eng/windows/office/New-SmartArtCorpus.ps1' @($folder) 9000)
        New-ZipFile $folder (Join-Path $c.Additions 'visual/smartart-corpus-reference.zip')
        $compare = Invoke-Tests $c 'tests/PowerSharp.Rendering.Tests' 'FullyQualifiedName~SmartArtVisualTests' @{ POWERSHARP_VISUAL_REFERENCE = $c.Additions }
        Get-StepOutcome $results 'runs' ([ordered]@{ output = @($results | ForEach-Object { $_.output }); compare = $compare })
    }

    $steps += Step 'smartart-edits' 'Edits of SmartArt nodes and changes of whole graphics in PowerPoint' 'T18.27.03' 'Windows PowerPoint Build' 20 {
        param($c)
        $folder = New-StepFolder (Join-Path $c.Additions 'smartart-edits')
        $results = @(Invoke-OfficeScript $c 'PowerPoint' 'eng/windows/office/New-SmartArtEdits.ps1' @($folder) 1800)
        if ($results[0].outcome -eq 'ok') { Publish-File $c (Join-Path $folder 'nodes.json') 'docs/research/windows/smartart-edits.json' }
        foreach ($layout in 'default', 'orgChart1', 'hierarchy1', 'hierarchy2', 'process1', 'cycle2') { $results += @(Invoke-OfficeScript $c 'PowerPoint' 'eng/windows/office/New-SmartArtChanges.ps1' @($folder, $layout) 1800) }
        if (-not @($results | Where-Object { $_.outcome -ne 'ok' }).Count) { Publish-File $c (Join-Path $folder 'changes.json') 'docs/research/windows/smartart-changes.json' }
        $compare = Invoke-Tests $c 'tests/PowerSharp.Conformance' 'FullyQualifiedName~SmartArt.EditScenarioTests|FullyQualifiedName~SmartArt.ChangeScenarioTests' @{ POWERSHARP_SMARTART_EDITS = $folder }
        Get-StepOutcome $results 'runs' ([ordered]@{ output = @($results | ForEach-Object { $_.output }); compare = $compare })
    }

    $steps += Step 'chart-edits' 'Edits of chart data in PowerPoint and Excel' 'T16.03.01 T16.17.08' 'Windows PowerPoint Excel Decks' 15 {
        param($c)
        $jobs = @()
        foreach ($suite in 'chart-data-api', 'chart-workbooks') {
            $target = New-StepFolder (Join-Path $c.Additions $suite)
            foreach ($file in Get-ChildItem -LiteralPath (Join-Path $c.Decks $suite) -Filter *.before.pptx -ErrorAction SilentlyContinue | Sort-Object Name) {
                $scenario = $file.Name -replace '\.before\.pptx$', ''
                Copy-Item -LiteralPath $file.FullName -Destination $target -Force
                $jobs += [ordered]@{ id = "$suite/$scenario"; op = 'script'; script = (Join-Path $PSScriptRoot 'office/Edit-ChartData.ps1'); arguments = @($file.FullName, (Join-Path $target "$scenario.after.pptx"), $scenario) }
            }
        }
        $results = @(Invoke-OfficeJobs 'PowerPoint' $jobs (Join-Path $c.Out 'jobs') $c.Seconds)
        Get-StepOutcome $results 'scenarios saved'
    }

    $steps += Step 'comments' 'The places of comments, and which kind this PowerPoint writes' 'T07.16.07' 'Windows PowerPoint' 2 {
        param($c)
        $folder = New-StepFolder (Join-Path $c.Additions 'comments')
        $results = @(Invoke-OfficeScript $c 'PowerPoint' 'eng/windows/office/Measure-Comments.ps1' @($folder))
        Publish-File $c (Join-Path $folder 'comments-positions.json') 'docs/research/windows/comments.json'
        Get-StepOutcome $results 'scripts' @($results | ForEach-Object { $_.output })
    }

    $steps += Step 'autofit' 'Text that PowerPoint shrinks' 'T12.25.04' 'Windows PowerPoint' 15 {
        param($c)
        $folder = New-StepFolder (Join-Path $c.Additions 'autofit')
        $results = @(Invoke-OfficeScript $c 'PowerPoint' 'eng/windows/office/New-AutofitDecks.ps1' @($folder) 1800)
        if ($results[0].outcome -eq 'ok') { Publish-File $c (Join-Path $folder 'autofit.json') 'docs/research/windows/autofit.json' }
        Get-StepOutcome $results 'runs' @($results | ForEach-Object { $_.output })
    }

    $steps += Step 'corrections' 'Picture corrections that PowerPoint bakes' 'T10.13.01' 'Windows PowerPoint' 5 {
        param($c)
        $folder = New-StepFolder (Join-Path $c.Additions 'picture-corrections')
        $results = @(Invoke-OfficeScript $c 'PowerPoint' 'eng/windows/office/New-PictureCorrections.ps1' @($folder))
        if ($results[0].outcome -eq 'ok') { Publish-File $c (Join-Path $folder 'picture-corrections.json') 'docs/research/windows/picture-corrections.json' }
        Get-StepOutcome $results 'runs' @($results | ForEach-Object { $_.output })
    }

    $steps += Step 'conversions' 'PowerPoint converts the corpus: ODP and PPT to PPTX, PPTX to Strict, flat XML and PDF' 'T22.26.01 T23.25.03 T36.19.04' 'Windows PowerPoint Corpus' 60 {
        param($c)
        $kinds = @(
            @{ From = 'odp'; Name = 'odp-to-pptx'; Format = 24; Extension = 'pptx' }, @{ From = 'ppt'; Name = 'ppt-to-pptx'; Format = 24; Extension = 'pptx' },
            @{ From = 'pptx'; Name = 'strict'; Format = 38; Extension = 'pptx' }, @{ From = 'pptx'; Name = 'flat-xml'; Format = 34; Extension = 'xml' })
        $inputs = New-StepFolder (Join-Path $c.Out 'inputs')
        $jobs = @()
        foreach ($file in Get-CorpusFiles $c.Repository | Where-Object { (Test-Path -LiteralPath $_.Path) -and (Test-IsQuiet $_) -and -not (Test-IsOldFormat $_) }) {
            foreach ($kind in $kinds | Where-Object { $_.From -eq $file.Format }) {
                $copy = Join-Path $inputs "$($file.Name).$($file.Format)"
                if (-not (Test-Path -LiteralPath $copy)) { Copy-Item -LiteralPath $file.Path -Destination $copy }
                $jobs += [ordered]@{ id = "$($kind.Name)/$($file.Name)"; op = 'save'; file = $copy; out = (Join-Path (New-StepFolder (Join-Path $c.Additions $kind.Name)) "$($file.Name).$($kind.Extension)"); format = $kind.Format }
            }
            if ($file.Format -eq 'pptx') { $jobs += [ordered]@{ id = "pdf/$($file.Name)"; op = 'pdf'; file = (Join-Path $inputs "$($file.Name).pptx"); out = (Join-Path (New-StepFolder (Join-Path $c.Additions 'pdf')) "$($file.Name).pdf") } }
        }
        $results = @(Invoke-OfficeJobs 'PowerPoint' $jobs (Join-Path $c.Out 'jobs') $c.Seconds)
        $sizes = @($results | Where-Object { $_.id -like 'pdf/*' -and $_.outcome -eq 'ok' } | ForEach-Object { [ordered]@{ deck = $_.id.Substring(4); bytes = $_.bytes } })
        Get-StepOutcome $results 'files converted' ([ordered]@{ pdfSizes = $sizes })
    }

    $steps += Step 'protection' 'Decks with passwords and other protection that PowerPoint writes' 'T21.14.04 T32.15.01' 'Windows PowerPoint' 5 {
        param($c)
        $folder = New-StepFolder (Join-Path $c.Additions 'security')
        $results = @(Invoke-OfficeScript $c 'PowerPoint' 'eng/windows/office/New-ProtectionFixtures.ps1' @($folder)) + @(Invoke-OfficeScript $c 'PowerPoint' 'eng/interop/make-encryption-fixtures.ps1' @($folder))
        Get-StepOutcome $results 'scripts' @($results | ForEach-Object { $_.output })
    }

    $steps += Step 'security-tests' 'PowerPoint opens what PowerSharp encrypted' 'T21.14.04 T32.15.02' 'Windows PowerPoint Build Corpus' 15 {
        param($c)
        $environment = @{ POWERSHARP_POWERPOINT_WRAPPER = (Join-Path $PSScriptRoot 'Invoke-PowerPoint.ps1'); PSExecutionPolicyPreference = 'Bypass' }
        $run = Invoke-Tests $c 'tests/PowerSharp.Tests' 'FullyQualifiedName~Security.Interop.AgileEncryptionInteropTests|FullyQualifiedName~Security.Interop.PptEncryptionInteropTests' $environment
        New-Outcome $(if ($run.exitCode -eq 0) { 'done' } else { 'failed' }) $run.summary $run
    }

    $steps += Step 'escrow' 'Encryption for a certificate, in both directions' 'T32.17.03' 'Windows PowerPoint Build Escrow' 5 {
        param($c)
        $environment = @{ POWERSHARP_POWERPOINT_WRAPPER = (Join-Path $PSScriptRoot 'Invoke-PowerPoint.ps1'); PSExecutionPolicyPreference = 'Bypass' }
        $run = Invoke-Tests $c 'tests/PowerSharp.Tests' 'FullyQualifiedName~Security.Interop.CertificateEncryptionInteropTests' $environment
        New-Outcome $(if ($run.exitCode -eq 0) { 'done' } else { 'failed' }) $run.summary $run
    }

    $steps += Step 'signatures' 'What PowerPoint says about signatures of PowerSharp' 'T32.06.07 T32.15.02' 'Windows PowerPoint Decks' 5 {
        param($c)
        $report = Join-Path $c.Out 'signatures.json'
        $results = @(Invoke-OfficeScript $c 'PowerPoint' 'eng/interop/verify-signature-in-powerpoint.ps1' @((Join-Path $c.Decks 'signed/pptx'), $report))
        $answers = @(Read-JsonFile $report | ForEach-Object { $_ })
        $data = @(foreach ($answer in $answers) { [ordered]@{ file = $answer.file; opened = $answer.opened; count = $answer.count; error = $answer.error; signatures = @($answer.signatures | Select-Object isSigned, isValid, detailsIsValid, contentResults, certificateResults) } })
        $outcome = Get-StepOutcome $results 'runs' $data
        if ($outcome.status -eq 'done') {
            # The content of a deck is valid (3), and that of one changed after signing is modified (4).
            $right = @($answers | Where-Object { $_.count -eq 1 -and "$($_.signatures[0].contentResults)" -eq $(if ($_.file -like '*.changed.*') { '4' } else { '3' }) })
            if ($right.Count -ne $answers.Count) { $outcome.status = 'partly' }
            $outcome.note = "PowerPoint judges the content of $($right.Count) of $($answers.Count) signed decks right"
        }
        $outcome
    }

    $steps += Step 'macros' 'Macro projects: decks that PowerPoint writes, and edited ones that it compiles' 'T33.10.03 T33.10.04' 'Windows PowerPoint Decks VbaTrust' 5 {
        param($c)
        $folder = New-StepFolder (Join-Path $c.Additions 'vba')
        $results = @(Invoke-OfficeScript $c 'PowerPoint' 'eng/windows/office/New-VbaDecks.ps1' @($folder) 300)
        $results += @(Invoke-OfficeScript $c 'PowerPoint' 'eng/interop/run-macro-in-powerpoint.ps1' @((Join-Path $c.Decks 'vba-recompile'), (Join-Path $c.Out 'recompile.json')) 300 '' $true)
        Get-StepOutcome $results 'scripts' ([ordered]@{ output = @($results | ForEach-Object { $_.output }); recompile = (Read-JsonFile (Join-Path $c.Out 'recompile.json')) })
    }

    $steps += Step 'workbooks' 'Excel opens the workbooks of the written charts without a repair' 'T16.03.02' 'Windows Excel Decks' 20 {
        param($c)
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $folder = New-StepFolder (Join-Path $c.Out 'workbooks')
        $jobs = @()
        foreach ($file in Get-ChildItem -LiteralPath $c.Decks, $c.Pictures -Recurse -Filter *.pptx | Sort-Object FullName) {
            if ($file.BaseName -eq 'objects-ole') { continue }   # its workbook is a ZIP file without entries, on purpose
            $zip = $null
            try { $zip = [IO.Compression.ZipFile]::OpenRead($file.FullName) } catch { continue }
            try {
                foreach ($entry in $zip.Entries | Where-Object { $_.FullName -match '^ppt/embeddings/.*\.xlsx$' }) {
                    $name = "$($file.Directory.Name)-$($file.BaseName)-$($entry.Name)"
                    $path = Join-Path $folder $name
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path, $true)
                    $jobs += [ordered]@{ id = $name; op = 'book'; file = $path }
                }
            }
            finally { $zip.Dispose() }
        }
        $results = @(Invoke-OfficeJobs 'Excel' $jobs (Join-Path $c.Out 'jobs') $c.Seconds)
        Get-StepOutcome $results 'workbooks opened'
    }

    $steps += Step 'excel' 'Widths and heights, number formats, fixtures and charts of Excel' 'T31.26.04 T31.26.06 T31.29.06' 'Windows Excel' 15 {
        param($c)
        $folder = New-StepFolder (Join-Path $c.Additions 'excel')
        $same = Join-Path $c.Out 'cells.tsv'
        $results = @(Invoke-OfficeScript $c 'Excel' 'eng/windows/office/Measure-ExcelSheets.ps1' @($folder))
        $results += @(Invoke-OfficeScript $c 'Excel' 'eng/windows/office/Measure-NumberFormats.ps1' @((Join-Path $c.Repository 'corpus/charts/numfmt/cells.tsv'), $same, (Join-Path $c.Out 'cells-differ.tsv')))
        $results += @(Invoke-OfficeScript $c 'Excel' 'eng/windows/office/New-ExcelFixtures.ps1' @($folder))
        $more = New-StepFolder (Join-Path $c.Additions 'excel-import')
        foreach ($part in 'richtext', 'names', 'chartsheets', 'dates1904', 'charts') {
            $results += @(Invoke-OfficeScript $c 'Excel' 'eng/windows/office/New-ExcelImportFixtures.ps1' @($more, $part))
        }
        if (-not @($results[3..7] | Where-Object { $_.outcome -ne 'ok' }).Count) {
            foreach ($facts in Get-ChildItem -LiteralPath $more -Filter *.json) { Publish-File $c $facts.FullName "corpus/fixtures/import/excel/$($facts.Name)" }
        }
        Publish-File $c (Join-Path $folder 'widths.json') 'docs/research/windows/excel-widths.json'
        if ($results[1].outcome -eq 'ok') { Publish-File $c $same 'corpus/charts/numfmt/excel/cells.tsv' }
        Get-StepOutcome $results 'scripts' @($results | ForEach-Object { $_.output })
    }

    $steps += Step 'xaml' 'WPF loads the XAML pages and draws them like the XPS file' 'T30.24.03' 'Windows Build Decks' 10 {
        param($c)
        $cli = @(Get-ChildItem -LiteralPath (Join-Path $c.Repository 'src/PowerSharp.Cli/bin/Release') -Recurse -Filter '*.runtimeconfig.json')[0]
        $dll = $cli.FullName -replace '\.runtimeconfig\.json$', '.dll'
        $jobs = @(); $problems = @()
        foreach ($file in @(Get-ChildItem -LiteralPath (Join-Path $c.Decks 'features') -Filter *.pptx) + @(Get-ChildItem -LiteralPath $c.Pictures -Filter *.pptx)) {
            $target = New-StepFolder (Join-Path $c.Out "pages/$($file.BaseName)")
            Get-ChildItem -LiteralPath $target -File | Where-Object { '.xaml', '.xps' -contains $_.Extension } | Remove-Item -Force   # those of an earlier run
            $xps = Join-Path $target 'deck.xps'
            $codes = @(
                (Invoke-Program 'dotnet' @($dll, 'convert', $file.FullName, '--to', 'xaml', '-o', (Join-Path $target 'page.xaml'), '--overwrite') (Join-Path $target 'xaml.log.txt') 300),
                (Invoke-Program 'dotnet' @($dll, 'convert', $file.FullName, '--to', 'xps', '-o', $xps, '--overwrite') (Join-Path $target 'xps.log.txt') 300))
            $pages = @(Get-ChildItem -LiteralPath $target -Recurse -Filter *.xaml | Sort-Object { [int] ('0' + [regex]::Match($_.BaseName, '\d+$').Value) } | ForEach-Object { $_.FullName })
            if (@($codes | Where-Object { $_ -ne 0 }).Count -or $pages.Count -eq 0) { $problems += $file.BaseName; continue }
            $jobs += [ordered]@{ name = $file.BaseName; xaml = $pages; xps = $xps }
        }
        Write-JsonFile (Join-Path $c.Out 'jobs.json') @($jobs)
        $log = Join-Path $c.Out 'wpf.log.txt'
        $null = Invoke-Program (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'office\Check-Xaml.ps1'), '-JobsPath', (Join-Path $c.Out 'jobs.json'), '-Out', $c.Out) $log 1800
        $pages = @(Read-JsonFile (Join-Path $c.Out 'xaml.json') | ForEach-Object { $_ })
        $blank = @($pages | Where-Object { $_.error -like 'WPF drew nothing*' } | ForEach-Object { $_.error } | Select-Object -First 1)
        if ($blank) { return New-Outcome 'failed' $blank[0] }
        $good = @($pages | Where-Object { $_.loaded -and $_.ssim -ge 0.97 }).Count
        $status = if ($pages.Count -eq 0) { 'failed' } elseif ($good -eq $pages.Count -and $problems.Count -eq 0) { 'done' } else { 'partly' }
        New-Outcome $status "$good of $($pages.Count) pages load and are 0.97 or more like the XPS page" ([ordered]@{ notExported = $problems; low = @($pages | Where-Object { -not ($_.loaded -and $_.ssim -ge 0.97) }) })
    }

    $steps += Step 'ink' 'Windows saves known strokes in the old ink format' 'T22.28.03' 'Windows' 1 {
        param($c)
        $file = Join-Path (New-StepFolder (Join-Path $c.Additions 'ink')) 'isf-samples.json'
        $null = Invoke-Program (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'office\New-InkSamples.ps1'), '-Out', $file) (Join-Path $c.Out 'wpf.log.txt') 300
        $count = if (Test-Path -LiteralPath $file) { @(Read-JsonFile $file | ForEach-Object { $_ }).Count } else { 0 }
        New-Outcome $(if ($count) { 'done' } else { 'failed' }) "$count strokes saved"
    }

    $steps += Step 'privacy' 'Look for names and paths in everything that leaves this computer' '' 'Windows Sdk Build' 5 {
        param($c)
        $log = Join-Path $c.Out 'findings.txt'
        $dll = @(Get-ChildItem -LiteralPath (Join-Path $c.Repository 'tools/corpus/bin/Release') -Recurse -Filter '*.runtimeconfig.json')[0].FullName -replace '\.runtimeconfig\.json$', '.dll'
        $code = Invoke-Program 'dotnet' @($dll, 'privacy-scan', $c.Additions) $log 1800
        # The scan prints what it found; the lines with the name of the account are the ones that matter.
        $names = @($env:USERNAME, $c.OfficeName | Where-Object { $_ -and $_.Length -ge 3 })
        $lines = @(Read-LogLines $log)
        $own = @($lines | Where-Object { $line = $_; @($names | Where-Object { $line.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -ge 0 }).Count -gt 0 })
        New-Outcome $(if ($own.Count -eq 0 -and $code -ge 0) { 'done' } else { 'failed' }) "$($own.Count) findings name this account, $($lines.Count) lines in all; read steps/privacy/findings.txt before you give the files away"
    }
    $steps
}
