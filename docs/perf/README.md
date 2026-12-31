# Performance

The budgets are in [spec 35 section 9](../spec/35-nfr-performance.md#9-non-functional-requirements), and as numbers in [eng/perf-budgets.json](../../eng/perf-budgets.json). The budgets of the other chapters are in the files beside it, most of them in [eng/chapter-perf-budgets.json](../../eng/chapter-perf-budgets.json).

| Page | What |
|---|---|
| [methodology.md](methodology.md) | How the times are measured, and the gate of pull requests |
| [machines.md](machines.md), [r1-runbook.md](r1-runbook.md) | The computers, and how to set up the reference computer R1 |
| [exceptions.md](exceptions.md) | Budgets that a release may miss, accepted by the owner |
| [native-gate.md](native-gate.md) | Where the native core is on by default, and why |
| [native-render-time.md](native-render-time.md) | Where the time of a native render goes, and how fast it can become |
| [tracing.md](tracing.md) | How to find out where the time goes |

## Published numbers

The documentation site has two pages that are made from the runs in `docs/perf/runs`: every budget beside the measured value (`performance/`), and every benchmark with a chart of its median from the second run on (`performance/benchmarks/`). They say which computer was measured. The numbers of the reference computer R1 come first; as long as there are none, the pages show those of another computer and say that these do not decide whether a budget is met.

To publish a run, measure on a computer that does nothing else, add the results, and commit the new file. Its samples are left out:

```bash
dotnet run --project tools/PowerSharp.Bench -c Release -- publish-run results.json --branch main
```

Compare only runs of one computer. The folder of a computer has its profile ([machines.md](machines.md)), system, processor and number of cores in its name.

For a release, `release.yml` measures on R1. The site of the release then has these numbers, and `powersharp-bench release-gate` refuses the release when a budget is missed without an exception. The same tables as Markdown:

```bash
dotnet run --project tools/PowerSharp.Bench -c Release -- release-report results.json --version 1.0.0 --out artifacts/perf-pages --store artifacts/perf-trend
```

A budget that nothing measures yet has `open` in `eng/perf-budgets.json` with the reason. It counts as missed.
