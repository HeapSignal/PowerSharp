// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Media;
using PowerSharp.CorpusGen;
using PowerSharp.Export.Pdf;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Memory;

/// <summary>
/// T35.07.02: the largest managed heap while an L and an XL deck become a PDF file (NFR-NFR-102), while the slides of an M deck are drawn one after the other (NFR-NFR-103), and while a deck with
/// 1 GB of media is saved again (NFR-NFR-104). The decks are files that stay on disk, and the largest heap includes the loaded deck. The exports of whole decks take long, so they
/// run once, after the timing, and the timed operation is a part of them: the first 20 slides.
/// </summary>
internal static class StreamingBenchmarks
{
    private const int TimedSlides = 20;

    public static IEnumerable<IBenchmark> Create()
    {
        foreach (SizeClass size in (SizeClass[])[SizeClass.L, SizeClass.XL])
        {
            yield return Whole(
                size,
                "memory.export.pdf." + size,
                "NFR-NFR-102",
                static presentation => Export(presentation, ExportPageSelection.Parse("1-20")),
                static presentation => Export(presentation, ExportPageSelection.All));
        }

        yield return Whole(
            SizeClass.M,
            "memory.render.images.M",
            "NFR-NFR-103",
            static presentation => Render(presentation, PageSelection.SlideRange(0, TimedSlides - 1)),
            static presentation => Render(presentation, PageSelection.AllSlides));

        yield return new Case<DeckFile>(
            static () => Micro.Describe("memory.save.media1GB", "memory", "NFR-NFR-104"),
            static () => new DeckFile(MediaObjectBenchmarks.Deck(1 << 30)),
            static deck => _ = CopyThrough(deck.Path))
        {
            Figures = static deck =>
            {
                using var heap = new PeakHeap();
                (int read, int write) = CopyThrough(deck.Path);
                return new Dictionary<string, double>(StringComparer.Ordinal)
                {
                    ["peakHeapBytes"] = heap.Stop(),
                    ["largestReadBytes"] = read,
                    ["largestWriteBytes"] = write,
                };
            },
        };
    }

    private static Case<DeckFile> Whole(SizeClass size, string id, string budget, Action<Presentation> part, Action<Presentation> whole)
    {
        var deck = Input.Deck(size);
        return new Case<DeckFile>(
            () => deck.Describe(id, "memory", budget),
            () => DeckFile.Create(size),
            file =>
            {
                using var presentation = Presentation.Load(file.Path);
                part(presentation);
            })
        {
            Figures = file =>
            {
                using var heap = new PeakHeap();
                using var presentation = Presentation.Load(file.Path);
                whole(presentation);
                return new Dictionary<string, double>(StringComparer.Ordinal) { ["peakHeapBytes"] = heap.Stop(), ["slides"] = presentation.Slides.Count };
            },
        };
    }

    private static void Export(Presentation presentation, ExportPageSelection pages)
    {
        var options = new PdfExportOptions { Pages = pages };
        _ = presentation.SaveAsPdf(Stream.Null, options with
        {
            Metadata = options.Metadata with { Title = "Benchmark", Language = "en-US" },
            Runtime = options.Runtime with { MaxDegreeOfParallelism = 1 },
        });
    }

    private static void Render(Presentation presentation, PageSelection pages)
    {
        presentation.SaveAsImages(static _ => Stream.Null, new RasterOptions { Width = 1920, Height = 1080 }, new RenderOptions { MaxDegreeOfParallelism = 1 }, pages);
    }

    private static (int LargestRead, int LargestWrite) CopyThrough(string path)
    {
        using var source = new WatchedStream(File.OpenRead(path));
        using var target = new WatchedStream(Stream.Null);
        using var presentation = Presentation.Load(source, new LoadOptions { SourceAccess = SourceAccess.KeepOpen });
        presentation.Save(target, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } });
        return target.Total > 1L << 30 ? (source.Largest, target.Largest) : throw new InvalidOperationException("The media was not saved.");
    }

    private sealed class DeckFile(string path) : IDisposable
    {
        public string Path { get; } = path;

        // Not through the inputs, which keep their bytes: they would be in the heap that is measured.
        public static DeckFile Create(SizeClass size)
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.IO.Path.GetRandomFileName() + ".pptx");
            File.WriteAllBytes(path, CorpusGenerator.Generate(size));
            return new DeckFile(path);
        }

        public void Dispose()
        {
            File.Delete(Path);
        }
    }

    /// <summary>Remembers the largest buffer that was read or written at once.</summary>
    private sealed class WatchedStream(Stream inner) : Stream
    {
        public int Largest { get; private set; }

        public long Total { get; private set; }

        public override bool CanRead => inner.CanRead;

        public override bool CanSeek => inner.CanSeek;

        public override bool CanWrite => inner.CanWrite;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            int read = inner.Read(buffer);
            Count(read);
            return read;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Count(buffer.Length);
            inner.Write(buffer);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return inner.Seek(offset, origin);
        }

        public override void SetLength(long value)
        {
            inner.SetLength(value);
        }

        public override void Flush()
        {
            inner.Flush();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }

        private void Count(int bytes)
        {
            Largest = Math.Max(Largest, bytes);
            Total += bytes;
        }
    }
}
