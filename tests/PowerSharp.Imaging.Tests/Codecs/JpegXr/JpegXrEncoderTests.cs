// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Imaging.Codecs.JpegXr;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.JpegXr;

/// <summary>The lossless encoder for the originals of image layers: what the decoder reads back, and the codestream against the encoder of the tests.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-170")]
public sealed class JpegXrEncoderTests
{
    [TestMethod]
    [DataRow(1, 1, "noise")]
    [DataRow(16, 16, "flat")]
    [DataRow(17, 33, "slope")]
    [DataRow(300, 70, "noise")]
    [DataRow(600, 40, "slope")]
    [DataRow(257, 130, "mixed")]
    [DataRow(48, 48, "extremes")]
    public void Pixels_ComeBackUnchanged(int width, int height, string kind)
    {
        foreach (PixelFormat format in (PixelFormat[])[PixelFormat.Rgb24, PixelFormat.Rgba32, PixelFormat.Gray8])
        {
            using RasterImage image = Picture(width, height, format, kind);
            using var read = RasterImage.Decode(Encode(image), new DecodeOptions { PreferredFormat = format });

            Assert.AreEqual((width, height, 120.0, 96.0), (read.Width, read.Height, read.DpiX, read.DpiY));
            int bytes = width * format.GetBytesPerPixel();
            for (int y = 0; y < height; y++)
            {
                Assert.IsTrue(image.GetRowSpan(y)[..bytes].SequenceEqual(read.GetRowSpan(y)[..bytes]), $"{format}, row {y}");
            }
        }
    }

    [TestMethod]
    [DataRow(40, 40, "mixed")]
    [DataRow(300, 70, "noise")]
    [DataRow(600, 40, "slope")]
    public void TheCodestream_IsThatOfTheEncoderOfTheTests(int width, int height, string kind)
    {
        using RasterImage image = Picture(width, height, PixelFormat.Rgba32, kind);
        byte[] file = Encode(image);
        int columns = (width + 15) / 16 * 16;
        int rows = (height + 15) / 16 * 16;
        int[][] planes = [new int[columns * rows], new int[columns * rows], new int[columns * rows]];
        int[] alpha = new int[columns * rows];
        for (int i = 0; i < alpha.Length; i++)
        {
            Span<byte> pixel = image.GetRowSpan(Math.Min(i / columns, height - 1)).Slice(Math.Min(i % columns, width - 1) * 4, 4);
            int v = pixel[2] - pixel[0];
            int t = pixel[0] - pixel[1] + ((v + 1) >> 1);
            (planes[0][i], planes[1][i], planes[2][i], alpha[i]) = (pixel[1] + (t >> 1) - 128, -t, v, pixel[3] - 128);
        }

        var color = new JpegXrTestEncoder { Color = JpegXrTestEncoder.InternalColor.Yuv444, OutputColor = 7, Width = width, Height = height, ShortHeader = false, Planes = planes };
        var gray = new JpegXrTestEncoder { Color = JpegXrTestEncoder.InternalColor.Luma, Width = width, Height = height, ShortHeader = false, Planes = [alpha] };
        CollectionAssert.AreEqual(color.Encode(), Part(file, 0xBCC0));
        CollectionAssert.AreEqual(gray.Encode(), Part(file, 0xBCC2));
    }

    [TestMethod]
    public void SixteenBitsAChannel_BecomeEight()
    {
        using var image = RasterImage.Create(20, 5, PixelFormat.Rgb48);
        for (int y = 0; y < 5; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int i = 0; i < 20 * 6; i++)
            {
                row[i] = (byte)((i / 2 * 2) + y);
            }
        }

        using var read = RasterImage.Decode(Encode(image));
        Assert.AreEqual(PixelFormat.Rgb24, read.PixelFormat);
        Assert.AreEqual((byte)(38 + 3), read.GetRowSpan(3)[19]);
    }

    [TestMethod]
    public void AnRgbProfile_StaysWithTheImage()
    {
        using RasterImage image = Picture(20, 20, PixelFormat.Rgb24, "slope");
        image.SetProfile(IccProfile.Srgb);

        CollectionAssert.AreEqual(IccProfile.Srgb.Data.ToArray(), Part(Encode(image), 0x8773));
    }

    private static byte[] Encode(RasterImage image)
    {
        using var output = new MemoryStream();
        JpegXrEncoder.Encode(image, output, CancellationToken.None);
        return output.ToArray();
    }

    // The bytes that an entry of the directory leads to; the length of an image is in the entry after it.
    private static byte[] Part(byte[] file, int tag)
    {
        for (int at = 10; ; at += 12)
        {
            if (BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(at)) == tag)
            {
                int offset = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at + 8));
                int length = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(tag == 0x8773 ? at + 4 : at + 20));
                return file.AsSpan(offset, length).ToArray();
            }
        }
    }

    private static RasterImage Picture(int width, int height, PixelFormat format, string kind)
    {
        var image = RasterImage.Create(width, height, format, 120, 96, null);
        int channels = format.GetBytesPerPixel();
        uint seed = 7;
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int i = 0; i < width * channels; i++)
            {
                seed = (seed * 1_664_525) + 1_013_904_223;
                int x = i / channels;
                byte noise = (byte)(seed >> 24);
                row[i] = kind switch
                {
                    "noise" => noise,
                    "flat" => (byte)(40 * (i % channels)),
                    "slope" => (byte)((x / 3) + y + (i % channels * 20)),
                    "extremes" => (byte)(noise > 127 ? 255 : 0),
                    _ => (x / 40 % 2) == 0 ? (byte)(x + (y * 2)) : noise,
                };
            }
        }

        return image;
    }
}
