// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>The short way of the PNG encoder for images of 8 bits per sample gives the bytes of the general one (FR-IMG-230, NFR-IMG-004).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PngBytePackingTests
{
    private static readonly PixelFormat[] s_formats =
    [
        PixelFormat.Gray8, PixelFormat.GrayAlpha16, PixelFormat.Rgb24, PixelFormat.Rgba32, PixelFormat.Rgba32Premultiplied, PixelFormat.Bgra32Premultiplied,
    ];

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void PackBytes_GivesTheBytesOfPackRow()
    {
        var random = new Random(5);
        int packed = 0;
        foreach (PixelFormat format in s_formats)
        {
            foreach (int levels in new[] { 2, 3, 6, 256 })
            {
                foreach (int width in new[] { 1, 7, 8, 9, 31, 64, 70 })
                {
                    using RasterImage image = Create(format, width, levels, random);
                    foreach (PngColorMode mode in Enum.GetValues<PngColorMode>())
                    {
                        var plan = PngEncodingPlan.Create(image, new PngEncoderOptions(ColorMode: mode), PngProfileKind.None, CancellationToken.None);
                        if (!plan.PacksBytes)
                        {
                            continue;
                        }

                        packed++;
                        for (int y = 0; y < image.Height; y++)
                        {
                            ushort[] samples = new ushort[width * 4];
                            PngPixels.ReadRow(image, y, samples);
                            byte[] expected = new byte[plan.GetRowBytes(width)];
                            plan.PackRow(samples, width, expected);
                            byte[] actual = new byte[expected.Length];
                            Array.Fill(actual, (byte)0xA5);
                            plan.PackBytes(PngPixels.ReadBytes(image, y, new byte[width * 4]), actual);
                            CollectionAssert.AreEqual(expected, actual, $"{format}, {levels} levels, width {width}, {mode}, type {plan.ColorType}, depth {plan.BitDepth}");
                        }
                    }
                }
            }
        }

        Assert.IsGreaterThan(300, packed);
    }

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void ColorTable_NumbersColorsInOrder_AlsoWhenAllOfThemShareASlot()
    {
        // The slot is the upper bits of a product with an odd factor, so the multiples of its inverse have neighbouring products.
        uint inverse = 1;
        for (int i = 0; i < 5; i++)
        {
            inverse *= 2 - (0x9E37_79B1u * inverse);
        }

        var table = new PngColorTable();
        for (int i = 0; i < PngColorTable.MaxColors; i++)
        {
            uint color = unchecked((0xFFFF_FFFFu - (uint)i) * inverse);
            Assert.AreEqual(-1, table.IndexOf(color));
            Assert.AreEqual(i, table.Add(color));
            Assert.AreEqual(i, table.Add(color));
            Assert.AreEqual(i, table.IndexOf(color));
        }

        Assert.AreEqual(PngColorTable.MaxColors, table.Add(0));
        Assert.AreEqual(-1, table.IndexOf(0));
    }

    // Runs of equal pixels of a few values; every fourth row is opaque.
    private static RasterImage Create(PixelFormat format, int width, int levels, Random random)
    {
        var image = RasterImage.Create(width, 12, format);
        int bytes = format.GetBytesPerPixel();
        bool premultiplied = format is PixelFormat.Rgba32Premultiplied or PixelFormat.Bgra32Premultiplied;
        byte[] pixel = new byte[bytes];
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                if (x == 0 || random.Next(6) == 0)
                {
                    for (int i = 0; i < bytes; i++)
                    {
                        pixel[i] = (byte)(random.Next(levels) * 255 / (levels - 1));
                    }

                    if (bytes is 2 or 4)
                    {
                        pixel[^1] = y % 4 == 0 ? (byte)255 : pixel[^1];
                        for (int i = 0; premultiplied && i < 3; i++)
                        {
                            pixel[i] = Math.Min(pixel[i], pixel[3]);
                        }
                    }
                }

                pixel.CopyTo(row[(x * bytes)..]);
            }
        }

        return image;
    }
}
