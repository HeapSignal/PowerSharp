// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Benchmarks.Memory;

/// <summary>The managed memory of a load: what the deck keeps, and the most that there was on the way.</summary>
internal static class LoadMemory
{
    public static Dictionary<string, double> Measure(byte[] file, DocumentFormat format)
    {
        var options = new LoadOptions { Format = format };

        // The first load leaves what the process keeps for every deck, which is not counted.
        Presentation.Load(file, options).Dispose();
        using var heap = new PeakHeap();
        long before = RetainedMemory.Read();
        using var presentation = Presentation.Load(file, options);
        long peak = heap.Stop();
        long kept = RetainedMemory.Read() - before;
        GC.KeepAlive(presentation);
        return new Dictionary<string, double>(StringComparer.Ordinal) { ["peakHeapBytes"] = peak, ["heapAfterLoadBytes"] = kept };
    }
}
