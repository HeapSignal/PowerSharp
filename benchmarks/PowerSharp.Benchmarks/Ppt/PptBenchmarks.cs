// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Formats;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Load;
using PowerSharp.Benchmarks.Memory;
using PowerSharp.Benchmarks.Packaging;
using PowerSharp.CorpusGen;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Benchmarks.Ppt;

/// <summary>
/// T22.27.03: a PPT file of 20 MB with 50 slides: loading it and the memory that this takes (NFR-PPT-001, 002), saving it, whose allocation is in the result beside <c>fileBytes</c>
/// (NFR-PPT-003), and reading only its properties (NFR-PPT-004).
/// </summary>
internal static class PptBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Built(TwentyMegabyteDeck.Id + ".ppt", "none", static () => TwentyMegabyteDeck.Save(DocumentFormat.Ppt));
        yield return new Case<byte[]>(
            () => deck.Describe("ppt.load.20MB", "load", "NFR-PPT-001", "NFR-PPT-002"),
            () => deck.Bytes,
            static bytes => PptxLoadBenchmarks.Load(bytes, DocumentFormat.Ppt))
        {
            Figures = static bytes =>
            {
                Dictionary<string, double> figures = LoadMemory.Measure(bytes, DocumentFormat.Ppt);
                figures["documentStreamBytes"] = DocumentStreamBytes(bytes);
                return figures;
            },
        };
        yield return new Case<Tuple<Presentation, MemoryStream>>(
            () => deck.Describe("ppt.save.20MB", "save", "NFR-PPT-003"),
            () => Tuple.Create(Presentation.Load(deck.Bytes), new MemoryStream()),
            static state => state.Item1.Save(state.Item2, DocumentFormat.Ppt),
            before: static state => state.Item2.SetLength(0))
        {
            Figures = static state => new Dictionary<string, double>(StringComparer.Ordinal) { ["fileBytes"] = state.Item2.Length },
        };
        yield return new Case<MemoryStream>(
            () => deck.Describe("ppt.inspect.20MB", "load", "NFR-PPT-004"),
            () => new MemoryStream(deck.Bytes, writable: false),
            static stream => _ = Presentation.Inspect(stream),
            before: static stream => stream.Position = 0);
    }

    private static long DocumentStreamBytes(byte[] file)
    {
        using OperationScope scope = ZipBenchmarks.Scope();
        using var compound = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
        return compound.Root.GetStream("PowerPoint Document")!.Length;
    }
}
