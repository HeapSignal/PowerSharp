# Performance

The budgets are in [spec 35 section 9](../spec/35-nfr-performance.md#9-non-functional-requirements), and as numbers in [eng/perf-budgets.json](../../eng/perf-budgets.json).

| Page | What |
|---|---|
| [methodology.md](methodology.md) | How the times are measured, and the gate of pull requests |
| [machines.md](machines.md), [r1-runbook.md](r1-runbook.md) | The computers, and how to set up the reference computer R1 |
| [exceptions.md](exceptions.md) | Budgets that a release may miss, accepted by the owner |
| [native-gate.md](native-gate.md) | Where the native core is on by default, and why |
| [native-render-time.md](native-render-time.md) | Where the time of a native render goes, and how fast it can become |
| [tracing.md](tracing.md) | How to find out where the time goes |

## Published numbers

Every release has a page with each budget beside the measured value, and a chart for each benchmark of the last runs:

```bash
dotnet run --project tools/PowerSharp.Bench -c Release -- release-report results.json --version 1.0.0 --out artifacts/perf-pages --store artifacts/perf-trend
```

`release.yml` writes them on R1, and `powersharp-bench release-gate` refuses the release when a budget is missed without an exception. Without R1 there are no numbers, and none are published: those of another computer say nothing about the budgets.

A budget that nothing measures yet has `open` in `eng/perf-budgets.json` with the reason. It counts as missed.
