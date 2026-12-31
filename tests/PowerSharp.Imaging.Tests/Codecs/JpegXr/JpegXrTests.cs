// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using InternalColor = PowerSharp.Imaging.Tests.Codecs.JpegXr.JpegXrTestEncoder.InternalColor;

namespace PowerSharp.Imaging.Tests.Codecs.JpegXr;

/// <summary>
/// The JPEG XR decoder against files that <see cref="JpegXrTestEncoder"/> makes from ITU-T T.832 (T14.11.04, FR-IMG-384). The encoder is lossless, so every
/// pixel has to come back. The conformance files of ITU-T T.834 are in <see cref="JpegXrSuiteTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-384")]
public sealed class JpegXrTests
{
    private const byte Gray8 = 0x08;
    private const byte Bgr24 = 0x0C;
    private const byte Rgb24 = 0x0D;
    private const byte Bgra32 = 0x0F;
    private const byte Pbgra32 = 0x10;

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(1, false)]
    [DataRow(2, false)]
    [DataRow(0, true)]
    [DataRow(1, true)]
    [DataRow(2, true)]
    public void Rgb_ComesBackThroughEveryOverlapAndOrder(int overlap, bool frequency)
    {
        byte[] pixels = Picture(83, 61);
        byte[] file = Rgb(pixels, 83, 61, overlap, frequency).ToFile(Rgb24);

        AssertPixels(pixels, 83, 61, PixelFormat.Rgb24, file);
    }

    [TestMethod]
    [DataRow(false, 1, false)]
    [DataRow(false, 2, true)]
    [DataRow(true, 1, true)]
    [DataRow(true, 2, false)]
    public void Tiles_SoftAndHard_ComeBack(bool hard, int overlap, bool frequency)
    {
        // 6 by 5 macroblocks in 3 by 2 tiles.
        byte[] pixels = Picture(96, 80);
        JpegXrTestEncoder encoder = Rgb(pixels, 96, 80, overlap, frequency, hard, tiles: true);

        AssertPixels(pixels, 96, 80, PixelFormat.Rgb24, encoder.ToFile(Rgb24));
    }

    [TestMethod]
    public void NoiseAndPlainAreas_ComeBack()
    {
        // The noise needs the longest codes and all tables, the plain areas the empty patterns; more than 16 macroblocks in a row reset the scan totals.
        const int Width = 400;
        const int Height = 96;
        byte[] pixels = new byte[Width * Height * 3];
        Random random = TestRandom.Create();
        for (int i = 0; i < pixels.Length; i++)
        {
            int column = i / 3 % Width;
            pixels[i] = (byte)(column < 130 ? random.Next(256) : column < 260 ? 90 : random.Next(3) * 127);
        }

        AssertPixels(pixels, Width, Height, PixelFormat.Rgb24, Rgb(pixels, Width, Height, 1, frequency: false).ToFile(Rgb24));
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(16, 16)]
    [DataRow(17, 1)]
    [DataRow(1, 33)]
    public void SmallPictures_ComeBack(int width, int height)
    {
        byte[] pixels = Picture(width, height);
        for (int overlap = 0; overlap < 3; overlap++)
        {
            AssertPixels(pixels, width, height, PixelFormat.Rgb24, Rgb(pixels, width, height, overlap, frequency: false).ToFile(Rgb24));
        }
    }

    [TestMethod]
    public void Gray_ComesBack()
    {
        byte[] pixels = [.. Picture(50, 40).Where(static (_, i) => i % 3 == 1)];
        var encoder = new JpegXrTestEncoder { Color = InternalColor.Luma, OutputColor = 0, Width = 50, Height = 40, Overlap = 2, Planes = [Plane(pixels, 50, 40, 1, 0, -128)] };

        AssertPixels(pixels, 50, 40, PixelFormat.Gray8, encoder.ToFile(Gray8));
    }

    [TestMethod]
    public void Gray16_KeepsAllBits()
    {
        ushort[] values = [.. Enumerable.Range(0, 48 * 32).Select(static i => (ushort)(i * 41 % 65536))];
        int[] plane = new int[48 * 32];
        for (int i = 0; i < plane.Length; i++)
        {
            plane[i] = values[i] - 32768;
        }

        var encoder = new JpegXrTestEncoder { Color = InternalColor.Luma, OutputColor = 0, OutputDepth = 2, Width = 48, Height = 32, Overlap = 1, DepthBytes = [0], Planes = [plane] };
        using var image = RasterImage.Decode(encoder.ToFile(0x0B));

        Assert.AreEqual(PixelFormat.Gray16, image.PixelFormat);
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 48; x++)
            {
                Assert.AreEqual(values[(y * 48) + x], BitConverter.ToUInt16(image.GetRowSpan(y)[(x * 2)..]), $"{x}, {y}");
            }
        }
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(2, 2)]
    [DataRow(1, 0)]
    [DataRow(2, 1)]
    public void SubsampledChroma_OfOneColour_ComesBack(int color, int overlap)
    {
        // The chroma planes are flat and the luma is not, so the enlargement of the chroma cannot change a value.
        const int Width = 70;
        const int Height = 52;
        int columns = (Width + 15) / 16 * 16;
        int rows = (Height + 15) / 16 * 16;
        int[] luma = [.. Enumerable.Range(0, columns * rows).Select(i => (i % columns) + (i / columns) - 80)];
        int chroma = columns / 2 * (color == 1 ? rows / 2 : rows);
        int[] u = [.. Enumerable.Repeat(-20, chroma)];
        int[] v = [.. Enumerable.Repeat(12, chroma)];
        var encoder = new JpegXrTestEncoder { Color = (InternalColor)color, OutputColor = 7, Width = Width, Height = Height, Overlap = overlap, Planes = [luma, u, v] };
        using var image = RasterImage.Decode(encoder.ToFile(Rgb24));

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                (int r, int g, int b) = Rgb(luma[(y * columns) + x], -20, 12);
                CollectionAssert.AreEqual(
                    new[] { (byte)Math.Clamp(r + 128, 0, 255), (byte)Math.Clamp(g + 128, 0, 255), (byte)Math.Clamp(b + 128, 0, 255) },
                    image.GetRowSpan(y).Slice(x * 3, 3).ToArray(),
                    $"{x}, {y}");
            }
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void SubsampledChroma_WithDetail_DecodesInEveryOrderToTheSame(int color)
    {
        const int Width = 96;
        const int Height = 64;
        Random random = TestRandom.Create();
        int[] luma = [.. Enumerable.Range(0, Width * Height).Select(_ => random.Next(-90, 90))];
        int[][] chroma = [.. Enumerable.Range(0, 2).Select(_ => Enumerable.Range(0, Width / 2 * (color == 1 ? Height / 2 : Height)).Select(_ => random.Next(-40, 40)).ToArray())];
        byte[]? first = null;
        for (int overlap = 0; overlap < 3; overlap++)
        {
            foreach (bool frequency in (bool[])[false, true])
            {
                var encoder = new JpegXrTestEncoder { Color = (InternalColor)color, OutputColor = 7, Width = Width, Height = Height, Overlap = overlap, Frequency = frequency, Planes = [luma, .. chroma] };
                byte[] pixels = Decode(encoder.ToFile(Rgb24));
                first ??= pixels;
                CollectionAssert.AreEqual(first, pixels, $"overlap {overlap}, frequency {frequency}");
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Alpha_AsAPlaneAndAsAnImage_ComesBack(bool separate)
    {
        byte[] pixels = Picture(40, 40);
        byte[] alpha = [.. Enumerable.Range(0, 40 * 40).Select(static i => (byte)(i % 256))];
        int[] plane = Plane(alpha, 40, 40, 1, 0, -128);
        byte[] file = separate
            ? Rgb(pixels, 40, 40, 1, false).ToFile(Bgra32, new JpegXrTestEncoder { Color = InternalColor.Luma, OutputColor = 0, Width = 40, Height = 40, Overlap = 1, Planes = [plane] })
            : Rgb(pixels, 40, 40, 1, false, alpha: plane).ToFile(Bgra32);
        byte[] expected = [.. Enumerable.Range(0, 40 * 40).SelectMany(i => (byte[])[.. pixels.AsSpan(i * 3, 3), alpha[i]])];

        AssertPixels(expected, 40, 40, PixelFormat.Rgba32, file);
    }

    [TestMethod]
    public void PremultipliedAlpha_IsDividedOut()
    {
        byte[] pixels = [.. Enumerable.Repeat((byte)60, 16 * 16 * 3)];
        int[] alpha = [.. Enumerable.Repeat(120 - 128, 16 * 16)];
        using var image = RasterImage.Decode(Rgb(pixels, 16, 16, 0, false, alpha: alpha, flags: 2).ToFile(Pbgra32));

        CollectionAssert.AreEqual(new byte[] { 128, 128, 128, 120 }, image.GetRowSpan(3)[..4].ToArray());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void PackedFormats_HaveRedInItsPlace(bool notSwapped)
    {
        // A picture of R 31, G 10, B 3 in 5 bits each; without the flag the coded values have blue in the place of red.
        (int first, int third) = notSwapped ? (31, 3) : (3, 31);
        int v = third - first;
        int t = first - 10 + ((v + 1) >> 1);
        int y = 10 + (t >> 1) - 16;
        int[][] planes = [.. ((int[])[y, -t, v]).Select(static value => Enumerable.Repeat(value, 256).ToArray())];
        var encoder = new JpegXrTestEncoder { Color = InternalColor.Yuv444, OutputColor = 7, OutputDepth = 8, Width = 16, Height = 16, Planes = planes, Flags = notSwapped ? 4 : 0 };
        using var image = RasterImage.Decode(encoder.ToFile(0x09));

        CollectionAssert.AreEqual(new byte[] { 255, 82, 24 }, image.GetRowSpan(0)[..3].ToArray());
    }

    [TestMethod]
    public void MissingBandsAndTrimmedBits_GiveACoarsePicture()
    {
        byte[] pixels = Picture(64, 64);

        // Without overlap the lowest coefficient of a block is its mean: 16 pixels wide with the DC band only, 4 pixels wide with the lowpass band too.
        Assert.IsLessThan(2.0, Difference(3, 0, Means(pixels, 64, 16)));
        Assert.IsLessThan(2.0, Difference(2, 0, Means(pixels, 64, 4)));

        double withoutFlexbits = Difference(1, 0, pixels);
        double trimmed = Difference(0, 1, pixels);
        Assert.IsGreaterThan(0.0, trimmed);
        Assert.IsGreaterThan(trimmed, withoutFlexbits);
        Assert.IsGreaterThan(withoutFlexbits, Difference(2, 0, pixels));

        double Difference(int bands, int trim, byte[] expected)
        {
            byte[] decoded = Decode(Rgb(pixels, 64, 64, 0, frequency: true, bands: bands, trim: trim).ToFile(Rgb24));
            return decoded.Zip(expected, static (a, b) => Math.Abs(a - b)).Average();
        }
    }

    [TestMethod]
    public void DirectoryEntries_BecomeMetadata()
    {
        byte[] pixels = Picture(32, 16);
        byte[] resolution = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(resolution, 144);
        byte[] file = Rgb(pixels, 32, 16, 0, false).ToFile(Bgr24, null, (0xBC02, 4, 1, [4, 0, 0, 0]), (0xBC82, 11, 1, resolution), (0xBC83, 11, 1, resolution));
        using var image = RasterImage.Decode(file);
        using var turned = RasterImage.Decode(file, new DecodeOptions { ApplyOrientation = true });

        Assert.AreEqual(144, image.DpiX);
        Assert.AreEqual(144, image.DpiY);
        Assert.AreEqual(ExifOrientation.Rotate90, image.Metadata.Orientation);
        Assert.AreEqual((16, 32), (turned.Width, turned.Height));
    }

    [TestMethod]
    public void LargePicture_IsHalvedForASmallTarget()
    {
        byte[] pixels = Picture(256, 128);
        using var image = RasterImage.Decode(Rgb(pixels, 256, 128, 1, false).ToFile(Rgb24), new DecodeOptions { Limits = new ImageLimits(MaxPixels: 256 * 128 / 4) });

        Assert.AreEqual((128, 64), (image.Width, image.Height));
    }

    [TestMethod]
    public void HeaderOfAHugePicture_IsRefusedBeforeMemoryIsTaken()
    {
        byte[] coded = Rgb(Picture(16, 16), 16, 16, 0, false).ToFile(Rgb24);
        int at = coded.AsSpan().IndexOf("WMPHOTO"u8);

        // The largest width and height of the short header, in the header of the image only.
        coded.AsSpan(at + 12, 4).Fill(0xFF);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var sink = new CollectingDiagnosticsSink();
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => RasterImage.Decode(coded, new DecodeOptions { Limits = new ImageLimits(MaxPixels: 1_000_000) { Action = LimitAction.Fail }, Diagnostics = sink }));
        Assert.IsLessThan(8_000_000, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    public void TruncatedFile_GivesTheRowsBeforeTheEndOrAnError()
    {
        byte[] pixels = Picture(64, 128);
        byte[] file = Rgb(pixels, 64, 128, 0, false).ToFile(Rgb24);
        int partial = 0;
        for (int length = 0; length < file.Length; length += 97)
        {
            var sink = new CollectingDiagnosticsSink();
            try
            {
                using var image = RasterImage.Decode(file.AsSpan(0, length), new DecodeOptions { Diagnostics = sink });
                Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.ToString() == "PS1402"), $"{length} bytes");
                partial++;
            }
            catch (ImageDecodeException)
            {
                // The header or the first row is incomplete.
            }
        }

        Assert.IsGreaterThan(5, partial);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ChangedBytes_NeverEscapeAsAnotherException()
    {
        byte[] file = Rgb(Picture(48, 48), 48, 48, 2, frequency: true, tiles: false).ToFile(Rgb24);
        Random random = TestRandom.Create();
        for (int i = 0; i < 1500; i++)
        {
            byte[] changed = [.. file];
            for (int k = random.Next(1, 4); k > 0; k--)
            {
                changed[random.Next(random.Next(2) == 0 ? Math.Min(300, changed.Length) : changed.Length)] = (byte)random.Next(256);
            }

            try
            {
                using var image = RasterImage.Decode(changed, new DecodeOptions { Limits = new ImageLimits(MaxPixels: 1_000_000) });
            }
            catch (ImageDecodeException)
            {
                // Expected for damage that leaves no picture.
            }
        }
    }

    [TestMethod]
    public void Codec_IsListedAsDecoderOnly()
    {
        Assert.IsTrue(ImageCodecs.CanDecode(ImageFormat.JpegXr));
        Assert.IsFalse(ImageCodecs.CanEncode(ImageFormat.JpegXr));
    }

    private static JpegXrTestEncoder Rgb(
        byte[] pixels,
        int width,
        int height,
        int overlap,
        bool frequency,
        bool hard = false,
        bool tiles = false,
        int[]? alpha = null,
        int flags = 0,
        int bands = 0,
        int trim = 0)
    {
        // Table 182 undone: V = B - R, U = -T, Y = G + floor(T / 2) with T = R - G + ceil(V / 2).
        int[][] planes = [.. Enumerable.Range(0, 3).Select(i => Plane(pixels, width, height, 3, i, 0))];
        for (int i = 0; i < planes[0].Length; i++)
        {
            (int r, int g, int b) = (planes[0][i], planes[1][i], planes[2][i]);
            int v = b - r;
            int t = r - g + ((v + 1) >> 1);
            (planes[0][i], planes[1][i], planes[2][i]) = (g + (t >> 1) - 128, -t, v);
        }

        return new JpegXrTestEncoder
        {
            Color = InternalColor.Yuv444,
            OutputColor = 7,
            Width = width,
            Height = height,
            Overlap = overlap,
            Frequency = frequency,
            HardTiles = hard,
            TileWidths = tiles ? [2, 1, 3] : [],
            TileHeights = tiles ? [3, 2] : [],
            Planes = planes,
            Alpha = alpha,
            Flags = flags,
            Bands = bands,
            Trim = trim,
        };
    }

    private static (int R, int G, int B) Rgb(int y, int u, int v)
    {
        int t = -u;
        int g = y - (t >> 1);
        int r = t + g - ((v + 1) >> 1);
        return (r, g, v + r);
    }

    // One component in whole macroblocks, the last row and column repeated.
    private static int[] Plane(byte[] pixels, int width, int height, int channels, int channel, int offset)
    {
        int columns = (width + 15) / 16 * 16;
        int rows = (height + 15) / 16 * 16;
        int[] plane = new int[columns * rows];
        for (int i = 0; i < plane.Length; i++)
        {
            int at = (Math.Min(i / columns, height - 1) * width) + Math.Min(i % columns, width - 1);
            plane[i] = pixels[(at * channels) + channel] + offset;
        }

        return plane;
    }

    // Slopes, an edge and a texture.
    private static byte[] Picture(int width, int height)
    {
        byte[] pixels = new byte[width * height * 3];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = ((y * width) + x) * 3;
                bool inside = ((x - 30) * (x - 30)) + ((y - 25) * (y - 25)) < 300;
                pixels[at] = (byte)(inside ? 230 : x * 2);
                pixels[at + 1] = (byte)(inside ? 40 : (y * 3) + (x * y % 7));
                pixels[at + 2] = (byte)((x + y) % 11 * 20);
            }
        }

        return pixels;
    }

    private static byte[] Decode(byte[] file)
    {
        var sink = new CollectingDiagnosticsSink();
        using var image = RasterImage.Decode(file, new DecodeOptions { Diagnostics = sink });
        Assert.IsEmpty(sink.Diagnostics, new StringBuilder().AppendJoin(", ", sink.Diagnostics.Select(static d => d.Code)).ToString());
        return Pixels(image);
    }

    private static byte[] Pixels(RasterImage image)
    {
        int bytes = image.Width * (image.PixelFormat switch { PixelFormat.Gray8 => 1, PixelFormat.Rgb24 => 3, PixelFormat.Rgba32 => 4, _ => throw new NotSupportedException() });
        return [.. Enumerable.Range(0, image.Height).SelectMany(y => image.GetRowSpan(y)[..bytes].ToArray())];
    }

    private static void AssertPixels(byte[] expected, int width, int height, PixelFormat format, byte[] file)
    {
        var sink = new CollectingDiagnosticsSink();
        using var image = RasterImage.Decode(file, new DecodeOptions { Diagnostics = sink });
        Assert.AreEqual((width, height, format), (image.Width, image.Height, image.PixelFormat));
        Assert.AreEqual(string.Empty, string.Join(", ", sink.Diagnostics.Select(static d => d.Code)));
        byte[] actual = Pixels(image);
        int wrong = expected.Zip(actual).TakeWhile(static pair => pair.First == pair.Second).Count();
        Assert.AreEqual(expected.Length, wrong, $"The first wrong byte is {wrong} of {expected.Length}.");
    }

    private static byte[] Means(byte[] pixels, int width, int size)
    {
        byte[] means = new byte[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            int left = i / 3 % width / size * size;
            int top = i / 3 / width / size * size;
            int sum = 0;
            for (int k = 0; k < size * size; k++)
            {
                sum += pixels[((((top + (k / size)) * width) + left + (k % size)) * 3) + (i % 3)];
            }

            means[i] = (byte)(sum / (size * size));
        }

        return means;
    }
}
