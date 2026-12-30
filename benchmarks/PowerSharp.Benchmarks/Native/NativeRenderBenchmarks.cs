// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Rendering;
using PowerSharp.CorpusGen;
using PowerSharp.Rendering.Native;

namespace PowerSharp.Benchmarks.Native;

/// <summary>
/// T26.15.05: the typical slide drawn by the native core with one thread, for the comparison with <c>render.1080p</c> (NFR-NAT-001), and at 4K
/// with one and with four threads (NFR-NAT-002). <c>eng/native-perf-budgets.json</c> has the quotients.
/// </summary>
/// <remarks>The IDs do not end in <c>.native</c>: the enablement gate takes the mean over all pairs with such an ID.</remarks>
internal static class NativeRenderBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        if (!NativeRenderCore.IsAvailable)
        {
            yield break;
        }

        var deck = Input.Deck(SizeClass.XS);
        yield return RenderBenchmarks.Render(deck, "native.render.1080p.1thread", RenderBenchmarks.NativeOptions(1920, 1080, 1), "native", "NFR-NAT-001");
        yield return RenderBenchmarks.Render(deck, "native.render.4k.1thread", RenderBenchmarks.NativeOptions(3840, 2160, 1), "native", "NFR-NAT-002");
        yield return RenderBenchmarks.Render(deck, "native.render.4k.4threads", RenderBenchmarks.NativeOptions(3840, 2160, 4), "native", "NFR-NAT-002");
    }
}
