# Tasks that need a Windows PC

What is left of the backlog for Windows, PowerPoint for Windows, Excel and WPF. One script does everything that needs no person; this page lists what the PC needs, the command, and the clicks for the rest.

**State:** the first run on Windows was on 2026-12-30, with PowerPoint and Excel 16.0 build 20729. The self test passes there and in PowerShell 7 on a Mac; it calls nothing of Office. Run the self test first (below); it needs no Office and takes about a minute.

## What the PC needs besides the Git source

| What | Version | Cost | For |
|---|---|---|---|
| Windows | 10 22H2 or 11, x64, signed in on the desktop. No lock screen during the run | paid | everything |
| Git | any | free | the source |
| .NET SDK | 11.0.101 or a later 11.0 (`global.json`), and the .NET 10 runtime | free | everything |
| PowerPoint and Excel | Microsoft 365, activated and started once, signed in, first questions answered. Office 2019 or later does all but modern comments, effects of 3D models, ink replay and labels. The newest measurements were made with 16.0 build 20625 | paid | all steps but `xaml` |
| Corpus store | the folder `PowerSharp.CorpusStore`, beside the repository, about 150 MB | - | `corpus` and what follows |
| Internet | NuGet packages for the first build; nothing later | - | `build` |
| Free space | about 20 GB, a guess | - | build and results |
| DocRecrypt | the tool of Microsoft for Office passwords | free | `T32.17.03` only |
| Code-signing test certificate | self-signed, made below | free | signatures by hand |
| PowerPoint 95, 2003, 2007, 2010 | old licenses, best in a virtual machine without network | paid, second hand | five tasks at the end of this page |

PowerShell 7, Rust, Node and Python are not needed.

**The corpus store must be complete:** 358 files since 2026-12-29. An older copy on the PC has 338, so replace it. When a task has added files since then, bring the store up to date on the Mac before you copy it. Both folders have the same layout:

```bash
rsync -a --ignore-existing corpus/.cache/ ../PowerSharp.CorpusStore/
```

Do not add hostile or damaged files to the store by hand. The script leaves both groups out, because they must not come to a computer with a network (FR-TST-500).

## The command

```powershell
git clone <address of the repository> PowerSharp
cd PowerSharp
powershell -ExecutionPolicy Bypass -File eng\windows\Test-WindowsTasks.ps1
powershell -ExecutionPolicy Bypass -File eng\windows\Run-WindowsTasks.ps1 -Check
powershell -ExecutionPolicy Bypass -File eng\windows\Run-WindowsTasks.ps1
```

The last line is the run. The numbers of minutes in the script add up to about 12 hours; they are estimates that nobody has measured. Close PowerPoint and Excel before it, and do not use them meanwhile: the script works with a PowerPoint of its own and stops when another one is open.

- **Stopped or failed?** The same command goes on. Steps that are done are not done again (`-Again` does them again).
- **One step or task:** `-Only smartart` or `-Only T17.07.01`. **Without a step:** `-Skip conversions`. **What there is:** `-List`.
- **A question on the screen or a hang** ends after 120 seconds (`-Seconds`) for that file: the script ends the PowerPoint that it started and goes on with the next file.
- **Remote Desktop:** the step `visual-corpus` stops in a session that is not that of the PC's own screen, because PowerPoint has drawn some brackets of equations larger there. Sign in at the PC, or ask for it with `-RemoteSession`; `made-with.json` beside the pictures names the session (console, remote or disconnected) and its dots an inch. In a session that was disconnected WPF draws nothing, so the step that compares XAML pages stops there too.
- **Something is missing:** the step is `skipped`, with the reason. Install it and run again.

The script installs nothing and changes no setting. It asks PowerPoint to leave personal information out of what it saves, takes the names of the account, the computer and the folders out of the logs, and scans the new files at the end (step `privacy`).

## What to bring back

1. `git status` shows new files in `corpus/baselines`, `corpus/charts` and `docs/research/windows`. Look at `git diff`, commit them on a branch and push it.
2. Read `artifacts\windows\steps\privacy\findings.txt`. Then copy the folder `PowerSharp.CorpusStore.Additions`, beside the repository, to the Mac. **Never commit it**: the SmartArt decks in it hold definitions of Microsoft.
3. Copy `artifacts\windows` without `decks` and `visual`: `summary.md`, `tasks` with a log for each task, and `steps`.

