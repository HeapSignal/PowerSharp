// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Rendering.Native;

namespace PowerSharp.Benchmarks.Native;

/// <summary>
/// T26.15.05: how much the largest memory of a process grows while the typical slide is drawn at 1920 by 1080 and at 3840 by 2160 pixels, by each
/// backend (NFR-NAT-005). The memory of the core is not on the managed heap, so the figures are those of the operating system, each the median of
/// <see cref="Processes"/> processes that draw the page once. The timed operation is one such process.
/// </summary>
internal static class NativeMemoryBenchmarks
{
    private const int Processes = 7;

    public static IEnumerable<IBenchmark> Create()
    {
        if (!NativeRenderCore.IsAvailable)
        {
            yield break;
        }

        foreach ((string name, string width, string height) in new[] { ("1080p", "1920", "1080"), ("4k", "3840", "2160") })
        {
            yield return new Case<object>(
                () => Micro.Describe("native.memory." + name, "memory", "NFR-NAT-005") with { Backend = "native" },
                static () => new object(),
                _ => NativeProbe.Start(NativeProbe.Memory, "native", width, height))
            {
                Figures = _ => new Dictionary<string, double>(StringComparer.Ordinal)
                {
                    ["nativePeakBytes"] = NativeProbe.Median(Processes, NativeProbe.Memory, "native", width, height),
                    ["managedPeakBytes"] = NativeProbe.Median(Processes, NativeProbe.Memory, "managed", width, height),
                },
            };
        }
    }
}
