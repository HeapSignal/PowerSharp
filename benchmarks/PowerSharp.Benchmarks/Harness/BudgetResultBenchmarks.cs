// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Animation;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Equations;
using PowerSharp.Benchmarks.Media;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>
/// The benchmarks that give a <see cref="BudgetResult"/>, on the harness: equations (T19.23.05), animations (T20.29.06) and media and objects (T15.22.04). They measure what a budget is about by
/// more than one timing, such as a load less that of the same deck without the content. So the time of the operation here is that of a small round of all of it, and the figures
/// <c>milliseconds</c> and <c>bytes</c> are what the budget is compared with; <c>budgetMilliseconds</c> and <c>budgetBytes</c> are the budget where it has one.
/// </summary>
internal static class BudgetResultBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return Of("math.read.1000", "math", static runs => MathIoBenchmarks.Read(runs: runs), 40, "NFR-MTH-003");
        yield return Of("math.write.1000", "math", static runs => MathIoBenchmarks.Write(runs: runs), 40, "NFR-MTH-003");
        yield return Of("math.fallbackpicture", "math", static runs => MathIoBenchmarks.FallbackPicture(runs), 100, "NFR-MTH-006");
        yield return Of("animation.read.200", "animation", static runs => TimingReadWriteBenchmarks.Read(runs: runs), 500, "NFR-ANI-001");
        yield return Of("animation.write.200", "animation", static runs => TimingReadWriteBenchmarks.Write(runs: runs), 500, "NFR-ANI-002");
        // Making the file of 1 GB takes seconds, so the round has one of 1 MB.
        yield return new BudgetFigures(
            Micro.Describe("media.load.1GB", "media", "NFR-MED-001"), static runs => MediaObjectBenchmarks.LoadWithMedia(runs == 1 ? 1 << 20 : 1 << 30, runs), 5);
        yield return Of("media.probe", "media", MediaObjectBenchmarks.Probe, 50, "NFR-MED-002");
        yield return Of("media.ink.read.100000", "media", MediaObjectBenchmarks.InkParsing, 50, "NFR-MED-003");
        yield return Of("media.ink.scene.100000", "media", MediaObjectBenchmarks.InkScene, 50, "NFR-MED-003");
        yield return Of("media.webvtt.1MB", "media", MediaObjectBenchmarks.WebVtt, 50, "NFR-MED-004");
        yield return Of("media.glb.20MB", "media", MediaObjectBenchmarks.Model, 50, "NFR-MED-005");
        yield return Of("media.oleinfo.16MB", "media", MediaObjectBenchmarks.OleInfo, 50, "NFR-MED-006");
    }

    private static BudgetFigures Of(string id, string category, Func<int, BudgetResult> measure, int runs, string budget)
    {
        return new BudgetFigures(Micro.Describe(id, category, budget), measure, runs);
    }

    private sealed class BudgetFigures(BenchmarkDescriptor descriptor, Func<int, BudgetResult> measure, int runs) : IBenchmark
    {
        public BenchmarkDescriptor Descriptor => descriptor;

        public void Setup(int degreeOfParallelism)
        {
        }

        public void Run(int worker)
        {
            _ = measure(1);
        }

        public IReadOnlyDictionary<string, double> Measure()
        {
            BudgetResult result = measure(runs);
            return new Dictionary<string, double>(StringComparer.Ordinal)
            {
                ["milliseconds"] = result.Milliseconds,
                ["bytes"] = result.Bytes,
                ["budgetMilliseconds"] = result.BudgetMilliseconds,
                ["budgetBytes"] = result.BudgetBytes,
            };
        }
    }
}
