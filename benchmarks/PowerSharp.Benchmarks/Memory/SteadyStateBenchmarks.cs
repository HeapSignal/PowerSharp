// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.Tracing;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Export.Pdf;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Memory;

/// <summary>
/// T35.07.03: what a slide costs once everything is warm: the managed memory that drawing it allocates and how much of that is in the large object heap (NFR-NFR-105), and the
/// collections of generation 2 for each 20 slides while decks are converted one after the other (NFR-NFR-106).
/// </summary>
internal static class SteadyStateBenchmarks
{
    private const int Decks = 10;

    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Deck(SizeClass.M);
        yield return new Case<Presentation>(
            () => deck.Describe("memory.steady.render.M", "memory", "NFR-NFR-105"),
            () => Presentation.Load(deck.Bytes),
            Render)
        {
            Figures = static presentation =>
            {
                using var large = new LargeObjects();
                long before = GC.GetTotalAllocatedBytes(precise: true);
                Render(presentation);
                double slides = presentation.Slides.Count;
                return new Dictionary<string, double>(StringComparer.Ordinal)
                {
                    ["allocatedPerSlideBytes"] = (GC.GetTotalAllocatedBytes(precise: true) - before) / slides,
                    ["largeObjectsPerSlideBytes"] = large.Bytes / slides,
                };
            },
        };
        yield return new Case<byte[]>(
            () => deck.Describe("memory.steady.convert.M", "memory", "NFR-NFR-106"),
            () => deck.Bytes,
            static bytes => _ = Convert(bytes))
        {
            Figures = static bytes =>
            {
                int before = GC.CollectionCount(2);
                double slides = 0;
                for (int i = 0; i < Decks; i++)
                {
                    slides += Convert(bytes);
                }

                return new Dictionary<string, double>(StringComparer.Ordinal) { ["gen2Per20Slides"] = (GC.CollectionCount(2) - before) / slides * 20 };
            },
        };
    }

    // The pictures go nowhere, and a bitmap is written as it is: no buffer of an output is counted.
    private static void Render(Presentation presentation)
    {
        presentation.SaveAsImages(static _ => Stream.Null, new RasterOptions { Width = 1920, Height = 1080, Format = RasterFormat.Bmp }, new RenderOptions { MaxDegreeOfParallelism = 1 });
    }

    private static int Convert(byte[] deck)
    {
        using var presentation = Presentation.Load(deck);
        var options = new PdfExportOptions();
        _ = presentation.SaveAsPdf(Stream.Null, options with
        {
            Metadata = options.Metadata with { Title = "Benchmark", Language = "en-US" },
            Runtime = options.Runtime with { MaxDegreeOfParallelism = 1 },
        });
        return presentation.Slides.Count;
    }

    /// <summary>Adds up what goes into the large object heap. The runtime tells of it once for about each 100 KB, so the sum is right to that.</summary>
    private sealed class LargeObjects : EventListener
    {
        private const EventKeywords Collections = (EventKeywords)0x1;
        private const int AllocationTick = 10;
        private const uint LargeObjectHeap = 1;

        private long _bytes;

        public long Bytes => Interlocked.Read(ref _bytes);

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name == "Microsoft-Windows-DotNETRuntime")
            {
                EnableEvents(eventSource, EventLevel.Verbose, Collections);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            // GCAllocationTick_V4: the amount, the kind of the heap, the instance of the runtime, the amount with 64 bits.
            if (eventData.EventId == AllocationTick && eventData.Payload is [_, LargeObjectHeap, _, ulong amount, ..])
            {
                _ = Interlocked.Add(ref _bytes, (long)amount);
            }
        }
    }
}