An agent then takes the files into the corpus (`powersharp-corpus add`), compares, and closes the tasks. No task is finished by the run alone.

## Steps

| Step | What | Needs | Minutes |
|---|---|---|---|
| `build` | Build the library, the tests and the tools | Sdk | 25 |
| `corpus` | Copy the corpus files from the store and check their hashes | Store | 2 |
| `decks` | Let the tests write the decks that Office opens | Sdk Build Corpus | 20 |
| `open` | Open every written file in PowerPoint without a repair | PowerPoint Decks | 60 |
| `open-tests` | The open checks of the test suites, as the nightly job runs them | PowerPoint Build Corpus | 60 |
| `compat` | Open the compatibility corpus in PowerPoint | Sdk PowerPoint Build | 3 |
| `animations` | Compare the animation pane with what the decks hold | PowerPoint Decks | 10 |
| `pictures` | Reference pictures of the decks of the visual tests, and the comparison | PowerPoint Decks | 30 |
| `visual-corpus` | Pictures of the slides that stand for a chapter: scenes, equations and old files | PowerPoint Build Corpus Decks | 60 |
| `metafiles` | Windows draws the metafiles of the tests, and those that PowerPoint writes | PowerPoint Build Decks | 5 |
| `resave` | PowerPoint saves the generated decks of pictures and charts, so that the corpus has its markup | PowerPoint Decks | 15 |
| `chart-corpus` | Charts with shapes of their own and with links to a workbook | PowerPoint Excel | 10 |
| `pdf-sizes` | The sizes of the PDF files that PowerPoint exports | PowerPoint Build Decks | 5 |
| `corpus-pictures` | Truth baselines of the decks of the corpus | PowerPoint Build Corpus | 90 |
| `runner` | Verify the settings of a reference runner | PowerPoint | 1 |
| `axes` | Read the scales of the axes, date axes included | PowerPoint Corpus | 15 |
| `smartart` | Colors, quick styles and missing layouts of SmartArt | PowerPoint | 30 |
| `smartart-corpus` | Every layout of SmartArt with 1, 3, 7 and 12 nodes, and the comparison | PowerPoint Build | 90 |
| `smartart-edits` | Edits of SmartArt nodes and changes of whole graphics in PowerPoint | PowerPoint Build | 20 |
| `chart-edits` | Edits of chart data in PowerPoint and Excel | PowerPoint Excel Decks | 15 |
| `comments` | The places of comments, and which kind this PowerPoint writes | PowerPoint | 2 |
| `autofit` | Text that PowerPoint shrinks | PowerPoint | 15 |
| `corrections` | Picture corrections that PowerPoint bakes | PowerPoint | 5 |
| `conversions` | PowerPoint converts the corpus: ODP and PPT to PPTX, PPTX to Strict, flat XML and PDF | PowerPoint Corpus | 60 |
| `protection` | Decks with passwords and other protection that PowerPoint writes | PowerPoint | 5 |
| `security-tests` | PowerPoint opens what PowerSharp encrypted | PowerPoint Build Corpus | 15 |
| `escrow` | Encryption for a certificate, in both directions | PowerPoint Build Escrow | 5 |
| `signatures` | What PowerPoint says about signatures of PowerSharp | PowerPoint Decks | 5 |
| `macros` | Macro projects: decks that PowerPoint writes, and edited ones that it compiles | PowerPoint Decks VbaTrust | 5 |
| `workbooks` | Excel opens the workbooks of the written charts without a repair | Excel Decks | 20 |
| `excel` | Widths and heights, number formats, fixtures and charts of Excel | Excel | 15 |
| `xaml` | WPF loads the XAML pages and draws them like the XPS file | Build Decks | 10 |
| `ink` | Windows saves known strokes in the old ink format | Windows | 1 |
| `privacy` | Look for names and paths in everything that leaves this computer | Sdk Build | 5 |

