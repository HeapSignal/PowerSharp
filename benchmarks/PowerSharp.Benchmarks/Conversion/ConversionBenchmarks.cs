// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Conversion;
using PowerSharp.CorpusGen;
using PowerSharp.Export.Pdf;

namespace PowerSharp.Benchmarks.Conversion;

/// <summary>
/// T34.13.01: a PDF of 50 slides through <see cref="Converter"/>, and how much longer that takes than the exporter alone (NFR-LOW-001). The difference is far below what two separate
/// measurements vary by, so both ways take turns and the figure compares their medians.
/// </summary>
internal static class ConversionBenchmarks
{
    private const int Turns = 21;

    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Deck(SizeClass.M);
        yield return new Case<Presentation>(
            () => deck.Describe("conversion.pdf.M", "conversion", "NFR-LOW-001"),
            () => Presentation.Load(deck.Bytes),
            Convert)
        {
            Figures = static presentation =>
            {
                double[] direct = new double[Turns];
                double[] converted = new double[Turns];
                for (int i = 0; i < Turns; i++)
                {
                    direct[i] = Timing.Milliseconds(() => Export(presentation));
                    converted[i] = Timing.Milliseconds(() => Convert(presentation));
                }

                double exporter = Timing.Median(direct);
                double converter = Timing.Median(converted);
                return new Dictionary<string, double>(StringComparer.Ordinal)
                {
                    ["exporterMs"] = exporter,
                    ["converterMs"] = converter,
                    ["overheadPercent"] = 100 * ((converter / exporter) - 1),
                };
            },
        };
    }

    private static PdfExportOptions Options()
    {
        var options = new PdfExportOptions();
        return options with { Metadata = options.Metadata with { Title = "Benchmark", Language = "en-US" }, Runtime = options.Runtime with { MaxDegreeOfParallelism = 1 } };
    }

    private static void Convert(Presentation presentation)
    {
        using var output = new MemoryStream();
        _ = Converter.Convert(presentation, output, ExportFormat.Pdf, new ConvertOptions { Pdf = Options() });
    }

    private static void Export(Presentation presentation)
    {
        using var output = new MemoryStream();
        _ = presentation.SaveAsPdf(output, Options());
    }
}
