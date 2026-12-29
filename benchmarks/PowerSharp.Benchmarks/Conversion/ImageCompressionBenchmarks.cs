// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Conversion;
using PowerSharp.CorpusGen;

namespace PowerSharp.Benchmarks.Conversion;

/// <summary>
/// T34.14.03: making the pictures of the S deck smaller, ten JPEG pictures of 1 megapixel that are shown much smaller (NFR-LOW-006). The figure is what one core gets through: the pixels of
/// the files divided by the time of the processor, whatever the number of threads.
/// </summary>
internal static class ImageCompressionBenchmarks
{
    private const int Turns = 5;

    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Deck(SizeClass.S);
        yield return new Case<Holder>(
            () => deck.Describe("conversion.compress.images.S", "conversion", "NFR-LOW-006"),
            () => new Holder(deck.Bytes),
            static holder => _ = holder.Compress(),
            before: static holder => holder.Load(),
            after: static holder => holder.Dispose())
        {
            Figures = static holder =>
            {
                TimeSpan processor = TimeSpan.Zero;
                double pixels = 0;
                for (int i = 0; i < Turns; i++)
                {
                    holder.Load();
                    TimeSpan before = Environment.CpuUsage.TotalTime;
                    pixels += holder.Compress();
                    processor += Environment.CpuUsage.TotalTime - before;
                    holder.Dispose();
                }

                return new Dictionary<string, double>(StringComparer.Ordinal) { ["megapixelsPerCpuSecond"] = pixels / 1_000_000 / processor.TotalSeconds };
            },
        };
    }

    private sealed class Holder(byte[] deck) : IDisposable
    {
        private Presentation? _presentation;

        public void Load()
        {
            _presentation = Presentation.Load(deck);
        }

        /// <summary>Compresses the pictures and tells how many pixels they had.</summary>
        public double Compress()
        {
            ImageCompressionReport report = PresentationCompressor.CompressImages(_presentation!, new ImageCompressionOptions(TargetDpi: 96, MinBytes: 0));
            return report.DownsampledImages > 0
                ? report.Images.Sum(static image => (double)image.PixelWidthBefore * image.PixelHeightBefore)
                : throw new InvalidOperationException("No picture was made smaller.");
        }

        public void Dispose()
        {
            _presentation?.Dispose();
            _presentation = null;
        }
    }
}