`Store` is the corpus store; `Corpus`, `Build` and `Decks` are made by the first three steps. `VbaTrust` and `Escrow` are prepared by hand, below.

## The corpora of old formats

`eng/windows/Old-Formats.ps1` makes the PPT and ODF files of the corpus with the PPTX files and the pictures that belong to them ([ppt](../corpus/ppt.md), [odf](../corpus/odf.md)). It is no step of the run: it needs LibreOffice and `pdftoppm` beside PowerPoint and takes about five hours, in which others can use PowerPoint in between. The head of the script says what its stages do. Each goes on where it stopped.

## Task, step and what is left

73 tasks have a step. The last column says what the step does not do; where it is empty, the step gives everything that Windows has to give.

| Task | Step | Left after it |
|---|---|---|
| `T07.16.07` | `comments` | With Microsoft 365 the step makes modern comments and measures `p188:pos` (done, build 20729); the 2019 version writes legacy comments only. By hand: comments that a person adds on the text of a table cell and on a chart |
| `T07.23.03` | `pictures` | Handouts come as PDF; `pdftoppm` on the Mac makes the pictures |
| `T09.23.01` | `pictures` |  |
| `T09.23.03` | `pictures` |  |
| `T09.23.04` | `pictures` |  |
| `T10.09.05` | `pictures` |  |
| `T10.10.06` | `pictures` |  |
| `T10.12.03` | `pictures` | Done 2026-12-30 |
| `T10.13.01` | `corrections` | Done 2026-12-30 |
| `T10.13.03` | `pictures` |  |
| `T10.14.04` | `pictures` |  |
| `T10.15.04` | `pictures` |  |
| `T10.23.01` | `pictures` |  |
| `T10.23.02` | `pictures` | Done 2026-12-30 |
| `T10.23.03` | `pictures` | Done 2026-12-30 |
| `T10.23.04` | `pictures` | Done 2026-12-30 |
| `T12.23.03` | `pictures` | Done 2026-12-30 |
| `T12.23.04` | `pictures` | The PC needs the fonts of the decks; the test names those that are missing |
| `T12.25.04` | `autofit` | Done 2026-12-30 |
| `T14.25.01` | `resave` | An agent enters the files into `corpus/pictures/manifest.json`; decks of LibreOffice are made on any computer |
| `T14.26.02` | `metafiles` | Done 2026-12-31 |
| `T14.26.05` | `pictures` | Done 2026-12-30 |
| `T15.15.06` | `pictures` | The textures of pens need Microsoft 365 |
| `T15.22.01` | `pictures` | Done 2026-12-30 |
| `T16.02.01` | `resave`, `chart-corpus` | Done 2026-12-31 |
| `T16.02.03` | `open`, `open-tests` | Done 2026-12-31 |
| `T16.03.01` | `chart-edits` | Done 2026-12-31 |
| `T16.03.02` | `workbooks` | By hand: "Edit Data" in PowerPoint |
| `T16.16.06` | `axes` | By hand: region maps, which ask a map service |
| `T16.17.08` | `chart-edits` | Done 2026-12-31 |
| `T17.07.01` | `axes` |  |
| `T17.09.04` | `pictures` | Done 2026-12-30 |
| `T18.01.05` | `open`, `open-tests` | Done 2026-12-31 |
| `T18.16.03` | `smartart` |  |
| `T18.16.04` | `smartart` | Done 2026-12-31 |
| `T18.27.01` | `smartart`, `smartart-corpus` | Done 2026-12-31 |
| `T18.27.03` | `smartart-edits` | Done 2026-12-31. An agent judges the differences that `EditScenarioTests` and `ChangeScenarioTests` list after another run |
| `T18.28.01` | `smartart-corpus` |  |
| `T18.28.04` | `smartart` | An agent writes the comparison |
| `T19.21.01` | `visual-corpus` | Done 2026-12-31 |
| `T19.21.02` | `pictures` | Done 2026-12-30 |
| `T21.14.04` | `protection`, `security-tests` | Standard encryption needs PowerPoint 2007 |
| `T22.26.01` | `Old-Formats.ps1` | Files of PowerPoint 97 to 2010 and of PowerPoint for Mac: only a computer that has the version can write them |
| `T22.26.03` | `open`, `animations` |  |
| `T22.27.01` | `visual-corpus`, `Old-Formats.ps1` |  |
| `T22.28.03` | `ink` | The strokes of 2026-12-31 gave the Huffman tables. A deck of PowerPoint 2003, below |
| `T23.22.03` | `open` | The CI job |
| `T23.25.03` | `conversions` | Done 2026-12-31 |
| `T24.06.08` | `pictures` |  |
| `T24.23.03` | `pictures` |  |
| `T24.24.03` | `pictures` |  |
| `T24.26.01` | `visual-corpus` | Done 2026-12-31 |
| `T24.26.03` | `pictures` |  |
| `T24.26.04` | `pictures` | Done 2026-12-31 for notes pages and all kinds of handout, portrait pages in `NotesHandoutVisualTests` and landscape ones up to the last page in `LandscapePageVisualTests`. PowerPoint has no other of these pages: the layouts of comments and of a slide beside its notes are those of PowerSharp and have nothing to compare with |
| `T24.26.05` | `pictures` | Done 2026-12-30 |
| `T24.26.06` | `pictures` | Done 2026-12-30 |
| `T27.25.02` | `pdf-sizes` |  |
| `T30.24.03` | `xaml` |  |
| `T31.26.04` | `excel` | Done 2026-12-31 |
| `T31.26.06` | `excel` | Done 2026-12-31 |
| `T31.29.06` | `excel` | Done 2026-12-31. By hand: look at the import once for a release |
| `T32.06.07` | `signatures` | Done 2026-12-31, with a deck that PowerPoint signed |
| `T32.15.01` | `protection` | By hand: signatures with the algorithms other than RSA with SHA-256, and labels; standard encryption needs PowerPoint 2007 |
| `T32.15.02` | `security-tests`, `signatures` |  |
| `T32.17.02` | `open` | By hand: File, Info of the signed PPT. A PPT that PowerPoint signed is there |
| `T32.17.03` | `escrow` | Needs the preparation "Encryption for a certificate" |
| `T33.10.03` | `macros` | By hand: a locked project, a reference to another macro project, and code behind a slide. The signatures are there ([corpus/vba/manifest.json](../../corpus/vba/manifest.json)) |
| `T33.10.04` | `macros` |  |
| `T35.15.02` | `compat` | Done for 16.0 build 20729 on 2026-12-31. Each other version: a run on a PC that has it, and its row in the [matrix](../compat/powerpoint-matrix.md) |
| `T36.15.01` | `open-tests`, `corpus-pictures` |  |
| `T36.15.02` | `runner` | By hand: the account |
| `T36.15.05` | `open`, `open-tests` | Done 2026-12-31 |
| `T36.19.04` | `conversions` | An agent takes the files into the corpus |

