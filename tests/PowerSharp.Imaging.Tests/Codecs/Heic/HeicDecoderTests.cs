// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

extern alias heic;
using System.Runtime.InteropServices;
using heic::PowerSharp.Imaging.Heic;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Imaging.Tests.Codecs.WebP;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Heic;

/// <summary>HEIC files against the pixels of another reader (T14.11.03, FR-IMG-382).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-382")]
public sealed class HeicDecoderTests
{
    private static readonly ImageDecoderSet s_set = new(new HeicImageDecoder());
    private static readonly DecodeOptions s_decoders = new() { Decoders = s_set };
    private static readonly DecodeOptions s_unchanged = new() { Color = ColorConversion.None, ApplyOrientation = false, Decoders = s_set };

    public static IEnumerable<object[]> Files =>
    [
        ["Plain", 48, 40, PixelFormat.Rgb24, 1],
        ["Alpha", 48, 40, PixelFormat.Rgba32, 1],
        ["Deep", 48, 40, PixelFormat.Rgb48, 1],
        ["Turned", 48, 40, PixelFormat.Rgb24, 1],
        ["Gray", 72, 64, PixelFormat.Rgb24, 1],
        ["Full", 72, 64, PixelFormat.Rgb24, 2],
        ["Half", 72, 64, PixelFormat.Rgb24, 2],
        ["Cropped", 32, 24, PixelFormat.Rgb24, 2],
        ["Pq", 72, 64, PixelFormat.Rgb48, 2],
        ["Hlg", 72, 64, PixelFormat.Rgb48, 1],
        ["Grid", 120, 100, PixelFormat.Rgb24, 1],
        ["Location0", 64, 64, PixelFormat.Rgb24, 1],
        ["Location1", 64, 64, PixelFormat.Rgb24, 1],
        ["Location2", 64, 64, PixelFormat.Rgb24, 1],
        ["Location3", 64, 64, PixelFormat.Rgb24, 1],
        ["Location4", 64, 64, PixelFormat.Rgb24, 1],
        ["Location5", 64, 64, PixelFormat.Rgb24, 1],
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
    [Requirement("FR-IMG-220")]
    [DataRow(false)]
    [DataRow(true)]
    public void Decode_HdrFile_IsToneMappedAsPng(bool hlg)
    {
        byte[] data = Convert.FromBase64String(hlg ? HeicFixtures.HlgFile : HeicFixtures.PqFile);
        using var plain = RasterImage.Decode(data, new DecodeOptions { Color = ColorConversion.None, Decoders = s_set });

        using var mapped = RasterImage.Decode(data, s_decoders);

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
        using var image = RasterImage.Decode(Convert.FromBase64String(HeicFixtures.TurnedFile), s_decoders);

        Assert.AreEqual(48, image.Width);
        Assert.AreEqual(ExifOrientation.Transpose, image.Metadata.Orientation);
    }

    [TestMethod]
    public void Decode_Stream_GivesTheSamePixels()
    {
        byte[] data = Convert.FromBase64String(HeicFixtures.AlphaFile);
        using var stream = new MemoryStream(data);
        using var expected = RasterImage.Decode(data, s_decoders);

        using var image = RasterImage.Decode(stream, s_decoders);

        WebPTestData.AssertClose(WebPTestData.Rgba(expected), WebPTestData.Rgba(image), 0);
    }

    [TestMethod]
    public void Decode_EveryShorterFile_ThrowsOrGivesAnImage()
    {
        byte[] data = Convert.FromBase64String(HeicFixtures.AlphaFile);
        for (int length = 12; length < data.Length; length++)
        {
            TryDecode(data[..length]);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(nameof(HeicFixtures.AlphaFile))]
    [DataRow(nameof(HeicFixtures.GridFile))]
    [DataRow(nameof(HeicFixtures.CroppedFile))]
    public void Decode_EveryDamagedByte_ThrowsOrGivesAnImage(string name)
    {
        byte[] data = Convert.FromBase64String(Fixture(name));

        // The boxes are at the start.
        for (int i = 4; i < Math.Min(data.Length, 1200); i++)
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
    public void Decode_PictureOverTheLimit_Throws()
    {
        byte[] data = Convert.FromBase64String(HeicFixtures.GridFile);
        var options = new DecodeOptions { Limits = new ImageLimits(MaxPixels: 100 * 100) { Action = LimitAction.Fail }, Decoders = s_set };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => RasterImage.Decode(data, options));
    }

    [TestMethod]
    public void Decode_CancelledRequest_Throws()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.Throws<OperationCanceledException>(() => RasterImage.Decode(Convert.FromBase64String(HeicFixtures.PlainFile), s_decoders, source.Token));
    }

    [TestMethod]
    [Requirement("FR-IMG-386")]
    public void CodecTable_DecodesHeicWithThePlugInOnly()
    {
        Assert.IsTrue(s_set.CanDecode(ImageFormat.Heic));
        Assert.IsFalse(ImageCodecs.CanDecode(ImageFormat.Heic));
        Assert.IsFalse(ImageCodecs.CanEncode(ImageFormat.Heic));
    }

    // Test names would have the whole file if it were an argument.
    private static string Fixture(string name)
    {
        return (string)typeof(HeicFixtures).GetField(name)!.GetRawConstantValue()!;
    }

    private static void TryDecode(byte[] data)
    {
        try
        {
            RasterImage.Decode(data, s_decoders).Dispose();
        }
        catch (PowerSharpException)
        {
            // Damaged data are refused.
        }
    }

    // The reference has four channels of 8 or 16 bits, the latter with the highest byte first, and its colors are multiplied by the opacity.
    private static void AssertClose(byte[] expected, RasterImage image, int tolerance, string name)
    {
        bool deep = image.PixelFormat is PixelFormat.Rgb48 or PixelFormat.Rgba64;
        bool alpha = image.PixelFormat is PixelFormat.Rgba32 or PixelFormat.Rgba64;
        int channels = alpha ? 4 : 3;
        int peak = deep ? ushort.MaxValue : byte.MaxValue;
        int most = 0;
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(y);
            for (int i = 0; i < image.Width * channels; i++)
            {
                int at = (((y * image.Width) + (i / channels)) * 4) + (i % channels);
                int want = deep ? (expected[at * 2] << 8) | expected[(at * 2) + 1] : expected[at];
                int have = Sample(row, i, deep);
                if (alpha && i % 4 != 3)
                {
                    have = (int)Math.Round((double)have * Sample(row, i | 3, deep) / peak);
                }

                most = Math.Max(most, Math.Abs(want - have));
            }
        }

        Assert.IsLessThanOrEqualTo(tolerance * (deep ? 257 : 1), most, name);
    }

    private static int Sample(ReadOnlySpan<byte> row, int index, bool deep)
    {
        return deep ? BitConverter.ToUInt16(row[(index * 2)..]) : row[index];
    }
}
