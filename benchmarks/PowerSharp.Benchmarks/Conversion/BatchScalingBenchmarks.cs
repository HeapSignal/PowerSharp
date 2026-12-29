// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Conversion;
using PowerSharp.CorpusGen;
using PowerSharp.Export.Pdf;

namespace PowerSharp.Benchmarks.Conversion;

/// <summary>
/// T34.14.02: 200 files that become PDF files with 1, 2, 4 and 8 workers and server GC (NFR-LOW-002). The speedup of N workers is the median of <c>scaling.convert.w1</c> divided by that of
/// <c>scaling.convert.wN</c>.
/// </summary>
internal static class BatchScalingBenchmarks
{
    private const int Files = 200;

    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Deck(SizeClass.XS);
        foreach (int workers in (int[])[1, 2, 4, 8])
        {
            yield return new Case<Folder>(
                () => deck.Describe(string.Create(CultureInfo.InvariantCulture, $"scaling.convert.w{workers}"), "scaling", "NFR-LOW-002") with { ServerGc = true, Tags = ["scaling"] },
                () => new Folder(deck.Bytes),
                folder => folder.Convert(workers));
        }
    }

    private sealed class Folder : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("powersharp-bench-");
        private readonly string[] _inputs;
        private readonly string _output;

        public Folder(byte[] deck)
        {
            _output = _root.CreateSubdirectory("out").FullName;
            _inputs = [.. Enumerable.Range(0, Files).Select(i => Path.Combine(_root.FullName, string.Create(CultureInfo.InvariantCulture, $"deck{i:000}.pptx")))];
            foreach (string input in _inputs)
            {
                File.WriteAllBytes(input, deck);
            }
        }

        public void Convert(int workers)
        {
            var pdf = new PdfExportOptions();
            BatchConversionResult result = Converter.ConvertBatch(
                _inputs,
                _output,
                new ConvertOptions
                {
                    Format = ExportFormat.Pdf,
                    MaxDegreeOfParallelism = workers,
                    Overwrite = true,
                    Pdf = pdf with { Metadata = pdf.Metadata with { Title = "Benchmark", Language = "en-US" } },
                });
            if (result.Items.FirstOrDefault(static item => !item.Succeeded) is { } failed)
            {
                throw new InvalidOperationException(failed.InputPath + ": " + failed.ErrorMessage);
            }
        }

        public void Dispose()
        {
            _root.Delete(recursive: true);
        }
    }
}
