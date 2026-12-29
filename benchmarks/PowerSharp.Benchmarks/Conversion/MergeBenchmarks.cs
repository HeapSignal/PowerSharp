// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Scene;
using PowerSharp.Conversion;
using PowerSharp.CorpusGen;

namespace PowerSharp.Benchmarks.Conversion;

/// <summary>T34.13.01: merging ten decks of 50 slides with one design, from streams in memory into a stream in memory, so without the time of files (NFR-LOW-004).</summary>
internal static class MergeBenchmarks
{
    private const int Decks = 10;

    public static IEnumerable<IBenchmark> Create()
    {
        SceneBenchmarkDeck deck = SceneBenchmarkDecks.SingleLayout;
        yield return new Case<byte[]>(
            () => SceneBuildBenchmarks.Describe(deck, "conversion.merge.10x50", "conversion", "NFR-LOW-004"),
            () =>
            {
                using Presentation presentation = deck.Create();
                return CorpusGenerator.Save(presentation, DocumentFormat.Pptx);
            },
            static file =>
            {
                using var output = new MemoryStream();
                MergeSource[] sources = [.. Enumerable.Range(0, Decks).Select(_ => new MergeSource(Stream: new MemoryStream(file, writable: false)))];
                _ = PresentationMerger.Merge(sources, output, new MergeOptions { OutputFormat = ExportFormat.Pptx });
            });
    }
}
