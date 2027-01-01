// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Rendering;
using PowerSharp.CorpusGen;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Native;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Benchmarks.Native;

/// <summary>
/// T26.08.06, FR-NAT-071: how much of a render the managed decoders of PNG and JPEG need, which is the most that decoding in the native core could save. The pages are those of the render suite
/// (spec 35), whose two pictures are JPEG files, and the same page with the pictures as PNG files. docs/native/image-decoding-decision.md says what the figures mean.
/// </summary>
/// <remarks>
/// The timed operation is the render by the native core where it is there, else by the managed backend. The figures are medians of <see cref="Rounds"/> rounds in which both take turns:
/// <c>decodeMs</c> for the pictures of the page one after the other, at the size that the page asks for, <c>picturesMs</c> for everything that turns them into the pixels that are drawn, and
/// <c>managedRenderMs</c>, <c>nativeRenderMs</c> and the shares of the decoders in them.
/// </remarks>
internal static class DecodeShareBenchmarks
{
    private const int Rounds = 15;

    public static IEnumerable<IBenchmark> Create()
    {
        // One input for all pages: it knows its hash only after it was built.
        foreach ((string format, Input deck) in new[] { ("jpeg", Input.Deck(SizeClass.XS)), ("png", Input.Built("built/png-slide.pptx", "XS", PngDeck)) })
        {
            foreach ((string page, int width, int height) in new[] { ("thumbnail", 320, 180), ("1080p", 1920, 1080), ("4k", 3840, 2160) })
            {
                RasterBackendKind backend = NativeRenderCore.IsAvailable ? RasterBackendKind.Native : RasterBackendKind.Managed;
                yield return new Case<Page>(
                    () => deck.Describe($"native.decodeshare.{format}.{page}", "render") with { Backend = backend == RasterBackendKind.Native ? "native" : "managed" },
                    () => new Page(deck.Bytes, width, height),
                    state => state.Render(backend),
                    after: null)
                {
                    Figures = static state => state.Measure(Rounds),
                };
            }
        }
    }

    // The typical slide with the pixels of its pictures in PNG files.
    private static byte[] PngDeck()
    {
        using var presentation = Presentation.Load(Input.Deck(SizeClass.XS).Bytes);
        ImageReference[] pictures =
        [
            .. presentation.Images.Take(TypicalSlide.PictureCount).ToArray().Select(picture =>
            {
                using var png = new MemoryStream();
                RasterImage.Decode(picture.ReadAllBytes().Span).Encode(png, new PngEncoderOptions());
                return presentation.Images.Add(png.ToArray()).Reference;
            }),
        ];
        TypicalSlide.Fill(presentation.Slides[0], new CorpusRandom(1), pictures);
        return CorpusGenerator.Save(presentation, DocumentFormat.Pptx);
    }

    private sealed class Page
    {
        private readonly Presentation _presentation;
        private readonly int _width;
        private readonly int _height;
        private readonly (byte[] Bytes, Size2I Target)[] _pictures;

        public Page(byte[] deck, int width, int height)
        {
            (_presentation, _width, _height) = (Presentation.Load(deck), width, height);
            var pictures = new Recorder();
            Draw(RasterBackendKind.Managed, pictures);
            if (pictures.Targets.Count != TypicalSlide.PictureCount)
            {
                throw new InvalidOperationException($"The page has asked for {pictures.Targets.Count} pictures instead of {TypicalSlide.PictureCount}.");
            }

            // Both pictures have the same size on the page.
            IEnumerable<PresentationImage> used = _presentation.Images.Where(static image => image.Usages.Count > 0);
            _pictures = [.. used.Zip(pictures.Targets, static (image, target) => (image.ReadAllBytes().ToArray(), target))];
            Render(RasterBackendKind.Managed);
        }

        // The pictures of an earlier render would not be decoded again.
        public void Render(RasterBackendKind backend)
        {
            KeptPictures.For(_presentation).Clear();
            using RenderedImage image = _presentation.Slides[0].RenderToImage(RenderBenchmarks.Options(_width, _height, backend));
            if (image.Backend != backend)
            {
                throw new InvalidOperationException($"The page was drawn by {image.Backend} ({image.BackendFallback}).");
            }
        }

        public Dictionary<string, double> Measure(int rounds)
        {
            RasterBackendKind[] backends = NativeRenderCore.IsAvailable ? [RasterBackendKind.Managed, RasterBackendKind.Native] : [RasterBackendKind.Managed];
            double[][] renders = [.. backends.Select(_ => new double[rounds])];
            (double[] decode, double[] pictures) = (new double[rounds], new double[rounds]);
            for (int round = 0; round < rounds; round++)
            {
                decode[round] = Timing.Milliseconds(Decode);
                var recorder = new Recorder();
                Draw(RasterBackendKind.Managed, recorder);
                pictures[round] = recorder.Milliseconds;
                for (int i = 0; i < backends.Length; i++)
                {
                    renders[i][round] = Timing.Milliseconds(() => Render(backends[i]));
                }
            }

            double decodeMs = Timing.Median(decode);
            var figures = new Dictionary<string, double>(StringComparer.Ordinal) { ["decodeMs"] = decodeMs, ["picturesMs"] = Timing.Median(pictures) };
            for (int i = 0; i < backends.Length; i++)
            {
                string name = backends[i] == RasterBackendKind.Native ? "native" : "managed";
                double render = Timing.Median(renders[i]);
                figures[name + "RenderMs"] = render;
                figures[name + "DecodeShare"] = decodeMs / render;
            }

            return figures;
        }

        private void Decode()
        {
            foreach ((byte[] bytes, Size2I target) in _pictures)
            {
                _ = RasterImage.Decode(bytes, new DecodeOptions { TargetSize = target });
            }
        }

        // The session is new each time, because it keeps what it has decoded.
        private void Draw(RasterBackendKind backend, Recorder recorder)
        {
            using var session = RenderSession.Create(_presentation);
            recorder.Inner = session.ImageMaterializer;
            RasterOptions options = RenderBenchmarks.Options(_width, _height, backend);
            RasterBackendOptions backendOptions = (options.BackendOptions ?? RasterBackendOptions.Default) with { ImageMaterializer = recorder };
            using RenderedImage image = _presentation.Slides[0].RenderToImage(options with { BackendOptions = backendOptions });
        }
    }

    /// <summary>Counts the time in which pictures are prepared, and remembers the sizes that were asked for.</summary>
    private sealed class Recorder : IImageMaterializer
    {
        public IImageMaterializer Inner { get; set; } = null!;

        public List<Size2I> Targets { get; } = [];

        public double Milliseconds { get; private set; }

        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            MaterializedImage? result = null;
            Milliseconds += Timing.Milliseconds(() => result = Inner.Materialize(image, targetPixelSize, cancellationToken));
            Targets.Add(targetPixelSize);
            return result!;
        }
    }
}