## By hand

Save everything into a new folder `PowerSharp.CorpusStore.Additions\by-hand\<task>`. Before each save: File, Info, Check for Issues, Inspect Document, and remove "Document Properties and Personal Information". Use only made-up texts and passwords, and write the passwords into a file `passwords.txt` beside the decks.

### Macros: switch on before the run (`T33.10.03`, `T33.10.04`)

1. PowerPoint: File, Options, Trust Center, Trust Center Settings, Macro Settings.
2. Tick "Trust access to the VBA project object model". Leave the macros themselves disabled. Close PowerPoint.
3. Run `-Only macros`. **Then untick it again:** while it is on, any program of the account can write macros.
4. A locked project: open `vba\vba-all-modules.pptm`, Alt+F11, Tools, VBAProject Properties, Protection, tick "Lock project for viewing", type a test password, OK, save as `vba-locked.pptm`.
5. Signatures: make the certificate below. Alt+F11, Tools, Digital Signature, Choose, OK, save as `vba-signed.pptm`; the same for a PPT (`T33.11.01`, `T33.07.01`; done on 2026-12-31).
6. A project with a form names the account in the path of its control library (`...\Temp\VBE\MSForms.exd`), and the inspector of PowerPoint leaves that. `powersharp-corpus privacy-scan` finds it (PRV011). To have a file without the name, make it with an account that is called something else, such as `tests`.

