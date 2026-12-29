# Handoff to a new computer

Written 2026-12-23, when the work moved from a Windows PC to a Mac (Apple silicon). Read `AGENTS.md` first; this file holds only what the repository does not say elsewhere.

## First steps

1. Install the .NET SDK named in `global.json`, the Rust toolchain named under `native/`, Git and Python 3.
2. Put the corpus store (copied by hand, it is not in Git) beside the repository as `PowerSharp.CorpusStore`, then run `dotnet run --project tools/corpus -c Release -- fetch --store ../PowerSharp.CorpusStore` and the same tool with `validate`. Without it the corpus tests are skipped, which is not a pass. The fetch must report 338 files and 0 errors. The `packages.lock.json` files in Git match the projects: `dotnet restore PowerSharp.slnx --locked-mode` passed on Windows on 2026-12-23, and CI restores that way. If a build changes one, find out why: commit it when a project or package reference changed, and undo it when a local publish only added a section for one platform. Run the locked restore before each push.
3. Build and run every test project once before changing anything, and write down what fails. Nothing had been run on macOS or Linux before this move; the results on macOS are below.
4. Every open task is set to `todo`, also those that were begun. Look at the section "Tasks that are partly done" and at the code before you build one of them.

## First run on macOS (2026-12-23, Apple silicon, .NET 10.0.16)

Everything builds. Two tests fail now and then, and the rest pass:

- The Microsoft coverage engine has dynamic instrumentation for Windows, Linux x64 and macOS x64 only, so a coverage report is empty on a Mac with Apple silicon and on Linux for Arm64; `CoverageRun_LibraryUnderTest_ReportsHitsEvenWhenRunsOverlap` expects that there and fails when a new version brings the engine. With static instrumentation, two of three overlapping runs lost the library from their reports, as `tests/coverage.runsettings` says. Measure coverage on another system.
- A 10 second timeout in a run of all projects is load; each of them passed alone.
- `GC.GetTotalMemory` counts surviving small objects twice on this runtime. Use `RetainedMemory` of the test utilities for memory budgets. These still use the old call and read too high on a Mac: `ModelMemoryBenchmarks`, `TimelineBenchmarks`, `ChartEffectiveBenchmarks`, `FlatOdfReaderTests`, `EncryptedPackageReaderTests`, `LargeMediaMemoryTests`.
- `Exp_OneMillionRandomArguments_...` failed in 4 of about 25 runs with an overflow in the test's own `BigInteger` reference, for fixed inputs. A program with the same steps did not show it in 466 runs. Cause unknown.
- `Parse_PathologicalInput_GrowsLinearlyWithTheSize` measures growth of 20 to 25 for some inputs, limit 20, also alone. Being examined.
- Calibri and other fonts of Windows are missing, so tests that need them are inconclusive.

## Standing decisions of the owner

- `main` has a straight history: rebase or fast-forward, never a merge commit.
- Proceed without asking for routine choices and official downloads (D-151). Packages published by Microsoft need no permission.
- No `Co-Authored-By` line in commits.
- Whole stories per agent, several agents at once, a model that suits the task, short reports.
- The repository is public: no private paths, names, e-mail addresses, decks or product artwork in Git (FR-TST-040).

## Working with several agents

- One agent writes to the main tree at a time. Each works in its own copy or worktree and merges with the current state; nobody overwrites another agent's edit.
- Only the coordinator stages, commits and changes backlog Status lines and spec chapters. Stage files by name, never a whole folder.
- Test the exact state that will be committed in a clean copy, with all test projects. A 10 second timeout that passes when run alone is a load problem; everything else is a real failure.
- Never lower a threshold to get a test through. A named exception needs a measured proof.
- A task is done only when its "Done when" holds and the tests it names exist.
- Start with about four to six agents and watch processor and memory before adding more.

## Not possible on the Mac as before

- Measurements in PowerPoint were made with PowerPoint for Windows through COM automation, which macOS does not have. Tasks that need new measurements stay open or run on the Windows PC. PowerPoint for macOS can open, convert and export files through AppleScript; for the PPT format this was done on 2026-12-28.
- PowerPoint writes the account holder's name into files. Remove it before a deck enters the store.

## Known open points

- `T39.03.05`: exports, contact sheets and outline builds run as tasks; the server has no import tool yet. The converter writes every format, PPT, PPS and POT included. `T27.22.01`: only the `pdf` slot of an export request has a contract. `T27.22.05`: `preflight` is empty until S27.23.
- Command line program: `T34.09.05` (`validate --schema`) waits for D-087. The overflow fixer of `translate_presentation` measures with the fonts of the system and not with the layout of the session, so its result can differ between computers; `importXliff` leaves a unit alone, with a warning only, when its source lacks the codes of the export. The number of hidden slides of a PPTX is known only after loading. Ctrl+C, SIGTERM and `--timeout` were tried on macOS only.
- Over budget by the new benchmarks, measured under load on an M2 Max: a state update of the agent host 83 ms (NFR-AGT-001 allows 20), parsing of a coordinate 211 ns, of a percentage 309 to 443 ns and of a double 66 ns (NFR-CORE-001 allows 20).
- Tasks that need an idle computer: those whose status is `review` with "quiet run" or "quiet computer".
- Waiting for a decision or another story: `T31.15.06` (D-123), `T31.18.05` (S36.02), `T27.16.07` (veraPDF).
- The corpus deck `ole-embedded` shows a product icon and must be remade with an own icon. Privacy and licence reviews of the team decks are pending.
- The benchmark gate compares only with the previous night and needs a fixed baseline; numbers from the PC do not apply to the Mac.
- Decisions D-012 and D-154 to D-163 are pending; code follows the defaults they state.

## Stories that were stopped for the move

### Native rasterizer (E26)

