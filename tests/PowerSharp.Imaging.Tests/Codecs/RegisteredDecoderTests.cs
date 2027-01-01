// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using ImageFormat = PowerSharp.Primitives.Imaging.ImageFormat;

namespace PowerSharp.Imaging.Tests.Codecs;

/// <summary>Decoders that an application registers for formats that the library does not decode (T14.31.01, FR-IMG-386).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-386")]
public sealed class RegisteredDecoderTests
{
    private static readonly byte[] s_file = TestPictureDecoder.File(10, 20, 30);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Decode_RegisteredFormat_GivesThePixels(bool fromStream)
    {
        var decoder = new TestPictureDecoder();
        DecodeOptions options = With(decoder);
        using var stream = new MemoryStream(s_file);

        using RasterImage image = fromStream ? RasterImage.Decode(stream, options) : RasterImage.Decode(s_file, options);

        Assert.AreEqual((16, 16, PixelFormat.Rgb24), (image.Width, image.Height, image.PixelFormat));
        Assert.AreSequenceEqual<byte>([10, 20, 30], image.GetRowSpan(15)[45..48].ToArray());
        Assert.AreEqual(1, decoder.Calls);
    }

    [TestMethod]
    public void Decode_WithoutADecoder_ReportsTheFormat()
    {
        var sink = new CollectingDiagnosticsSink();

        ImageDecodeException error = Assert.ThrowsExactly<ImageDecodeException>(() => RasterImage.Decode(s_file, new DecodeOptions { Diagnostics = sink }));

        Assert.AreEqual("PS1404", error.Code.ToString());
        Assert.AreEqual(ImageFormat.JpegXl, error.Format);
        Assert.Contains("register", error.Message);
        Assert.AreEqual("PS1404", sink.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void CanDecode_IsOfTheSetOnly()
    {
        var set = new ImageDecoderSet(new TestPictureDecoder());

        Assert.IsTrue(set.CanDecode(ImageFormat.JpegXl));
        Assert.IsTrue(set.CanDecode(ImageFormat.Png));
        Assert.IsFalse(set.CanDecode(ImageFormat.Heic));
        Assert.IsFalse(ImageCodecs.CanDecode(ImageFormat.JpegXl), "A set changes nothing for the rest of the process.");
        Assert.IsFalse(ImageDecoderSet.Default.CanDecode(ImageFormat.JpegXl));
    }

    [TestMethod]
    public void Decode_StatedProperties_AreThoseOfTheImage()
    {
        byte[] pixels = [1, 2, 3, 4, 5, 6, 0, 0, 7, 8, 9, 10, 11, 12];
        var answer = new DecodedImage(2, 2, PixelFormat.Rgb24, pixels, stride: 8) { DpiX = 300, DpiY = 150, Orientation = ExifOrientation.Rotate90 };

        using var stored = RasterImage.Decode(s_file, With(_ => answer) with { ApplyOrientation = false });

        Assert.AreEqual((300d, 150d), (Math.Round(stored.DpiX), Math.Round(stored.DpiY)));
        Assert.AreEqual(ExifOrientation.Rotate90, stored.Metadata.Orientation);
        Assert.AreSequenceEqual<byte>([1, 2, 3, 4, 5, 6], stored.GetRowSpan(0)[..6].ToArray());
        Assert.AreSequenceEqual<byte>([7, 8, 9, 10, 11, 12], stored.GetRowSpan(1)[..6].ToArray());
    }

    [TestMethod]
    public void Decode_PremultipliedPixels_AreDivided()
    {
        var answer = new DecodedImage(1, 1, PixelFormat.Rgba32Premultiplied, new byte[] { 64, 32, 0, 128 });

        using var image = RasterImage.Decode(s_file, With(_ => answer));

        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);
        Assert.AreSequenceEqual<byte>([128, 64, 0, 128], image.GetRowSpan(0)[..4].ToArray());
    }

    [TestMethod]
    public void Decode_ColorNumbers_AreMappedToSrgb()
    {
        var plain = new DecodedImage(1, 1, PixelFormat.Rgb24, new byte[] { 200, 100, 50 });
        var wide = new DecodedImage(1, 1, PixelFormat.Rgb24, new byte[] { 200, 100, 50 }) { ColorPrimaries = 12, TransferCharacteristics = 13 };

        using var same = RasterImage.Decode(s_file, With(_ => plain));
        using var mapped = RasterImage.Decode(s_file, With(_ => wide));
        using var kept = RasterImage.Decode(s_file, With(_ => wide) with { Color = ColorConversion.None });

        Assert.AreSequenceEqual<byte>([200, 100, 50], same.GetRowSpan(0)[..3].ToArray());
        Assert.AreSequenceEqual<byte>([200, 100, 50], kept.GetRowSpan(0)[..3].ToArray());
        Assert.IsGreaterThan(200, mapped.GetRowSpan(0)[0], "Red of Display P3 is stronger than that of sRGB.");
    }

    [TestMethod]
    public void Decode_PartOfTheRows_ShowsThemAndReports()
    {
        var sink = new CollectingDiagnosticsSink();
        var answer = new DecodedImage(1, 4, PixelFormat.Gray8, new byte[] { 9, 9, 9, 9 }) { CompleteRows = 2 };

        using var image = RasterImage.Decode(s_file, With(_ => answer) with { Diagnostics = sink });

        Assert.AreEqual((9, 0), (image.GetRowSpan(1)[0], image.GetRowSpan(2)[0]));
        Assert.AreEqual("PS1402", sink.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void Decode_HeaderOverTheLimit_NeverReachesTheDecoder()
    {
        var decoder = new TestPictureDecoder();
        DecodeOptions options = With(decoder) with { Limits = new ImageLimits(MaxPixels: 200) { Action = LimitAction.Fail } };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => RasterImage.Decode(s_file, options));

        Assert.AreEqual(0, decoder.Calls);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Decode_LargerThanTheHeader_IsRefused(bool asks)
    {
        DecodeOptions options = With(context =>
        {
            if (asks)
            {
                context.CheckSize(100, 100, 30_000);
                Assert.Fail("The size is over the limit.");
            }

            return new DecodedImage(100, 100, PixelFormat.Rgb24, new byte[30_000]);
        }) with
        { Limits = new ImageLimits(MaxPixels: 300) { Action = LimitAction.Fail } };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => RasterImage.Decode(s_file, options));
    }

    [TestMethod]
    [DataRow(typeof(InvalidDataException))]
    [DataRow(typeof(IndexOutOfRangeException))]
    [DataRow(typeof(OperationCanceledException))]
    public void Decode_ExceptionOfTheDecoder_IsDamagedData(Type type)
    {
        var sink = new CollectingDiagnosticsSink();
        var thrown = (Exception)Activator.CreateInstance(type, "from the decoder")!;

        ImageDecodeException error = Assert.ThrowsExactly<ImageDecodeException>(() => RasterImage.Decode(s_file, With(_ => throw thrown) with { Diagnostics = sink }));

        Assert.AreEqual("PS1402", error.Code.ToString());
        Assert.AreEqual(ImageFormat.JpegXl, error.Format);
        Assert.AreSame(thrown, error.InnerException);
        Assert.AreEqual("PS1402", sink.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void Decode_FeatureThatTheDecoderDoesNotKnow_IsNotSupported()
    {
        var sink = new CollectingDiagnosticsSink();

        ImageDecodeException error = Assert.ThrowsExactly<ImageDecodeException>(
            () => RasterImage.Decode(s_file, With(static _ => throw new NotSupportedException("No tiles.")) with { Diagnostics = sink }));

        Assert.AreEqual("PS1404", error.Code.ToString());
        Assert.Contains("No tiles.", error.Message);
        Assert.IsInstanceOfType<NotSupportedException>(error.InnerException);
        Assert.AreEqual("PS1404", sink.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void Decode_NoPicture_IsDamagedData()
    {
        ImageDecodeException error = Assert.ThrowsExactly<ImageDecodeException>(() => RasterImage.Decode(s_file, With(static _ => null!)));

        Assert.AreEqual("PS1402", error.Code.ToString());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Decode_Cancelled_Throws(bool decoderLooks)
    {
        using var source = new CancellationTokenSource();
        DecodeOptions options = With(context =>
        {
            source.Cancel();
            if (decoderLooks)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
            }

            return new DecodedImage(1, 1, PixelFormat.Gray8, new byte[1]);
        });

        Assert.Throws<OperationCanceledException>(() => RasterImage.Decode(s_file, options, source.Token));
    }

    [TestMethod]
    public void Create_SecondDecoderForAFormat_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new ImageDecoderSet(new TestPictureDecoder(), new TestPictureDecoder()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ImageDecoderSet([null!]));
    }

    [TestMethod]
    [DataRow(ImageFormat.Png)]
    [DataRow(ImageFormat.Avif)]
    [DataRow(ImageFormat.JpegXr)]
    [DataRow(ImageFormat.Svg)]
    [DataRow(ImageFormat.Emf)]
    [DataRow(ImageFormat.Unknown)]
    [DataRow((ImageFormat)999)]
    public void Create_FormatOfTheLibraryOrNoRasterFormat_IsRefused(ImageFormat format)
    {
        Assert.ThrowsExactly<ArgumentException>(() => new ImageDecoderSet(new TestPictureDecoder { Format = format }));
    }

    [TestMethod]
    public void Decode_FromSeveralThreads_GivesTheSamePixels()
    {
        var decoder = new TestPictureDecoder();
        DecodeOptions options = With(decoder);
        byte[][] files = [.. Enumerable.Range(0, 64).Select(static i => TestPictureDecoder.File((byte)i, 1, 2, 8 * (1 + (i % 8))))];

        Parallel.For(0, files.Length * 8, i =>
        {
            int at = i % files.Length;
            using var image = RasterImage.Decode(files[at], options);
            Assert.AreEqual(8 * (1 + (at % 8)), image.Width);
            Assert.AreEqual((byte)at, image.GetRowSpan(image.Height - 1)[0]);
        });

        Assert.AreEqual(files.Length * 8, decoder.Calls);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Materialize_ReadsThePictureWithTheDecoder(bool registered)
    {
        var sink = new CollectingDiagnosticsSink();
        var decoder = new TestPictureDecoder();
        using var store = new BlobStore();
        var materializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store, Diagnostics = sink, Decoders = registered ? new ImageDecoderSet(decoder) : ImageDecoderSet.Default });

        var image = ImageResource.CreateRaster(store.Add(s_file), Graphics.Images.ImageFormat.Other, new Size2I(16, 16));

        using MaterializedImage result = materializer.Materialize(image, new Size2I(16, 16));

        Assert.AreEqual(registered ? 1 : 0, decoder.Calls);
        Assert.AreEqual(!registered, sink.Diagnostics.Any(static item => item.Code.ToString() == "PS1404"));
    }

    [TestMethod]
    public void Interpret_PictureInSvg_IsReadWithTheDecoder()
    {
        var decoder = new TestPictureDecoder();
        byte[] svg = Encoding.UTF8.GetBytes(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"16\" height=\"16\"><image width=\"16\" height=\"16\" href=\"data:image/jxl;base64," + Convert.ToBase64String(s_file) + "\"/></svg>");
        using var blobs = new BlobStore();

        _ = SvgDocument.Load(svg, new SvgLoadOptions()).Interpret(new SvgInterpretOptions { Blobs = blobs, Decoders = new ImageDecoderSet(decoder) });

        Assert.AreEqual(1, decoder.Calls);
    }

    private static DecodeOptions With(TestPictureDecoder decoder)
    {
        return new DecodeOptions { Decoders = new ImageDecoderSet(decoder) };
    }

    private static DecodeOptions With(Func<ImageDecoderContext, DecodedImage> answer)
    {
        return With(new TestPictureDecoder { Answer = answer });
    }
}