### A certificate for tests

```powershell
New-SelfSignedCertificate -Type CodeSigningCert -Subject "CN=PowerSharp Test Signer" -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddYears(1)
```

It has no meaning outside this PC. Delete it at the end (`certmgr.msc`, Personal, Certificates). Do not put it into the trusted roots.

### Signatures (`T32.06.07`, `T32.15.01`, `T32.17.02`)

1. Open a small new deck, save it as `signed.pptx`. File, Info, Protect Presentation, Add a Digital Signature, choose the test certificate, Sign.
2. The same with a deck that was saved as `signed.ppt` (PowerPoint 97-2003).
3. Open each file of `artifacts\windows\decks\signed\pptx` and `signed\ppt`. File, Info, View Signatures: write down for each file what the pane says (valid, invalid, "recoverable error") into `signatures.txt`.

### Encryption for a certificate (`T32.17.03`)

This makes PowerPoint add a second key to **every** file that it saves with a password, until you undo it. Do it on a test account.

```powershell
$certificate = New-SelfSignedCertificate -Subject "CN=PowerSharp Test Escrow" -KeySpec KeyExchange -KeyUsage KeyEncipherment -CertStoreLocation Cert:\CurrentUser\My
$key = 'HKCU:\SOFTWARE\Microsoft\Office\16.0\Common\Security\Crypto\EscrowCerts'
New-Item -Path $key -Force | Out-Null
New-ItemProperty -Path $key -Name PowerSharpTest -Value $certificate.Thumbprint | Out-Null
$env:POWERSHARP_ESCROW_THUMBPRINT = $certificate.Thumbprint
$env:POWERSHARP_DOCRECRYPT = '<path of DocRecrypt.exe>'
powershell -ExecutionPolicy Bypass -File eng\windows\Run-WindowsTasks.ps1 -Only escrow
Remove-ItemProperty -Path $key -Name PowerSharpTest
Remove-Item "Cert:\CurrentUser\My\$($certificate.Thumbprint)"
```

### Text that shrinks (`T12.25.04`), only when the step `autofit` failed

1. New deck, layout "Title and Content". Click into the content and type lines until the text gets smaller, then one more line on each copy of the slide (Ctrl+D), up to 25 lines.
2. The same with a text box: Format Shape, Text Options, Text Box, "Shrink text on overflow".
3. Save as `autofit-by-hand.pptx`.

### Brackets of equations at the screen and in a remote session (`T19.21.01`), 5 minutes

PowerPoint drew the brackets of `d-asym` and `dv-sum` 47 and 71 pt high at the screen of the PC on 2026-12-30 (the dots an inch were not written down), and 61 and 89 pt over Remote Desktop on that day and the next (192 dpi on 2026-12-31). Two measurements are left: whether the screen still gives the small ones, and whether the cause is the remote session or its dots an inch. Close PowerPoint and run this in each of the two sessions; it changes nothing and takes about 15 seconds:

```powershell
powershell -ExecutionPolicy Bypass -File eng\windows\Invoke-PowerPoint.ps1 -ScriptPath eng\windows\office\Measure-Delimiter.ps1
```

1. Signed in at the PC itself. Expected: `session: console, 96 dpi` and "small". With other dots an inch, use those in the second case too.
2. Over Remote Desktop at the same 96 dpi. Save the connection as a file, set `desktopscalefactor:i:100` in it with a text editor and connect with that file; on a Mac, switch off "Optimize for Retina displays" in the settings of the connection. The first line has to say `session: remote, 96 dpi`; otherwise the scale did not change.

"Small" in the second case means that the dots an inch decide, and then a remote session at 96 dpi is good for references too. "Large" means that the remote session decides. Write the lines of both runs into [equation-deck.md](../research/math/equation-deck.md).

### Objects and media (
`T15.08.04`, `T15.21.04`)

Open in `artifacts\windows\decks\features` the decks with media, embedded objects, controls and zooms. In the slide show play each video and sound, double-click each object in the normal view, use each control, click each zoom and see that it comes back. Write name, what you did and what happened into `objects.txt`, with the version of PowerPoint (File, Account, About).