- Threads, NEON, parity and the ABI checks are done and ran green on GitHub on win-x64, linux-x64, linux-arm64 and osx-arm64, with ThreadSanitizer and the 32-bit layouts (native runs 10 and 11, 2026-12-25). The runners have no corpus, so parity on pages of decks ran only here.
- Open: `T26.11.05` (the first green runs of `checks` and `parity` with the test of each level), `T26.17.06` (the comparison of surface hashes between platforms and the corpus pages), the release guard (`T26.14.06`), `T26.08.06` (D-063). The SSE4.1 and AVX2 kernels (`T26.11.02`, `T26.11.03`) are byte-identical with the scalar ones, on the x64 runners of GitHub too; their speed was never measured. The job that opens an issue for a parity failure (`T26.13.04`) never ran on GitHub.
- A pattern tile with drawn content is drawn whole, also where the page needs a small part of it; large image tiles are drawn in part. Drawing content in part gave other pixels for the golden page `composite-groups-isolation`.
- NFR-NAT-002 (2.8 times with 4 threads) is not shown; measure on a quiet computer. Pages of many small drawings gain nothing from threads.
- The interface 1.0 has no field for `MaxRenderDimension`; pages with images, patterns or shape gradients under another limit than 32,768 go to the managed backend. Interface 1.1 needs `uint32_t max_render_dimension` at the end of `PsContextOptions`.
- The Linux parts of `T26.09.07`, `T26.19.04` and `T25.21.04` were never run.

### Saving as PPT

- `docs/research/ppt-writer-record-order.md` has the record order, flags, shape IDs and default values measured from 19 decks. Placeholder text is in the client text box, as PowerPoint writes it. No deck has a title master.
- `PptFormat.Write` saves everything. Charts and math become pictures from the services of the caller, else the fallback pictures of the file; SmartArt becomes its shapes; ink, zoom and 3D models their fallback pictures; what has none is reported as dropped. An equation that is taller than its text box is cut off at the bottom.
- PowerPoint for macOS 16 opened written files without a repair question (2026-12-28): 137 of the 137 decks of the corpus that were given to it, with tables, charts, math, SmartArt, media, animations, transitions, embedded fonts, comments and shape formats, and a `metroBlob` without `downrev.xml`. ActiveX controls open too, with a notice that the computer has no such controls. A CD sound makes it ask for a repair, also when PowerPoint wrote the record itself. Not given to it: files with links, macros or a password, and decks of more than 40 slides. PowerPoint for Windows has opened none. What arrives and what does not is in `docs/research/ppt-writer-record-order.md`. To check still: a file with a password, and `RoundTripAnimationAtom12Atom`, which no deck of the corpus has. LibreOffice opens all of them.
- `T22.24.04`: the architecture test is there; `MacPptTests` needs two files saved by PowerPoint 2004 for Mac, which the corpus does not have.
- The ODF saver does not use `FallbackPictureReader` yet, so an ODP file has no picture for a chart that it cannot write (PS2348, FR-ODP-406).

### S31.22 and S31.23, PDF import (`T31.22.05` not begun)

- `T31.22.05` (`FontRebuilder`): the option has no name in the spec yet. Usable: `EmbeddingPolicy.Decide`, `EmbeddedFontEncoder` (in Rendering, which the import project does not reference) and `EmbeddedProgram.Face`. A bare CFF font has no OS/2 table, so `fsType` reads 0 and the font would wrongly look free to embed: treat "no table" as "not allowed".
- Passwords with characters outside ASCII still pass through a string in `Security/Aes256KeyDerivation.cs`.

### S23.11, charts in OpenDocument (not begun)

- Start at `OdfObjectReader.ReadObject`, which returns null for charts. LibreOffice's chart format is described in `docs/research/odf-charts-libreoffice.md`; the corpus deck `odp-charts` has 24 charts but no regression curves.
- `T23.06` left open: extrusion was never compared with LibreOffice, and the visual criterion RR-ODP-004 of S23.07 is not measured. Text in tables written with a template looks larger in LibreOffice, cause unknown.
- ODF load and save work since 2026-12-24 (`T23.01.06`, `T23.16.07`). The 73 classic chart types are read and written with their data; surface variants, pie of pie and 3D bubbles become the nearest type and are reported, and the 8 types of chartex become pictures. LibreOffice draws surfaces as bars. The workbook of a chart goes away and its values stay (PS2365). Documents inside documents are lost with a report. The NativeAOT smoke deck for ODF has no chart, macro or signature. An encrypted ODF file is recorded as `EncryptionKind.Agile`, because the enum has no member for ODF.
- `lint_presentation` has no parameter for `LintOptions.TargetFormats`, so an agent cannot ask for PSL2301 to PSL2303 through the tool.

### S17.33, S17.30 and open chart tasks

- `T17.32.06`: a person has to rank the 120 readability pairs.
- `T17.29.01`, `T17.29.02`: the typical chart is inside its budget of 262,144 bytes, which `ChartBudgetTests` asserts. The time (NFR-CHR-001, 2 ms) was 0.70 ms on an idle M2 Max before the last changes and needs the next quiet run.
- Measure only after 5 s or more of the same workload and with nothing else running: before that the code runs with the counters of the JIT, and the typical chart reads 3 to 5 ms instead of 0.7. The margins of three image effects and of the 3D approximation (NFR-FMT-003, NFR-FMT-008) are 2 to 15 %, so a loaded computer exceeds them.
- The 3D kinds of area, bar, line and surface stay below the similarity goal of 0.95 (0.85 to 0.94).

## Limits of finished work that a reader may not expect

