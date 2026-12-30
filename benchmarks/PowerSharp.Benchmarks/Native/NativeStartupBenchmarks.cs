// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Rendering.Native;

namespace PowerSharp.Benchmarks.Native;

/// <summary>
/// T26.15.05: the time from the first use of the core to its first context, in a process that did not use it before (NFR-NAT-003). The figure
/// <c>loadAndContextMs</c> is the median of <see cref="Processes"/> processes; the timed operation is one process as a whole.
/// </summary>
internal static class NativeStartupBenchmarks
{
    private const int Processes = 15;

    public static IEnumerable<IBenchmark> Create()
    {
        if (NativeRenderCore.IsAvailable)
        {
            yield return new Case<object>(
                static () => Micro.Describe("native.startup", "startup", "NFR-NAT-003") with { Backend = "native" },
                static () => new object(),
                static _ => NativeProbe.Start(NativeProbe.Load))
            {
                Figures = static _ => new Dictionary<string, double>(StringComparer.Ordinal) { ["loadAndContextMs"] = NativeProbe.Median(Processes, NativeProbe.Load) },
            };
        }
    }
}
