// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.InteropServices;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Avif;
using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Imaging.Tests.Codecs.WebP;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Avif;

/// <summary>AVIF files against the pixels of another reader (T14.11.01, FR-IMG-382).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-382")]
public sealed class AvifDecoderTests
{
    private static readonly DecodeOptions s_unchanged = new() { Color = ColorConversion.None, ApplyOrientation = true };

    public static IEnumerable<object[]> Files =>
    [
        ["Plain", 48, 40, PixelFormat.Rgb24, 2],
        ["Full", 48, 40, PixelFormat.Rgb24, 1],
        ["Limited", 48, 40, PixelFormat.Rgb24, 2],
        ["Exact", 32, 24, PixelFormat.Rgb24, 0],
        ["Gray", 48, 40, PixelFormat.Rgb24, 1],
        ["Alpha", 48, 40, PixelFormat.Rgba32, 1],
        ["Deep", 48, 40, PixelFormat.Rgb48, 1],
        ["DeepAlpha", 48, 40, PixelFormat.Rgba64, 2],
        ["Pq", 48, 40, PixelFormat.Rgb48, 1],
        ["Hlg", 48, 40, PixelFormat.Rgb48, 1],
        ["Grid", 256, 160, PixelFormat.Rgb24, 1],
        ["Turned", 40, 48, PixelFormat.Rgb24, 1],
        ["Cropped", 32, 24, PixelFormat.Rgb24, 1],
    ];

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void Decode_File_GivesThePixelsOfTheReference(string name, int width, int height, PixelFormat format, int tolerance)
    {
        using var image = RasterImage.Decode(Convert.FromBase64String(Fixture(name + "File")), s_unchanged);

        Assert.AreEqual(width, image.Width, name);
        Assert.AreEqual(height, image.Height, name);
        Assert.AreEqual(format, image.PixelFormat, name);
        AssertClose(WebPTestData.Inflate(Fixture(name + "Pixels")), image, tolerance, name);
    }