### Chart data (`T16.03.02`)

In five decks of `artifacts\windows\decks\chart-workbooks`, right-click the chart, Edit Data, Edit Data in Excel. Note any message, and whether the cells are those of the chart.

### Comments and ink, Microsoft 365 only (`T07.16.07`, `T20.15.08`)

1. A new deck with a table and a chart. Select a word in a cell, Review, New Comment; then select the chart, New Comment. File, Info, Inspect Document: remove the personal information, so that the author is not in the file. Save as `comments-modern-by-hand.pptx`, and write down where the marks are. The other anchors, replies and the status come from `corpus/fixtures/comments/New-CommentDecks.ps1`.
2. Draw, with a pen and the mouse: a few strokes on two slides. Select the ink, Animations: Replay on the first slide, Rewind on the second. Remove the personal information. Save as `ink-replay.pptx` and `ink-rewind.pptx`. The object model refuses these effects, and the gallery does not offer them for ink that a program wrote.

The effects of 3D models (`T20.15.07`) need no hand: `corpus/animation/presets/New-Model3DDecks.ps1` makes them.

Captions, narration, controls and the empty camera placeholder (`T15.21.01`) need no hand either. `corpus/media/New-SampleMedia.ps1` makes the sounds and films, and `corpus/media/New-MediaDecks.ps1` the decks. Only a person can make a recorded slide show with ink and laser pointer, and a slide with a camera: both use the microphone or the camera, so record silence and cover the lens. Loop components (`T21.16.06`) need a signed-in account.

### Region maps (`T16.16.06`)

Insert, Chart, Map. Type five countries and numbers, agree that the names are sent to the map service, and save as `region-map.pptx`. Export the slide as PNG. Done once on 2026-12-31, for the colors. The deck does not go into the corpus: PowerPoint stores map data of Bing in it, and whether that may be kept is a decision of the owner.

### Sensitivity labels (`T32.15.01`)

These need a work account with labels. Home, Sensitivity, choose each label on a new deck and save. Without such an account leave it out.

### Screen readers (`T41.18.01`)

Go through the web app with Narrator (Windows+Ctrl+Enter) and with NVDA (free) as the task says.

### The reference runner (`T36.15.02`)

[eng/reference-runner/README.md](../../eng/reference-runner/README.md) has the steps. It is a separate account and may be done last.

### Old versions of PowerPoint

| Task | Version | What to save |
|---|---|---|
| `T32.18.02` | 2003 | The same small deck four times as PPT, Tools, Options, Security, Advanced: 40 and 128 bit, each with and without "Encrypt document properties"; and once without a password |
| `T22.28.03` | 2003 | A deck with ink drawn in a slide show and kept |
| `T32.04.02` | 2007 | A PPTX with a password to modify: Save As, Tools, General Options |
| `T32.18.01` | 2007, 2010 | A PPTX with a password to open, from each |
| `T22.28.01`, `T22.28.02` | 95 | A few PPT files with titles, lists, shapes, a table and pictures, and a picture of each slide |

`T22.24.04` needs PPT files of PowerPoint for the old Macintosh, and `T36.19.03` files of PowerPoint 2016 to 2021 and of three other programs: whoever has some that may be shared adds them with their license.

## Not sure to work on the PC

`T09.23.01`: its deck `presets` has 47 slides, and nobody knows whether PowerPoint for Windows draws them all in one go; the limit of 40 is that of the Mac. `T24.26.05` needs the printer "Microsoft Print to PDF", a part of Windows that can be switched off.

## How it works

`Run-WindowsTasks.ps1` runs the steps of `Steps.ps1`. A step gives jobs to `Office-Worker.ps1`, a process of its own with one PowerPoint or Excel, which writes a line for each job. `Common.ps1` watches the time, ends the worker and the program that it started when a job hangs, and starts another for the rest. Scripts under `corpus/` that name `Invoke-PowerPoint.ps1` run with [eng/windows/Invoke-PowerPoint.ps1](../../eng/windows/Invoke-PowerPoint.ps1). The job `test (win-x64, conformance)` of `ci.yml` runs the self test in both shells.
