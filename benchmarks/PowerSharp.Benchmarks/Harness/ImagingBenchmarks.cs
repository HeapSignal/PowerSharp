// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Imaging;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>
/// The codecs, the resizing, the materializer and the interpreters of pictures on the harness (T14.28.01, T14.28.02, T35.05.05, TR-IMG-020), so that the nightly run compares them with the night
/// before. The budgets are checked by <c>tests/PowerSharp.Imaging.Tests/Benchmarks</c>. A case named <c>.x1000</c> is 1,000 calls.
/// </summary>
internal static class ImagingBenchmarks
{
    private static readonly PngEncoderOptions s_png = new(ColorMode: PngColorMode.Rgba);

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Decode("imaging.png.decode.1080p", static () => FileOf(CodecBenchmarks.CreateScreen(1920, 1080), s_png), "NFR-IMG-001", "NFR-IMG-014");
        yield return Decode("imaging.jpeg.decode.1080p", static () => FileOf(CodecBenchmarks.CreatePhoto(1920, 1080), new JpegEncoderOptions()), "NFR-IMG-002", "NFR-IMG-014");
        yield return Decode("imaging.jpeg.decode.progressive.1080p", static () => CodecBenchmarks.CreateJpegTwins(1920, 1080).Progressive, "NFR-IMG-002", "NFR-IMG-014");
        yield return Decode("imaging.jpeg.decode.12mp", static () => FileOf(CodecBenchmarks.CreatePhoto(4000, 3000), new JpegEncoderOptions()), "NFR-IMG-002", "NFR-NFR-061");
        yield return Decode("imaging.png.decode.12mp", static () => FileOf(CodecBenchmarks.CreatePhoto(4000, 3000), new PngEncoderOptions()), "NFR-IMG-007");

        yield return Picture("imaging.jpeg.encode.1080p", static () => CodecBenchmarks.CreatePhoto(1920, 1080), static image => CodecBenchmarks.EncodeToNull(image, new JpegEncoderOptions()), "NFR-IMG-003");
        yield return Picture("imaging.jpeg.encode.12mp", static () => CodecBenchmarks.CreatePhoto(4000, 3000), static image => CodecBenchmarks.EncodeToNull(image, new JpegEncoderOptions()));
        yield return Picture("imaging.png.encode.optimal.1080p", static () => CodecBenchmarks.CreateScreen(1920, 1080), static image => CodecBenchmarks.EncodeToNull(image, s_png), "NFR-IMG-004");
        yield return Picture(
            "imaging.png.encode.fastest.1080p",
            static () => CodecBenchmarks.CreateScreen(1920, 1080),
            static image => CodecBenchmarks.EncodeToNull(image, s_png with { Level = CompressionLevel.Fastest }),
            "NFR-IMG-004");
        yield return Picture("imaging.png.encode.optimal.12mp", static () => CodecBenchmarks.CreateScreen(4000, 3000), static image => CodecBenchmarks.EncodeToNull(image, s_png));

        yield return Picture("imaging.resample.4k", ResampleBenchmarks.CreateSource, static image => Resampler.Resample(image, 1920, 1080, ResampleFilter.Lanczos3).Dispose(), "NFR-IMG-005");
        yield return Micro.Of("imaging.emf.100000", "imaging", static () => InterpreterBenchmarks.CreateMetafile(), static data => _ = InterpreterBenchmarks.PlayMetafile(data), "NFR-IMG-006");
        yield return Micro.Of("imaging.svg.1mb", "imaging", static () => InterpreterBenchmarks.CreateSvg(), static data => _ = InterpreterBenchmarks.PlaySvg(data), "NFR-IMG-006");
        yield return Micro.Of("imaging.identify.x1000", "imaging", static () => FileOf(CodecBenchmarks.CreateScreen(1920, 1080), s_png), CodecBenchmarks.Identify, "NFR-IMG-008");
        yield return Micro.Of("imaging.materializer.hit.x1000", "imaging", static () => new ProcessingBenchmarks(), static state => state.Hit(), "NFR-IMG-009");

        // T35.05.05: the pictures of spec 35 section 5.5. All of them are made here, so no license is needed.
        yield return Decode("imaging.png.decode.rgba.12mp", static () => FileOf(CodecBenchmarks.CreateScreen(4000, 3000), s_png), "NFR-NFR-060");
        yield return Decode("imaging.jpeg.decode.progressive.12mp", static () => CodecBenchmarks.CreateJpegTwins(4000, 3000).Progressive, "NFR-NFR-061");
        yield return Picture("imaging.jpeg.encode.q85.1080p", static () => CodecBenchmarks.CreatePhoto(1920, 1080), static image => CodecBenchmarks.EncodeToNull(image, new JpegEncoderOptions(Quality: 85)), "NFR-NFR-061");
        yield return Decode("imaging.gif.decode.1mp", static () => FileOf(CodecBenchmarks.CreateScreen(1000, 1000), new GifEncoderOptions()), "NFR-NFR-062");
        yield return Decode("imaging.tiff.decode.lzw.12mp", static () => FileOf(CodecBenchmarks.CreateScreen(4000, 3000), new TiffEncoderOptions(Compression: TiffCompression.Lzw)), "NFR-NFR-062");
        yield return Decode("imaging.bmp.decode.12mp", static () => FileOf(CodecBenchmarks.CreatePhoto(4000, 3000), new BmpEncoderOptions()), "NFR-NFR-062");
        yield return Micro.Of("imaging.emf.1mb", "imaging", static () => InterpreterBenchmarks.CreateMetafile(44_000), static data => _ = InterpreterBenchmarks.PlayMetafile(data), "NFR-NFR-063");
        yield return Micro.Of("imaging.emfplus.1mb", "imaging", static () => InterpreterBenchmarks.CreateMetafilePlus(), static data => _ = InterpreterBenchmarks.PlayMetafile(data), "NFR-NFR-063");
        yield return Micro.Of("imaging.wmf.1mb", "imaging", static () => InterpreterBenchmarks.CreateWindowsMetafile(), static data => _ = InterpreterBenchmarks.PlayMetafile(data), "NFR-NFR-063");
        yield return Micro.Of("imaging.svg.500kb", "imaging", static () => InterpreterBenchmarks.CreateSvg(500_000), static data => _ = InterpreterBenchmarks.PlaySvg(data), "NFR-NFR-064");
        yield return Picture("imaging.resample.12mp-to-2mp", static () => CodecBenchmarks.CreatePhoto(4000, 3000), static image => Resampler.Resample(image, 1632, 1224, ResampleFilter.Lanczos3).Dispose(), "NFR-NFR-065");
    }

    private static IBenchmark Decode(string id, Func<byte[]> create, params string[] budgets)
    {
        return Micro.Of(id, "imaging", create, CodecBenchmarks.Decode, budgets);
    }

    private static IBenchmark Picture(string id, Func<RasterImage> create, Action<RasterImage> run, params string[] budgets)
    {
        return Micro.Of(id, "imaging", create, run, budgets);
    }

    private static byte[] FileOf(RasterImage image, EncoderOptions options)
    {
        using (image)
        {
            return CodecBenchmarks.Encode(image, options);
        }
    }
}
