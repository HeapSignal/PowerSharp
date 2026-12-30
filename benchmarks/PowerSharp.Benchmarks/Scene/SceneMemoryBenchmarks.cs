// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Graphics;
using PowerSharp.Rendering;
using PowerSharp.Testing;

namespace PowerSharp.Benchmarks.Scene;

/// <summary>T24.27.04: the memory of the display lists of all pages of the deck with 100 slides (NFR-SCN-005), read once after the building of the pages was timed.</summary>
internal static class SceneMemoryBenchmarks
{
    // NFR-SCN-005. The memory is the same on every computer, so the benchmark itself holds the limit.
    private const long BudgetBytes = 64L * 1024 * 1024;

    public static IEnumerable<IBenchmark> Create()
    {
        yield return new Case<Presentation>(
            static () => SceneBuildBenchmarks.Describe(SceneBenchmarkDecks.Hundred, "memory.scene.100", "memory", "NFR-SCN-005"),
            static () => SceneBuildBenchmarks.Load(SceneBenchmarkDecks.Hundred),
            static presentation => _ = Build(presentation))
        {
            Figures = static presentation =>
            {
                // What the presentation and the process remember is there after the first build and not counted.
                _ = Build(presentation);
                long before = RetainedMemory.Read();
                DisplayList[] lists = Build(presentation);
                long bytes = RetainedMemory.Read() - before;
                GC.KeepAlive(lists);
                if (bytes >= BudgetBytes)
                {
                    throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The display lists hold {bytes} bytes, the limit is {BudgetBytes}."));
                }

                return new Dictionary<string, double>(StringComparer.Ordinal) { ["displayListsBytes"] = bytes, ["pages"] = lists.Length };
            },
        };
    }

    private static DisplayList[] Build(Presentation presentation)
    {
        using var session = RenderSession.Create(presentation, new RenderOptions { MaxDegreeOfParallelism = 1 });
        return [.. session.BuildPages(PageSelection.AllSlides).Select(static page => page.DisplayList)];
    }
}
