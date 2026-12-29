// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Rendering;

namespace PowerSharp.Benchmarks.Scene;

/// <summary>
/// T24.27.05: building all pages of the deck with 100 slides with 1, 2 and 4 threads and server GC (NFR-SCN-002). The speedup is the median of <c>scaling.scene.w1</c> divided by that of
/// <c>scaling.scene.w4</c>.
/// </summary>
internal static class ParallelBuildBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        foreach (int threads in (int[])[1, 2, 4])
        {
            yield return new Case<Presentation>(
                () => SceneBuildBenchmarks.Describe(SceneBenchmarkDecks.Hundred, string.Create(CultureInfo.InvariantCulture, $"scaling.scene.w{threads}"), "scaling", "NFR-SCN-002") with { ServerGc = true, Tags = ["scaling"] },
                static () => SceneBuildBenchmarks.Load(SceneBenchmarkDecks.Hundred),
                presentation =>
                {
                    using var session = RenderSession.Create(presentation, new RenderOptions { MaxDegreeOfParallelism = threads });
                    if (session.BuildPages(PageSelection.AllSlides).Count() != SceneBenchmarkDecks.Hundred.Slides)
                    {
                        throw new InvalidOperationException("The deck did not have its pages.");
                    }
                });
        }
    }
}