- Redaction (S40.13) does not find personal names or postal addresses, and does not examine pictures, media, macros or ink; the report names what was not examined. `sanitizeDocument` and the rule PSL4044 use it since 2026-12-24; Its default mask differs from `PiiRedactionOptions.DefaultMask`; make them the same.
- The schemas of the tests lack `pc:docMk` and `pc:sldMk` of modern comments, so the sanitizer tests accept the errors that the untouched deck has. Sanitizing removes the records of AI-made content; the metadata of the pictures still says it, and the result names that.
- AI marks (S40.24, S39.15): `T39.15.01` has its records, and the features now have result types (`AiFeatureResult.Changes`): it can be finished. Provenance signs and verifies pictures, PDF, PPTX and sidecar files; the MCP server and the command line have no setting for a signer, so a host adds `ProvenanceOperationModule` itself. `T40.23.04` needs a look in PowerPoint, `T40.22.06` a pinned release of the C2PA tool with its hash (`C2paToolTests` writes the files for it), `T40.25.05` the SARIF schema. `T39.06.07` has `docs/ai/prompts.md`; its guide can be written now. The verifier checks no revocation, no time-stamps and no manifests of ingredients.
- Thumbnails are drawn larger and averaged since 2026-12-24, because lines came out several times too heavy (now SSIM 0.976 or more for every deck). They take 2 to 24 ms on a busy M2 Max; NFR-SCN-006 (15 ms for a typical slide) has to be measured on an idle computer: `charts-axes` had 17.8 ms and `charts-labels` 23.9 ms.
- Animations (S20.29), measured warm on an M2 Max with nothing beside it: compiling and evaluating keep their budgets, and so do all allocations. Reading takes 7.9 ms (budget 3; `T20.29.06`): the timing is captured as text and parsed a second time. It needs an index that is made when the timing is captured at load. Writing takes 1.24 ms (budget 2) since 2026-12-25. Run the write benchmark with 500 repeats or more.
- Equations (S19.23), measured the same way: 1,000 equations are read in about 47 to 73 ms with 32 MB on a busy Mac (budget 50 ms; `T19.23.05`): a run on an idle computer has to decide. What is left are the run properties (39 % of the time) and a reader for each equation. FODP and flat OPC of size M load in 377 and 304 ms (budgets 130 and 90): almost half of it is the framework reader looking at each character of base64 text, so only a reader of the bytes below `XmlReader` can meet them. A math run takes 80 bytes, a node 191 (budget 120; `T19.23.04`): the arguments of a structure are model objects of about 176 bytes each. A chain of more than about 136 `\color` switches is refused with PSA1906, which only a test asks for and not the spec.
- Transitions: Honeycomb, Vortex, Shred, Wind, Prestige, Checker and the random kinds do not match PowerPoint; see `docs/animation/transitions.md`. 3D turns and jumps, font size, fill and line opacity effects are not drawn.
- MCP over HTTP (S39.05, S39.07) had a security review; its findings are fixed. Still open: on macOS the final path of an opened file is not checked (`Sandbox/OpenedFile.cs`), so a short gap between check and open remains there, test it first on the Mac; no limit on requests per time; NativeAOT was published again on 2026-12-24 for osx-arm64 only.
- HTML5 player (S30.15 to S30.17): `transitions.js` repeats numbers of `TransitionComposer`; whoever changes one changes the other and the pinned hash. Sounds of effects are not played, clip fronts are hard, and charts move as a whole. The browser tests need an installed Chrome or Edge and are inconclusive without one.
- Benchmarks of chapter 35 (S35.03 to S35.06) measure size classes XS to M; L and XL were not run. On a busy M2 Max these missed their budget by two times or more (median in ms, budget in brackets): layout lint 4100 (400), structural lint 37.8 (15), load FODP 1205 (130), load flat OPC 617 (90), PDF of one slide 115 (12) and of the M deck 2587 (900), SVG, EMF and XPS of one slide 51, 75 and 145 (10, 10, 15), inspect 17.6 (2), thumbnail 42 (5), detect PPTX 1.07 (0.2), scene and display list 11.4 (3), dry run of 50 operations 72 (20), JPEG 40.6 (12), prompt text 50 (18), three raster islands 83 (40), `ForceRewrite` 42 (20). Measure them again on an idle computer before changing code. Retained memory needs a field in the result schema.
- SmartArt (S18.28, S18.29, S18.31, S18.32): open are the review of 41 fixtures by a person (`T18.31.03`); a green night of the job `veraPDF` with the checkpoint `16 lists of a diagram` (`T18.32.03`; `SmartArtListTests` checks the same file without veraPDF); two budgets, measured on a busy Mac: the layout of BasicProcess with 50 nodes takes 38 ms against 25 (`T18.29.01`, 47.8 MB of new objects), and the first use of OrganizationChart 1.0 to 1.6 ms against 1 (`T18.29.03`); the relayout loop still allocates (`T18.29.04`); the AOT run was seen on osx-arm64 only (`T18.29.05`); `T18.28.03` needs the layouts of S18.12 to S18.16. Layout capacities were measured with Windows fonts.

- Text (S12.23, S12.25): PowerPoint for macOS rounds the unit of dashed underlines to whole points, ours follows Windows, so page 2 of `layout-features` has an SSIM of 0.949 against it (0.95 wanted) and the deck has no reference until there is one of Windows. The pictures of macOS are in the corpus as `team-authored/layout-features-reference`. A rendering with the default fonts reports no missing font (PS1203), because all sessions share one provider without a sink (`SessionFonts.Create`); with font options it does.
- Import of PDF (S31.29): the 53 test files are in the corpus as `team-authored/pdf-import-files`. Without the store the gates are inconclusive, and the determinism test sees only the PDF that the library makes. `dotnet run tools/CorpusTools/PdfGroundTruth.cs` makes the archive again.
- Pictures of charts and shapes compared with PowerPoint: dashes with flat caps, picture fills, the focus of gradients, tiles with a negative scale and pictures of 144 dpi differ. A closed path that goes back over itself counts its edge pixels twice. The deck `presets` has 47 slides and should be split.
- Import of HTML takes 25 ms of 15 allowed under load. 107 budgets of the chapters stand outside spec 35 and are in no harness yet.

## Tasks that are partly done

Code for most of these exists; look for it first and finish what is named here. Where only a group is given, nothing beyond the task text is known.

