// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Import.Pdf;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Benchmarks.Import;

/// <summary>
/// T31.30.02: an import of 500 pages with one thread and with four. What it keeps is read after every fiftieth page, when the objects of the pages before are collected. The benchmark fails when that is
/// more than 256 MB (NFR-IMP-004); the images of the file are 96 KB and count.
/// </summary>
internal static class PdfMemoryBenchmarks
{
    private const int Pages = 500;
    private const int PagesPerReading = 50;
    private const long Budget = 256L * 1024 * 1024;

    public static IEnumerable<IBenchmark> Create()
    {
        foreach (int degree in new[] { 1, 4 })
        {
            yield return new Case<byte[]>(
                () => Micro.Describe("imp.pdf.memory.500pages.x" + degree.ToString(System.Globalization.CultureInfo.InvariantCulture), "import", "NFR-IMP-004", "NFR-IMP-005"),
                static () => PdfBenchmarkFiles.Create(Pages),
                file => PdfImportBenchmarks.Import(file, Options(degree), Pages))
            {
                Figures = file => Measure(file, degree),
            };
        }
    }

    private static PdfReadOptions Options(int degree)
    {
        return new PdfReadOptions { Mode = PdfImportMode.Editable, MaxDegreeOfParallelism = degree };
    }

    private static Dictionary<string, double> Measure(byte[] file, int degree)
    {
        long before = RetainedMemory.Read();
        var peak = new Peak();
        PdfImportBenchmarks.Import(file, Options(degree) with { Progress = peak }, Pages);

        if (peak.Bytes == 0)
        {
            throw new InvalidOperationException("The import reported no progress at which its memory could be read.");
        }

        // The buffers that earlier rounds left in the pools are in the first reading and are let go of during the import, so the smaller of the two readings is the process without it.
        long most = peak.Bytes - Math.Min(before, RetainedMemory.Read());
        return most <= Budget
            ? new Dictionary<string, double>(StringComparer.Ordinal) { ["peakImportBytes"] = most }
            : throw new InvalidOperationException(FormattableString.Invariant($"The import keeps {most} bytes, more than the {Budget} of NFR-IMP-004."));
    }

    private sealed class Peak : IProgress<ProgressInfo>
    {
        private long _next = PagesPerReading;

        public long Bytes { get; private set; }

        public void Report(ProgressInfo value)
        {
            // Progress is reported at intervals of time and not for every page, so the pages are what counts here and not the calls.
            if (value.Completed >= _next)
            {
                _next = value.Completed + PagesPerReading;
                Bytes = Math.Max(Bytes, RetainedMemory.Read());
            }
        }
    }
}