    [TestMethod]
    public void Decode_PremultipliedColors_AreDividedByTheOpacity()
    {
        using var image = RasterImage.Decode(Convert.FromBase64String(AvifFixtures.PremultipliedFile), s_unchanged);
        byte[] expected = WebPTestData.Inflate(AvifFixtures.PremultipliedPixels);

        // The division makes the rounding of the coded numbers larger, so only opaque and nearly opaque pixels are close.
        byte[] actual = WebPTestData.Rgba(image);
        for (int i = 0; i < expected.Length; i += 4)
        {
            Assert.AreEqual(expected[i + 3], actual[i + 3], 1);
            for (int j = i; expected[i + 3] > 127 && j < i + 3; j++)
            {
                Assert.AreEqual(expected[j], actual[j], 3, j.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-220")]
    [DataRow(false)]
    [DataRow(true)]
    public void Decode_HdrFile_IsToneMappedAsPng(bool hlg)
    {
        byte[] data = Convert.FromBase64String(hlg ? AvifFixtures.HlgFile : AvifFixtures.PqFile);
        using var plain = RasterImage.Decode(data, new DecodeOptions { Color = ColorConversion.None });

        using var mapped = RasterImage.Decode(data);

        // The PQ file states a brightest pixel of 1000 cd/m², which is the peak of HLG also.
        Assert.IsTrue(PngTransfer.TryGetPrimaries(9, out PngChromaticities primaries));
        var transform = new PngHdrTransform(hlg, PngTransfer.ToSrgbPrimaries(primaries), 0, 1000, clip: false, gray: false);
        ushort[] row = new ushort[plain.Width * 4];
        for (int y = 0; y < plain.Height; y++)
        {
            ReadOnlySpan<ushort> source = MemoryMarshal.Cast<byte, ushort>(plain.GetRowSpan(y));
            for (int x = 0; x < plain.Width; x++)
            {
                source.Slice(x * 3, 3).CopyTo(row.AsSpan(x * 4));
                row[(x * 4) + 3] = ushort.MaxValue;
            }

            transform.Apply(row);
            ReadOnlySpan<ushort> actual = MemoryMarshal.Cast<byte, ushort>(mapped.GetRowSpan(y));
            for (int i = 0; i < plain.Width * 3; i++)
            {
                Assert.AreEqual(row[(i / 3 * 4) + (i % 3)], actual[i]);
            }
        }
    }

    [TestMethod]
    public void Decode_TurnedFile_StatesTheOrientation()
    {
        using var image = RasterImage.Decode(Convert.FromBase64String(AvifFixtures.TurnedFile));

        Assert.AreEqual(48, image.Width);
        Assert.AreEqual(ExifOrientation.Transpose, image.Metadata.Orientation);
    }

    [TestMethod]
    public void Decode_Stream_GivesTheSamePixels()
    {
        byte[] data = Convert.FromBase64String(AvifFixtures.AlphaFile);
        using var stream = new MemoryStream(data);
        using var expected = RasterImage.Decode(data);

        using var image = RasterImage.Decode(stream);

        WebPTestData.AssertClose(WebPTestData.Rgba(expected), WebPTestData.Rgba(image), 0);
    }

    [TestMethod]
    public void Decode_EveryShorterFile_ThrowsOrGivesAnImage()
    {
        byte[] data = Convert.FromBase64String(AvifFixtures.AlphaFile);
        for (int length = 12; length < data.Length; length++)
        {
            TryDecode(data[..length]);
        }
    }

    // Some 2,000 pictures for each file.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(nameof(AvifFixtures.AlphaFile))]
    [DataRow(nameof(AvifFixtures.GridFile))]
    [DataRow(nameof(AvifFixtures.CroppedFile))]
    public void Decode_EveryDamagedByte_ThrowsOrGivesAnImage(string name)
    {
        byte[] data = Convert.FromBase64String(Fixture(name));

        // The boxes are at the start.
        for (int i = 4; i < Math.Min(data.Length, 700); i++)
        {
            foreach (byte value in (ReadOnlySpan<byte>)[0, 255, (byte)(data[i] ^ 1)])
            {
                byte[] damaged = (byte[])data.Clone();
                damaged[i] = value;
                TryDecode(damaged);
            }
        }
    }

    [TestMethod]
    public void Decode_CancelledRequest_Throws()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.Throws<OperationCanceledException>(() => RasterImage.Decode(Convert.FromBase64String(AvifFixtures.PlainFile), null, source.Token));
    }

    [TestMethod]
    public void CodecTable_DecodesAvif()
    {
        Assert.IsTrue(ImageCodecs.CanDecode(ImageFormat.Avif));
        Assert.IsFalse(ImageCodecs.CanEncode(ImageFormat.Avif));
    }

    // Test names would have the whole file if it were an argument.
    internal static string Fixture(string name)
    {
        return (string)typeof(AvifFixtures).GetField(name)!.GetRawConstantValue()!;
    }

    private static void TryDecode(byte[] data)
    {
        try
        {
            using var request = DecodeRequest.Create(null, default);
            new AvifDecoder().Decode(data, request).Dispose();
        }
        catch (PowerSharpException)
        {
            // Damaged data are refused.
        }
    }

    // The reference has 8 or 16 bits for each channel, the latter with the highest byte first, and one channel for gray.
    private static void AssertClose(byte[] expected, RasterImage image, int tolerance, string name)
    {
        bool deep = image.PixelFormat is PixelFormat.Rgb48 or PixelFormat.Rgba64;
        int bytes = deep ? 2 : 1;
        int channels = image.PixelFormat is PixelFormat.Rgb24 or PixelFormat.Rgb48 ? 3 : 4;
        int pixels = image.Width * image.Height;
        int given = expected.Length / pixels / bytes;
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(y);
            for (int i = 0; i < image.Width * channels; i++)
            {
                int at = (((y * image.Width) + (i / channels)) * given) + (given == 1 ? 0 : i % channels);
                int want = deep ? (expected[at * 2] << 8) | expected[(at * 2) + 1] : expected[at];
                int have = deep ? BitConverter.ToUInt16(row[(i * 2)..]) : row[i];
                Assert.IsLessThanOrEqualTo(tolerance * (deep ? 257 : 1), Math.Abs(want - have), $"{name} row {y}, number {i}: {have} instead of {want}");
            }
        }
    }
}