| Tasks | What is missing |
|---|---|
| `T12.27.03` | The three modes are written and tested. They have to be compared with the texts of JLREQ, CLREQ and KLREQ, which were not at hand (D-191; spec 12 section 6.11 lists what is uncertain) |
| `T31.26.04` | The code is there. The widths and heights of the fixtures were not compared with Excel; the default width of 64 pixels for the default font needs a measurement too |
| `T31.26.06` | The engine is there; the suite `corpus/charts/numfmt` has more than 2,000 cases. The new ones for cells (`cells.tsv`) follow from the rules of spec 16, not from what Excel displays |
| `T35.10.04` | The 11 damaged decks that failed before are saved or end in a documented exception, each with a regression test. Not run since the repair: the long form (`CorpusRobustnessTests.DamagedDecks_EndOnlyInDocumentedExceptions` and `ValidFiles_AreDescribedAndSavedWithoutAnException` with `POWERSHARP_RELIABILITY=1`), which may find more |
| `T35.10.03` | Written and passed on a Mac. Missing: soaks of 30 minutes and 24 hours (`soak.yml`), the long cancellations of Html and Html5 (the deck for them was made smaller, because the converter embeds large videos in one file; not run since), the legs of the other platforms and of the browser on GitHub |
| `T35.08.05` | The sizes are checked by `ci.yml`. The owner raised two limits (D-194). On osx-arm64: load and save 30.1 MB of 36, the MCP binary 107.2 MB of 120, rendering 33.4 MB of 35 and rendering with PDF 35.5 of 40. Programs for linux-x64 are about a tenth larger, so rendering may be over its limit there; the next run of `ci` shows the numbers. The goals of 25 and 60 MB remain. Possible savings: the signatures of ODF and PPT only on demand (about 3 MB on Linux), and JSON contracts without properties of an enum type (6 to 8 MB of the MCP binary). The core assembly is 20.5 MB against 12 (D-182) |
| `T12.25.04` | `AutofitSizeRounding`, `AutofitScalesSpacing` and `ShapeAutofitFixedEdge` are measured (the last on Windows, T12.10.03) and tested. `AutofitSteps` is not: PowerPoint for macOS does not compute a fit when it opens, draws or saves a deck, nor by way of PPT (docs/research/layout-calibration/autofit.md lists what was tried). TR-LYT-007 needs a deck whose bodies a person made shrink by typing in PowerPoint; no file of the corpus has a stored `fontScale` or `lnSpcReduction` |
| `T10.23.01` | Decks (`FormattingReferenceDecks`) and comparison (`FormattingReferenceTests`) exist; `effects` has pictures of PowerPoint for macOS. Missing: those of `gradients`, `picture-fills` and `lines`, `FormattingReferenceManifestTests`, `corpus/visual/formatting/README.md` |
| `T15.22.01` | Decks `ink` and `object-posters` exist (`ObjectReferenceTests`); `object-posters` has pictures of PowerPoint for macOS. Missing: those of `ink`, decks with zooms, placeholders and legacy diagrams, `ObjectReferenceManifestTests`, `corpus/visual/objects/README.md`. PowerPoint 16 cannot make a legacy diagram; whether it draws one from hand-written markup was not tried |
| `T18.16.05`, `T18.16.06`, `T18.16.07` | 14 of 22 picture layouts are done. SpiralPicture and PictureStrips agree in 22 and 20 of 23 cases (the labels with long texts, and wide frames, differ). SnapshotPictureList is right in frames of normal proportions; the order of its frames changes with the number of nodes, and PowerPoint asked a question about the deck with its draft. AccentedPicture agreed in 5 of 8 measured cases. PictureAccentBlocks, CircularPictureCallout, BubblePictureList and AscendingPictureAccentProcess have no draft; the last three have places of their own for each number of nodes. Of the 14, the exported pictures and the pictures inside placeholders were not compared in PowerPoint |
| `T25.17.04` | The code and the numbers of Arm64 are there. The nightly job `benchmarks` checks 2.5 times on an x64 runner; missing are its numbers in `docs/performance/raster-profile.md` and a run on the reference computer. The radial gradient gains only 1.1 times with 128 bits and may miss 2.5 |
| `T26.15.01` | `cargo xtask gate --rid osx-arm64` ran on a busy computer: 1.506 times as fast, and without a parity report, so `disabled`. That run decides nothing. Missing: a run on a reference computer with the parity report of the same commit |
| `T35.15.05` | `tools/CompatRunner/BrowserChecks.cs` opens all 24 families in Chromium, Firefox and WebKit. Missing: the first night of its step in `svg-browsers`, and the list for Acrobat Reader and Preview, which a person goes through |
| `T35.01.03` | The runbook and the workflow `perf-nightly` are there; the reference computer is missing |
| `T02.06.07` | The job `pack` of `ci.yml` is there and green in ci runs 23 to 26. Missing: a run of a branch that deletes the README of a package and must fail |
| `T02.08.05`, `T02.08.08` | The workflows `_attest.yml` and `_verify-release.yml` and the command `release-notes` are there and never ran: they need a first prerelease. The check of `server/discover` needs the real `powersharp-mcp` (T39.08.02) |
| `T02.08.07` | Not begun: docfx (D-020) is not on the allow-list of spec 02 section 2.2, so the owner has to add it there or choose the generator of our own |
| `T35.03.03` | The catalog of inputs, its hashes and the registration of generated decks are there; at least 20 licensed decks of the real world for each size class are missing (FR-NFR-051) |
| `T14.25.01` | All 70 cases have a file, 27 only a generated one: `cstate` values, linked pictures, picture bullets, negative crops, locks with extensions and others need decks made in PowerPoint and LibreOffice |
| `T15.21.01` | All 82 cases have a file, 40 only a generated one: narration, captions, camera feeds, ActiveX controls, legacy diagrams and ink effects need decks made in PowerPoint, some containers need licensed files |
| `T16.02.01` | The corpus has 33 files with 960 charts, 20 of them from PowerPoint and 1 from LibreOffice. Files of further producers, Strict files, user shapes and links to external workbooks are missing |
| `T35.05.06` | M and L are measured with linked resources. A single page is measured for S only: that of the M deck is refused (PS3010), because its video is over the limit |
| `T35.09.01` | The workflow `perf-pr` is there. Missing are a pull request with an injected slowdown that fails and the time of a run on GitHub; on a busy computer the gate finds an injected slowdown only sometimes, more allocation always. It blocks a merge only when the owner makes it a required check |
| `T35.16.06`, `T35.16.07` | Done. The benchmarks `telemetry.*.listened` find a planted slowdown of 50%, but on a busy computer they are 2 to 3 points off, so a planted 5% passed the budget of 3%. Repeat both on a quiet computer |
| `T02.04.05`, `T02.04.06`, `T02.04.07` | Seen on osx-arm64; the other platforms need a run of `aot-smoke` |
| `T36.02.08` | The groups `hostile` and `malformed` are filled; `m0-smoke` and `m1-roundtrip` need a person who reviews the privacy of each deck |
| `T14.12.04` | The kernels, the switch and the harness are done, also for Arm, and the benchmark of resizing runs in the nightly job. NFR-IMG-005 probably does not hold: on an M2 Max under load the scalar code takes 4.4 to 4.7 times as long as the vectors (4 are allowed), and wider vectors make that worse. It is checked only on a processor with 256-bit vectors, so expect a red night. Either the scalar code gets faster or the owner changes the number |
| `T14.26.01`, `T14.26.03`, `T14.26.05` | The suites made by code are in `tests/fixtures/imaging`. Open: 25 JPEG files differ by up to 3/255 in RGB (D-185); the conversion of SVG into shapes still leaves out image elements, and a pattern tile of 17.2 pixels is drawn 17 wide. Missing: the public suites and the PowerPoint reference |
| `T10.15.04` | Missing are the pictures of PowerPoint. Also to be measured there: whether text on a shape seen from behind is mirrored, and the colors at the back. Contours, 3D text and the shapes of diagrams keep a parallel depth with a perspective camera |
| `T25.16.03` | Arm64 is profiled (`docs/performance/raster-profile.md`); the profile of an x64 processor is missing |
| `T14.28.01`, `T14.28.02` | The benchmarks report times over the targets on a busy Mac: PNG decode 12.2 ms (12), encode Optimal 96.7 (80), Fastest 47.4 (25), JPEG decode 23.9 (15), encode 47.1 (20), 12 MP 207 (90). The nightly job enforces them and may be red |
| `T24.27.04` | Shared content is tested and the retained lists are measured. The third build of the typical slide allocates 817 KB of 512 KB: charts 40 %, text layout 28 %, tables 12 %. No test checks this limit yet; `scene.build.typical` reports the bytes |
| `T41.17.01` | The memory limit of the agent server and the load program (`powersharp-soak --load agent-server`) are tested; three minutes passed with 4,004 runs and no growth. The hour, job `agent-server` of `soak.yml`, has not run |
| `T24.28.04` | The seeds are in `fuzz/regressions/`; the clean run of 24 hours is missing |
| `T14.11.01`, `T14.11.02`, `T14.11.04` | AVIF, JPEG XL and JPEG XR need tables of standards that are not in the repository, and files with reference decodes |
| `T14.29.02`, `T14.29.03` | Done in the API; the operations do not offer `"focalPoint": "auto"` and `contentAware` yet |
| `T15.08.04` | Done but for opening the object in PowerPoint. The file name label needs `OleIconRenderer` of PowerSharp.Rendering |
| `T15.15.06`, `T15.21.04` | Ink textures are drawn, their likeness to those of PowerPoint is not measured; checks in PowerPoint |
| `T16.03.01`, `T16.17.08` | Done but for the reference files of PowerPoint (`"reference": null` in every scenario) |
| `T18.11.05` | 13 of the 14 quick styles exist. No file of the corpus declares SunsetScene (`3d8`) and the gallery of PowerPoint 16 does not list it: it needs a file that uses it |
| `T18.13.03` | Checked layouts |
| `T20.13.06`, `T19.20.01`, `T19.21.01` | Edits of charts with chart animations, the deck of equations and the comparison of equations need PowerPoint |
| `S41.10` | Done. The workflow `web` is green on GitHub (run 28: check, viewer, interop, end-to-end tests in three browsers, reproducible build). Open: no real model and no screen reader was tried (S41.18), and the content security policy blocks an identity provider whose token endpoint is on another origin than its authority. Firefox of Playwright starts on a Mac only with `HOME` set to an empty folder |
| D-165 | A browser cannot sign in to a server with bearer tokens until this is decided; the loopback mode works |
| `T41.03.07` | Done but for the 200 ms, which nothing measures: the tests avoid real time and show that a run ends while the model or a tool hangs |
| `T41.11.07` | A question of an unknown kind shows the plain text of its surface, with a form when the answer is flat; `a2uiActions.ts` turns an action of a renderer into an answer. The renderer needs a new npm package (D-170), and a report does not name its kind (D-184) |
| `T41.03.09` | The golden file of a scripted run and the network guard are there in every test project of the epic; the golden file matched on all four Tier 1 platforms (ci run 24). The weekly hash job runs the scripted runs too; its first comparison is on 2026-12-27 |
| `T39.06.07` | The prompt catalog and the public features are there; the guide and its sample program are missing |
| `T39.21.01` | Waits for D-167 (package of Microsoft Agent Framework) |
| `T40.39.05` | The guides and the sample are there; embedding is shown for PNG only until `T40.23.01` to `T40.23.05` are done, and a SARIF finding does not name the deck in the repository, so a code host cannot place it |
| `T25.14.08` | Passes at 0 and 128 bits on osx-arm64. The widths of 256 and 512 bits need x64, one runner with AVX-512 |
| `T21.16.04` | The job `determinism` of `ci.yml` ran first on 2026-12-25 (run 26) and is red for the decks `drawing` and `multilingual`: they are made with `Presentation.Create()`, which writes the time of day into `docProps/core.xml`, so each platform starts from another deck; `minimal`, a fixed file, is not in the message, and two runs on one Mac differ for the same two decks only. Give `DeterminismDecks.Drawing` and `XpsDeterminismTests.MultilingualDeck` a fixed `TimeProvider`, then look again: the message is cut after 3,500 characters. If then only the lines `deflate` and the packed files differ, the deflater of the runtime is not the same everywhere, and FR-PDF-391 needs one of our own (D-034) |
| `T25.15.01` | The managed renderer is compared with PowerPoint on 473 of 476 slides of the corpus: median SSIM 0.9743 (M2 asks for 0.95), fifth percentile 0.899 (0.92 for 1.0). All 114 slides below 0.95 are charts, the lowest `charts-axes` slide 64 with 0.746. Three slides have no picture. Missing: the scene corpus of `T24.26.01` and a run of the nightly job |
| `T25.15.03` | Done; T25.15.05 cured the memory of dashed strokes on very long paths in the managed renderer, and the native stroker does the same |
| `T07.16.07`, `T32.04.02` | The code and its tests exist; missing are comment decks of PowerPoint 365 and three files of PowerPoint 2007 |
| `T30.19.03` | Done, but the escape corpus is read back with our own CommonMark parser; the check with cmark-gfm waits for D-075 |
| `T12.24.06` | The benchmarks are there; one budget is missed: MicroType Express takes 8.6 ms (13.6 before) against 5.571. The nightly job fails until this is solved or D-181 is decided |
| `T40.19.06` | `exportXliff` and `importXliff` are there; the schema test needs the XLIFF 2.1 core schema in the standards cache (a download with its hash in `tests/external-suites.json`) |
| `T40.35.01` | The catalog lists all 29 names of spec 40 section 12; those that have no operation or tool yet get their schemas with the task that implements them |
| `T40.25.05` | SARIF is tested against a hand-made part of the schema (`tests/fixtures/schemas/sarif-schema-2.1.0-subset.json`); the official schema has to come into the standards cache (a download with its hash in `tests/external-suites.json`) |
| `T24.06.07`, `T24.06.08`, `T12.23.03`, `T10.14.04`, `T10.09.05`, `T09.23.04`, `T24.24.03`, `T24.23.03`, `T07.23.03` | Decks and tests are there and are inconclusive: the pictures that PowerPoint draws of these decks are missing. `corpus/visual/generated-decks.json` lists the decks and says how to record them |
| `T21.07.05` | The automated part is done. A new PowerPoint run is open, because the Strict and first-edition output changed after the run of 2026-12-22: [strict-output.md](testing/manual/strict-output.md) |
| S36.25 | The report of the chains is done (`T36.25.03`). A plain deck still has 548 differences through PPT and 138 through ODP that no rule names: text styles that the writers state explicitly, statistics of the document, view and show settings |
| `T36.25.02` | Not started: it needs a validator for ODF of a third party, pinned by its digest, and the permission to download it |
| `T21.16.05` | Done but for the losses that `PartKindPreservationTests` still lists: marks and alternate content inside some frames, and the place of kept content among its siblings in some lists |
| `T21.16.06` | The Microsoft 365 fixtures are made by hand; parts that only PowerPoint makes (Loop, cameo, live feed) are missing |
| `T21.14.04` | Encrypted round trips are tested, with PowerPoint's files too; the output was not opened in PowerPoint |
| `T26.14.04`, `T26.14.05`, `T26.14.07` | The commands `cargo xtask test --sanitize address` and `--miri`, the jobs of `native.yml` and `_native-gate.yml` are written. AddressSanitizer is green on GitHub since native run 12; Miri needs more than an hour and has no finished run yet. Missing: a green run of Miri, runs with a planted leak and a planted read past the end, and a release workflow that calls the gate |
| `T26.14.06` | The inventory exists; the guard waits for `T26.14.03` and a release workflow |
| `T14.11.01`, `T14.11.04` | The AV1 specification and ITU-T T.832 are not in the cache of standards; their tables cannot be derived |
| `T33.07.02` | Done; no VBA signature made by Office was available, the tests sign with their own certificates |
| `T31.30.03` | HTML half: an import of 100 KB takes 21.5 ms in the median and 13.1 ms at best on a busy Mac; the budget of 15 ms needs `HtmlImportBenchmarks` on a quiet computer. Most of what is left is garbage collection, 43 % of it from tables. No host offers the import operations yet; the command line and the MCP server use the core operations |
| `T35.08.03` | The jobs are written and have never run on GitHub. Look for: nightly `test-arm` and weekly `android` and `apple` with `SMOKE DONE PASS`; weekly `emulated` and `wasi` with their lines or the reason in the summary; `report-failures`, which opens an issue after a red scheduled run and closes it after a green one; the table of nightly `startup-benchmarks`. The lock files of the Android, Apple and WASI hosts are made by hand: replace them by those in the artifacts `android-smoke` and `apple-smoke`. On a busy Mac four start-up times were above their budgets (first load 49 of 40 ms, first render 189 of 120, `server/discover` as a .NET tool 876 of 800, conversion 768 of 400) |
| `T39.20.01` | Needs the package `Microsoft.ML.Tokenizers`, which is not in the cache of the Mac; its vocabulary packages are not on the allow-list of spec 02 |
| `T21.21.02` | Measured: deferred slides could save up to 95% of the time and memory of a load, but their diagnostics come late. Waits for D-179 |
| `T22.23.03` | 172 of 174 decks come back from PPT without a difference. `powerpoint-media-player`: a control without data comes back as a picture. `theme-components-libreoffice`: the shapes of a layout come back in another order, because its master has no title and no body |
| `T15.24.02` | Done. The size of a 3D model with an orthographic camera was not compared with PowerPoint |
| `T10.13.01`, `T10.13.03` | Picture corrections and sketched lines are drawn and tested; the comparison with PowerPoint (SSIM) needs reference pictures, `docs/research/picture-corrections.md` says how to make them |
| `T36.15.01`, `T36.15.02`, `T36.15.05` | The reference tool for Windows and macOS, the script for the runner and the nightly job are written. Missing: a run with PowerPoint (`m0-smoke` has no members until the privacy reviews are done: use `--query` or `--id`), a run of `Provision.ps1` on Windows, and `powersharp-corpus fetch --exclude-group`, without which the job has no files (FR-TST-500). Unknown is the width of the PNG files of PowerPoint for macOS: any other width than 1920 is refused |
| `T25.19.03` | The documentation is complete and the review is written (D-172); the sign-off of the owner is missing |
| `FR-PPT-012` | To check: `SlideWriter.WritePreserved` writes a preserved `ProgBinaryTag` of another program directly into the slide, while [MS-PPT] has it inside `SlideProgTagsContainer` |
| `T28.10.03` | XPS schemas; publishing with NativeAOT |
| `NFR-RAS-010` | The typical slide takes about 1.7 s in Chrome on an Apple M2 Max without ahead-of-time compilation; the goal is 0.4 s. Not measured with `RunAOTCompilation`, which needs the workload `wasm-tools-net10` |
| `T30.19.03` | Escaping compared with a reference implementation |
| `T30.27.01`, `T30.27.03` | The tests against the Nu Html Checker (4) and cmark-gfm (2) are written and inconclusive, because neither program is on the Mac (D-075). They have never run, so their command lines are untested |
| `T41.09.05` | `.github/dependabot.yml` is there; the first npm pull request that passes `web` can only be seen on GitHub |
| `T30.24.03` | No XAML page was loaded in WPF, which needs Windows |
| `T33.11.01` | The signer is there and our reader accepts it. Needs a macro project that Office signed: [MS-OSHARED] 2.3.2.4.3.2 asks for the DER encoding of `SigDataV1Serialized` but gives it the sizes of a packed structure, [MS-OVBA] 2.4.2.6 does not say whether the quotation marks of `PROJECT` values are hashed, and [MS-XLSB] names another relationship type for the agile part (2006) than our code (2014) |
| `T32.17.02` | The signer is there and our reader accepts it. Needs a PPT file that PowerPoint signed: [MS-OFFCRYPTO] 2.5.2.4 does not give the form of the `URI` of a manifest reference to a stream |
| `T41.14.03` | Done as an option of the host. `apps/agent-server` has no setting for the redactor yet, its MCP door has no model and so no feature tools, and pictures are not redacted |
| `T32.17.03` | The tests of both directions and the script are written and never ran: they need PowerPoint on Windows, Microsoft's DocRecrypt and an escrow certificate (`corpus/security/certificate-encryption/manifest.json` says how to prepare the computer) |
| `T36.08.02`, `T36.08.03` | The samples, the counting tool and the test are there with two reference vocabularies. The third (`r50k_base`, MIT, 0.8 MB) has to be downloaded; `tests/external-suites.json` has its address |
| `T36.17.01`, `T36.17.04` | Everything is registered and read except the W3C SVG 1.1 suite (14.7 MB, W3C license), which has to be downloaded; the test is written |
| `T31.24.08` | The fragment of the clipboard is read. Its samples are written by hand and tested end to end. Missing: the html5lib tokenizer suite (MIT, to be downloaded) and texts that real programs put on the clipboard |
| `T40.33.02` | The sample is there and publishes for osx-arm64 without IL warnings. Its container image was never built, because this Mac has no Docker; the names of the base images are not checked |
| Budgets of the chapters outside spec 35 | 107 of them are measured by benchmarks and not compared by the nightly job: `eng/perf-budgets.json` holds the IDs of spec 35 only |
| `T22.28.03` | Old ink is kept (tested), not read: that needs the format description MC-ISF, a PDF of Microsoft that is not downloaded, and samples from PowerPoint 2003 |
| `T32.06.07` | No signature made by PowerPoint; PowerPoint accepts only XAdES `SigningCertificate` version 1 |
| `T23.22.03` | LibreOffice 26.8.4 opened all 1,392 files of the schema suite without repair (`eng/interop/odp-open-in-libreoffice.sh`). Missing: PowerPoint and the CI job |
| `T23.25.04` | 13 flat documents made by LibreOffice are in `tests/PowerSharp.Conformance/Odf/Pairs`. It writes no witness for black and white circled, full-width and Thai digits, Devanagari vowels, the actions `last-visited-page` and `none`, and the AutoLayout of an organization chart |
| `T33.10.03` | The suite runs on a deck made by code. Missing from PowerPoint: a PPTM and a PPT with macros of all module and reference kinds, non-ASCII names, a locked project, and legacy, agile and V3 signatures (`corpus/vba/manifest.json` waits for them) |
| `T32.15.01` | `corpus/security` has agile OOXML and RC4 PPT only. Missing from PowerPoint: standard encryption, each form of write protection, each signature algorithm, each form of label |
| `T22.26.06` | The pairs are decks of the corpus store with their conversion by PowerPoint (`<deck>` and `<deck>-converted`), not files in `corpus/ppt/pairs/`; `MappingPairTests` has gradient angles, pattern masks, adjust values, contrast points and transitions. Every new "verify" row needs such a pair |
| `T23.15.01` | Done; no file signed by LibreOffice was read yet |
| `T33.07.01` | The part types of the agile and V3 signatures were never compared with a signed PPTM of PowerPoint |
| `T07.16.07`, `T16.06.05`, `T16.17.06`, `T18.19.06`, `T21.19.05`, `T27.07.04`, `T28.06.04`, `T32.04.02` | Begun, state not recorded: compare "Done when" with the code. Some may be complete |
| Budgets in general | Under load, removing a slide takes 0.0024 ms now, scheme colors 0.21 ms and the layout of a table of 100 x 20 cells 9.5 ms (15 wanted); writing that table had 2.98 ms of 3 at best |
| `T35.05.04`, `T04.14.02` | Done; budgets that the measurements miss on a quiet M2 Max: shaping of Latin 1.68 million glyphs a second (3 wanted) and Devanagari 0.25 million (0.8), NFR-NFR-051; `DeterministicMath` takes 2.2 to 2.5 times as long as `Math` (2 wanted, P2), NFR-CORE-004 |
| `T35.10.01`, `T35.10.06`, `T35.08.02` | Written and passed on a Mac. Missing: soaks of 30 minutes and 24 hours (`soak.yml`), `TruncatedLibrary_FallsBack`, which fails on linux-x64 and linux-arm64, and the weekly run for the browser. The long cancellations of Html and Html5 were not run since their deck was made smaller |
| `T16.29.06` | Quiet run: loading 7.3 ms (15) and 3.7 MB (4), saving 6.3 ms (10). Missing: 1,000,000 points take 13.1 MB (12), and no gate asserts the budgets of chapter 16 |
| `T02.09.02`, `T02.10.04` | The clean build takes 386.7 s on the runner, 240 are allowed: the owner has to decide. The job `performance` is skipped until the reference computer R1 exists |
| `T27.24.03`, `T28.12.03`, `T29.16.04`, `T35.10.02`, `T25.13.04`, `T31.29.07` | The outputs are equal on win-x64, linux-x64 and linux-arm64. osx-arm64 is missing: the runner of its test job was lost or cancelled. `T28.12.03` also needs `export-viewers` |
| `T02.05.02`, `T02.05.04`, `T02.05.05`, `T02.05.06`, `T02.05.07` | `T02.05.02`: `test-arm` was red on 29 December for one test, which is not repaired: `RepeatedSniffs_AllocateTheSameEveryTime` counts 160,300 bytes and expects 160,000 on 32-bit Arm. The others were red in weekly run 52098195404, are repaired and need the next one. The lock files of the Android, Apple and WASI hosts are made by hand: replace them by those in the artifacts `android-smoke` and `apple-smoke` |
| `T21.16.07`, `T02.10.01`, `T02.10.02`, `T02.07.08`, `T27.15.06`, `T27.16.07` | The jobs are green, but the runner has no corpus store (variable `CORPUS_STORE`, D-093), so no deck of the corpus is compared or validated there. The job `visual` compares about 240 pictures without it and fails below 200; until 29 December it did not notice another miter limit, `line-joins.png` does |
| `T34.12.03` | Done, except that merged decks were not opened in PowerPoint with a record |
| `T27.24.01`, `T28.12.01`, `T28.12.04` | The job `export-viewers` was red on 29 December ("No page was compared"; MuPDF gave no text), and the fuzz campaign too. No sample program of PDFium is packaged for Linux. The gradients with premultiplied alpha of the XPS and SVG writers are still approximate between two partial alphas |
| `T27.25.01`, `T28.13.01` | Budgets passed. The comparison with the previous night was skipped because an unrelated budget failed first; it runs always now and needs a night. (The first row, which names only `T28.13.01`, belongs to the budgets in general: remove the ID there) |
| `T27.26.02` | `eng/ci/validate-pdf-samples.sh` runs the samples and validates five files; the job `verapdf` calls it. Needs a night |
| `T36.12.02` | The jobs `quarantine` and `quarantined-tests` are green. The repository has to allow Actions to create pull requests; without that the job is green with a warning. Jobs that call `dotnet test` themselves do not read `tests/quarantine.json` yet |
| `T32.15.04`, `T33.10.05`, `T02.10.05` | `T32.15.04`: decryption reaches 284 MB/s on the runner, 300 wanted. The others need a green night of `fuzz-nightly` |
| `T14.27.04`, `T41.16.05` | The fuzz job for EMF had a finding on 29 December. The secret `FUZZ_SECURITY_TOKEN` is not set, which only the owner can do. Then a planted crash that opens an issue is missing |
| `T02.04.04`, `T02.09.04`, `T24.27.06`, `T38.14.03`, `T40.33.04` | A green `aot-smoke` of `ci` on all platforms; `T40.33.04` compares its sizes with the guide |
| `T04.11.02`, `T12.24.05`, `T19.21.04`, `T35.13.01`, `T35.15.03`, `T36.13.01`, `T36.13.03`, `T36.14.01`, `T36.14.02`, `T36.14.04`, `T36.26.02` | The next night: their steps are newer than the commit of 29 December, or (`T36.26.02`) need two nights. `T04.11.02` also needs osx-arm64 |
| `T02.05.01`, `T02.11.04` | A green musl leg and its planted failure; `Build.cs test` inside the container |
| `T02.09.05`, `T02.09.06` | A run of `ci` with the duration step; two runs of `ci` a day apart with the artifact `aot-mstat-linux-x64` (without them the job is green and compares nothing) |
| `T02.03.05`, `T14.28.03`, `T16.02.06`, `T25.11.03`, `T25.11.04`, `T25.20.03`, `T40.33.03`, `T40.33.05` | The next weekly run. `T25.11.03` also needs the build without vectors |
| `T26.12.01`, `T26.12.02`, `T26.12.03`, `T26.12.04`, `T26.14.03`, `T26.16.02`, `T26.16.06`, `T26.17.06` | A run of `native` with every leg green. In run 52275568086 the builds for linux-arm64, linux-arm, both musl and osx-arm64, the Apple mobile targets and the fuzz target `render_commands` were not; the emulator tests and `package` were skipped |
| `T02.03.04`, `T02.07.03`, `T26.16.01` | A branch on GitHub with a planted fault that must fail: a test that hangs, a crate under the GPL, a banned crate |
| `T00.05.01`, `T02.08.01`, `T02.08.03`, `T02.08.04`, `T02.08.06`, `T26.16.03`, `T26.16.04`, `T26.16.05`, `T34.14.01`, `T35.09.04`, `T35.12.06`, `T36.22.02`, `T41.17.05` | A dry run of `release.yml` on GitHub |
| `T12.27.05`, `T35.12.03`, `T36.22.03`, `T35.17.01`, `T35.17.02`, `T35.17.03` | The first run of `unicode-check`, `scorecard` and `native-gate` |
| `T22.27.03`, `T23.26.02`, `T34.13.01`, `T35.07.02`, `T35.07.03` | The benchmarks came into the harness after the night of 29 December. For the first three the limits must also fail a job: `eng/perf-budgets.json` has only the budgets of spec 35 |
| `T08.13.01`, `T12.24.03`, `T12.24.04`, `T15.22.04`, `T17.29.01`, `T19.23.05`, `T20.29.06`, `T24.27.02`, `T24.27.03`, `T24.27.05`, `T34.14.02`, `T34.14.03` | A second quiet run: the first (28 December) was without these benchmarks |
| `T11.26.03`, `T13.17.01` | Quiet run: reading text markup 42 MB/s (50 wanted, with the load around it); loading a table of 100 x 20 cells 4.2 ms and saving it 3.2 ms (3 allowed) |
| `T18.29.01`, `T18.29.03` | Over budget: layout of BasicProcess 38 ms (25); first use of OrganizationChart 1.02 to 1.58 ms (1) |
| `T12.23.04`, `T16.02.03`, `T31.29.06` | PowerPoint on Windows (the job `powerpoint` has no runner), or files that it or Excel has to open or make |
| `T22.26.03` | LibreOffice opened 708 of 708 written files, PowerPoint for macOS 439 of the 439 given to it. The nightly step has not run, and the owner has to say whether the 269 files that were not given to PowerPoint may be left out |
| `T18.15.03`, `T18.16.01` to `T18.16.04` | Missing layouts: AlternatingFlow, CircularBendingProcess, ContinuousArrowProcess, DescendingProcess, DivergingRadial, HexagonCluster, NestedTarget, RadialCluster, RadialList, TableHierarchy, LabeledHierarchy, HorizontalLabeledHierarchy and PictureOrganizationChart. PowerPoint for macOS does not know the last one |
| `T10.13.01`, `T10.13.03`, `T15.15.06` | Not begun. `docs/research/picture-corrections.md` says how pictures come out of PowerPoint for macOS; whether it applies the corrections from their values was not tried |
| `T16.16.06`, `T17.07.01` | Region maps and the reference runner; six axes and the date axes, which need PowerPoint for Windows (spec 17, questions 18 to 20) |
| `T09.23.03`, `T10.10.06`, `T24.26.03` | `T09.23.01`; other orders of the effects drawn and scored; the warps RingOutside, RingInside and Triangle, 0.85 to 0.89 of 0.90 |
| `T16.02.04`, `T22.26.02`, `T23.25.02` | Listed differences: `open-mapping-rows.txt` (225 rows) and the two `open-differences.json` |
| `T02.03.07`, `T26.15.03`, `T35.09.03`, `T35.09.05`, `T39.08.04` | A green pull request of the update service; `T26.15.02`; the call of the reporter in `perf-nightly.yml`; the documentation site (D-020); a container build, which needs Docker |
| `T39.19.01`, `T39.19.02`, `T39.19.03`, `T39.20.03` | Recordings of a hosted and a small local model; the exact estimator (`T39.20.01`) |

Other follow-ups without a task: 58 number formats, `POWER(-8,1/3)` and `COUNTIF` with text differ from Excel; `setZoomOptions.refreshImage` does nothing; some media limits are constants and not in `eng/limits/limits.json`; six corpus files show PowerPoint's own icons (`ole-embedded` and five with the audio icon).

Known defect: the record `PrintOptionsAtom` of PPT files has a wrong layout in the reader and the writer (it should hold what is printed, the color mode, hidden slides, scale to fit and the frame). PowerPoint opens a PPT with print settings that PowerSharp wrote, but cannot save it as PPTX.
