# Continuous integration

The workflows are in `.github/workflows/`. Each file says at its top what its jobs do. [Spec 02 section 8](../spec/02-platform-build-packaging.md#8-continuous-integration) has the requirements.

Every job calls `tools/Build/Build.cs` ([building.md](building.md)), so each job can be reproduced locally with the same command.

## Workflows

| Workflow | When | What | Reproduce with |
|---|---|---|---|
| `ci` | Pull requests, pushes to `main`, weekly without the package cache | `changes`, `format`, `build` (with the samples, the layering tests and the packages), `test`, `public-api`, `aot-smoke`, `spec`, `generated`, `dependency-audit` | `Build.cs format`, `build`, `test`, `layering`, `package`, `aot`, `spec`, `audit`; the other steps are single commands in `ci.yml` |
| `perf-pr` | Pull requests | The speed gate: [quick benchmarks](../perf/methodology.md#the-gate-of-pull-requests) of the changed areas, before and after the change on the same runner | `bash eng/ci/perf-gate.sh` |
| `web` | Pull requests, pushes to `main`, nightly | The web app: checks, unit tests, end-to-end tests in three browsers, protocol clients | The `npm` scripts of `apps/web` |
| `docs` | Pull requests, pushes to `main` | The XML documentation gate with the guides of each feature area, one page per code, and the C# blocks of the guides compiled | `dotnet run --project tools/DocChecks -c Release -- xml-docs`, `code-pages` and `snippets`, then `dotnet build artifacts/docs/snippets` |
| `native` | Changes under `native/`, nightly | The Rust core: lints, tests, the library of each system and the package, reproducible builds, parity with the managed renderer, [sanitizers and Miri](../../native/docs/sanitizers.md), licenses. At night the fuzz targets, every week the tests on Android and iOS | `cargo xtask test`, `build` and `fuzz` in `native/` ([native.md](native.md)), `powersharp-eng native-double-build` |
| `nightly` | Nightly | Tier 2 systems, [linux-arm in a 32-bit container](#platform-hosts-of-the-smoke-scenario), short fuzzing runs, what made the NativeAOT programs of `ci` larger since the day before (`eng/ci/compare-aot-size.sh`), the pictures of the renderer and [their trend](../testing/visual.md#the-trend-of-the-scores), the round trip of the corpus files that may be passed on, veraPDF, the reference validators of HTML, Markdown and OpenDocument (`eng/ci/install-web-validators.sh`, `eng/containers/odfvalidator`), benchmarks, the time of a clean build and of one without a change ([budgets](../../eng/build-budgets.json)), the [trend store](../perf/methodology.md#trend-store), dashboard | `Build.cs test` and `aot` on the system |
| `perf-nightly` | Called by `nightly`, once the reference computer R1 exists | The benchmarks of the harness on R1 | [r1-runbook.md](../perf/r1-runbook.md) |
| `fuzz-nightly` | Nightly | The fuzzing campaign | [fuzzing.md](../testing/fuzzing.md) |
| `release` | Tags `v*`, by hand as a dry run | Everything of a release ([release.md](release.md)) | `eng/release/*`, `powersharp-eng` |
| `native-gate` | Called by `release`, by hand | Where the native core is on by default ([native-gate.md](../perf/native-gate.md)) | `powersharp-bench native-gate` |
| `culture-matrix`, `weekly` | Schedule | Cultures; [Tier 3 platforms](#platform-hosts-of-the-smoke-scenario), time zone and determinism runs | The commands in the files |
| `retry-lost-jobs` | After `ci`, `native` and `weekly` on `main` | Starts the failed jobs again when GitHub [had no runner](#jobs-without-a-runner) for one of them | `bash eng/ci/retry-lost-jobs.sh` |
| `unicode-check` | Mondays | Opens an issue when Unicode has a newer release than the pinned one ([steps](../../eng/unicode/README.md#adopting-a-new-unicode-version)) | `bash eng/ci/check-unicode.sh <folder>` |
| `scorecard` | Mondays | OpenSSF Scorecard: at least 7.0 in all, and an issue for each check below 5 ([scorecard.md](../security/scorecard.md)) | `dotnet run tools/supply-chain/Scorecard.cs -- --results <file> --out <folder>` |

A merge needs the aggregate checks `ci-success` and `web-success`.

## Parts of the test run

One runner needs too long for all test projects, so the `test` jobs run them in parts, each on a runner of its own. A part is a solution filter `eng/test-parts/<part>.slnf`. Every test project of the solution is in exactly one of them; `TestPartsTests` fails when a new one is missing. Run a part with:

```bash
dotnet run tools/Build/Build.cs -- test --part core
```

A leg builds only its part and what that refers to, without the analyzers; the job `build` builds the whole solution with them. A test that starts another program of the repository therefore needs a `ProjectReference` to it, with `ReferenceOutputAssembly="false"` when it does not use its types. Without one the program is not there.

No part should need more than about 20 minutes on Windows, the slowest system. The artifact `test-summary-<rid>-<part>` lists the slowest tests. Split a part that has grown: add the filter, its name in `BuildPlan.TestParts` and in the `part` list of `ci.yml` and `nightly.yml`; tests compare all of them.

GitHub has few arm64 Macs, and it cancels a job that gets none within about 50 minutes. So a push starts only three jobs on them: two of `test`, which run two and three parts one after the other, and one of `aot-smoke`, which does all its parts. They run everything that the legs of the other systems run. Give a new part to one of them in the `include` list of `ci.yml`.

Such a Mac has 3 processors and 7 GB of memory. A job that uses all of it ends with "The hosted runner lost communication with the server", without results or annotations. So `Build.cs test --ci` stops the build servers before the tests, and on a Mac `DOTNET_GCHighMemPercent` makes the garbage collector give memory back earlier. When the job is lost again, look for the test project that takes the most memory first.

The tests of the leg `win-x86` run in a 32-bit process, which has 4 GB of addresses. There the same variable counts them, so the collector gives memory back from 2 GB on; `DOTNET_GCHeapHardLimit` does nothing in such a process.

The job `determinism` compares the RIDs that left hashes and fails for one that left none. Its first line tells the two apart: `not compared, because the test job of the RID left no hashes: osx-arm64; the outputs of linux-arm64, linux-x64, win-x64 are the same` means that only the job `test` of that RID needs a look.

## Changes of documentation and npm packages

When a change has no code, `ci` runs on linux-x64 only: every test, every check and the packages, but no job on Windows, macOS or linux-arm64 and no NativeAOT program. The job `changes` decides it with [eng/ci/changed-scope.sh](../../eng/ci/changed-scope.sh). Without code is a change of `docs/`, `apps/web`, `apps/docs` and of the Markdown files at the root that are in no package, and nothing else.

It compares with the last push to `main` whose run passed, not with the commit before. After a run that failed or was stopped, the next one therefore has everything, even when its own commit only corrects a sentence: a green run always means that the code of its commit passed on every system. Without such a run, and for a release, a scheduled and a manual run, everything runs too. `web` decides with the same script whether its jobs run, for the files that it names.

## The time of a build

More than half of the work of a clean build are analyzers. Five things keep it short:

- `DOTNET_TieredPGO=0` in `ci.yml` and in the job `clean build`. The runtime then does not count the calls inside the compiler to optimize it a second time. Set it on your computer too when you often build everything; it has to be set before the compiler server starts.
- `-graph` in `Build.cs build`. MSBuild then starts a project when those that it refers to are built, instead of letting it wait inside a process that compiles another one.
- Programs and tests have no XML documentation of the libraries beside them (`Directory.Build.props`). A program that reads it sets `AllowedReferenceRelatedFileExtensions`, as `tools/DocsSite` does.
- Jobs that need the whole solution share one build.
- Only the job `build` runs the analyzers. The legs of `test` (`Build.cs test --ci --part`), `aot-smoke`, `web` and `docs` build the same projects with `RunAnalyzers=false`.

To see where the time goes, build with `-bl -p:ReportAnalyzer=true` and open the log.

## Why a run failed

Logs and artifacts need a sign-in on GitHub; annotations do not. So the failed tests of a leg are annotations (`powersharp-eng summarize-trx --annotate`), and the steps run their command through `eng/ci/annotate.sh`, which repeats the error lines of a failed command as an annotation. Read them with:

```bash
curl https://api.github.com/repos/<owner>/<repository>/check-runs/<job id>/annotations
```

The steps of the fuzzing jobs do not do this, because a finding is private until it is fixed.

## Artifacts and retention

- `ci` publishes test results (TRX), Cobertura coverage (not from arm64, where the coverage engine sees nothing) and crash or hang dumps as artifacts, and a run summary that lists the failed tests (FR-PLT-053). The `build` job uploads the binlog at `artifacts/logs/build.binlog`, and the packages and their SBOMs for 3 days. The `aot-smoke` job uploads the sizes of its programs on each RID.
- `retention-days` of each upload step says how long an artifact is kept: 3 days for what only the run itself reads, 7 for test results. The coverage of linux-x64 is kept for 14 days, because the coverage gate of a pull request compares with the last run of `main` that passed.

## NativeAOT programs

`aot-smoke` has three parts on each Tier 1 RID. Each has a job of its own, except on the Mac, where one job does all three:

| Part | What | Reproduce with |
|---|---|---|
| `library` | `tests/PowerSharp.Aot.Smoke`, which uses every library | `dotnet run tools/Build/Build.cs -- aot` |
| `servers` | The agent server and `powersharp-mcp`, each started and asked by a client | The commands below, for `powersharp-mcp` |
| `pdf-size` | What the PDF export adds to the size of an app | `dotnet run tools/aot/PdfSize.cs` |

The libraries inside the two tool packages are linked: [eng/ToolPackage.props](../../eng/ToolPackage.props) takes out what the tool cannot reach, to keep a package below 15 MB. The `build` job therefore runs `powersharp` from its package and from the build over the same generated decks and compares every file, message and exit code, and runs the smoke client against the packed `powersharp-mcp`:

```bash
bash eng/ci/check-tool-packages.sh artifacts/packages artifacts/tool-packages
```

On `linux-x64` the leg `pdf-size` also compares the sizes of three programs and of `powersharp-mcp` with [eng/size-budgets.json](../../eng/size-budgets.json): one that loads and saves (`tools/aot/LoadSaveProbe.cs`), one that renders too, and one that exports to PDF too (`tools/aot/PdfSizeProbe.cs`). The artifact `aot-mstat-linux-x64` has the size statistics of the compiler for them. What grew between two runs:

```bash
dotnet run --project tools/PowerSharp.Eng -c Release -- size-diff before/render.mstat now/render.mstat
```

A publish with `-r` gives the RID to the restore of every library, whose lock files do not have it. So list the RIDs in the program, restore it without `-r` and publish with `--no-restore`; never switch the locked restore off.

```bash
dotnet msbuild src/PowerSharp.Mcp.Tool -t:PublishMcpBinary -p:Configuration=Release
dotnet run --project tests/PowerSharp.Mcp.Smoke -c Release -- --binary artifacts/mcp-binaries/<rid>/powersharp-mcp
```

Without an argument `tests/PowerSharp.Mcp.Smoke` runs its unit tests: the client against a recorded conversation.

## Platform hosts of the smoke scenario

Every platform runs the steps of `tests/PowerSharp.Smoke.Scenarios` and prints one `SMOKE` line for each. `eng/ci/smoke-report.sh` copies the lines into the summary of the job and fails unless the log has `SMOKE DONE PASS`. Nothing here runs for pull requests: Macs are few and emulators are slow.

| Platform | Workflow, job | How |
|---|---|---|
| `linux-arm` | `nightly`, `test-arm` | The runner builds `tests/PowerSharp.Aot.Smoke` and the test projects with `PowerSharpPortableTests`; a container for 32-bit ARM runs them on the arm64 runner, whose processor also runs 32-bit programs; there is no emulator |
| `linux-riscv64`, `linux-loongarch64` | `weekly`, `emulated` | Best effort: published with the runtime, run by `qemu-riscv64` and `qemu-loongarch64` |
| Android | `weekly`, `android` | `tests/PowerSharp.Smoke.Android`: an APK for each of the four ABIs, `eng/ci/android-smoke.sh` runs the one for x64 on an emulator |
| iOS, tvOS, Mac Catalyst | `weekly`, `apple` | `tests/PowerSharp.Smoke.Apple`: runs in a simulator of iOS and as an app of Mac Catalyst; the builds for devices are only built |
| Browser | `weekly`, `browser-wasm` | `tests/PowerSharp.Smoke.Browser` in headless Chromium. `tools/WasmHeadlessRunner` also compares what `tests/PowerSharp.Rendering.Wasm.Tests` and the canvas sample draw there |
| WASI | `weekly`, `wasi` | Best effort: `tests/PowerSharp.Smoke.Wasi` under wasmtime |

A best-effort job never fails the workflow; look at its summary. The Tier 3 hosts reference `tests/PowerSharp.Smoke.Scenarios.NoServer`, the scenario without the three libraries that need ASP.NET Core.

The hosts of Android, Apple and WASI need a workload, so they are not part of `PowerSharp.slnx`, and their lock files are not enforced. With the workload installed (`dotnet workload install android --skip-manifest-update`), build one with:

```bash
dotnet build tests/PowerSharp.Smoke.Android -c Release
dotnet build tests/PowerSharp.Smoke.Apple -c Release -p:SmokeRid=iossimulator-arm64
```

## Failure issues

- A failing `ci` run blocks the merge. No issue is opened.
- A failing scheduled job (`nightly`, `weekly`, `native`) opens **one issue per job**, `[nightly] test failing` with the label `ci-failure`. It has the run link, the legs that failed and the first error annotation. Each later failure adds a comment. The issue closes automatically when the job passes again in a scheduled run, or when the workflow does not have the job any more (FR-PLT-055). A run that a person starts changes none of these issues.
- The job `report-failures` at the end of these workflows does this with `eng/ci/report-failures.sh`. It is the only one with that permission and runs only for the schedule. A new job must be in its `needs`; `ScheduledFailureWorkflowTests` checks that.
- The job `dashboard` of `nightly` opens one issue for each test assembly with tests that failed twice, and one for the coverage, with the label `nightly-regression`. These issues and those with the label `flaky-test` do not close by themselves: a person closes them when the test is repaired.
- A lower Scorecard score than the previous run opens an issue (FR-PLT-057).

## Flaky tests

`ci` and `nightly` run a failed test once more. A test that passes then is **flaky**: the run passes and reports it. Every night the workflow `nightly` applies the rules of [spec 36, section 6.8](../spec/36-testing-conformance.md#68-flaky-test-detection) to the last 20 runs of each test (one run for each system, of `ci` on `main` and of `nightly`):

| When | What happens |
|---|---|
| A test of a time budget is slow only on GitHub | The budgets hold for the reference computers. `TimeBudget.Limit` of `tests/PowerSharp.TestUtilities` gives a test the budget on a computer of a person and a multiple of it in continuous integration. |
| A test was flaky in 2 of its last 20 runs | The job `quarantine-proposal` opens an issue with the label `flaky-test`, and a pull request that adds the test to `tests/quarantine.json` |
| A test is in `tests/quarantine.json` | The test step of `ci` and `nightly` leaves it out and names it in its summary. The job `quarantined-tests` runs it on Linux, Windows and macOS; its failure is recorded and fails nothing |
| It passed 10 nights in a row on every system, or does not exist any more | The pull request takes it off the list |
| It is on the list for more than 14 days, or no system ran it | The job `quarantine` fails, which opens its failure issue |

GitHub starts no checks for a pull request of a workflow: close and reopen it to run them. The repository setting "Allow GitHub Actions to create and approve pull requests" has to be on. By hand: `dotnet run --project tools/flaky -- help`.

## Jobs without a runner

A job that GitHub cancelled before it had a runner has no steps and the annotation "The job was not acquired by Runner of type hosted even after multiple attempts". This happens to jobs on macOS when GitHub has too few Macs. It says nothing about the code. GitHub knows of it since November 2026 ([runner-images 15291](https://github.com/actions/runner-images/issues/15291)): it affects the arm64 labels `macos-15` and `macos-26`, and `macos-latest` is `macos-26`, so another label does not help.

Few jobs on a Mac keep it rare. For each push `ci` starts three, and `native`, when the Rust core changed, two and a last one for the package: `host` does the checks, the reproducible build and the parity tests on one Mac, one after the other, and `build-apple` builds every library for Apple systems. None of these waits for another job on a Mac. Without the hashes of osx-arm64 the jobs `determinism` and `surface hashes` fail and say so. When it happens on `main`, the workflow `retry-lost-jobs` starts the failed jobs of the run again after the run has ended, up to the fifth attempt. It does so for `ci`, `native` and `weekly`, also when the clock or a person started them. It starts every failed job, because GitHub cannot start some of them. A run that a person cancelled is left alone, and so is one that has a newer run of its workflow, because that one would wait for it. On a pull request, use the button "Re-run failed jobs".

## Re-running and dispatching

- **Re-run a failed `ci` run:** use the re-run button on the run page in GitHub Actions. If the failure looks environmental, reproduce it locally first with the command in the table above.
- **Run a scheduled workflow by hand:** dispatch it from the Actions tab with `workflow_dispatch`.

## Local reproduction

Start with the command the failing job runs. The local run uses the same plan and settings:

```bash
dotnet run tools/Build/Build.cs -- format --ci
dotnet run tools/Build/Build.cs -- aot --rid linux-x64 --ci
```

`--ci` gives the locked restore and `CI=true` that CI uses. See [building.md](building.md) for every command and option.
