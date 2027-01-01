// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>The kernels of the JPEG encoder give the values of the scalar forms (FR-IMG-270, NFR-IMG-003, NFR-IMG-010).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class JpegEncodeSimdTests
{
    private static readonly PixelFormat[] s_formats =
    [
        PixelFormat.Gray8, PixelFormat.GrayAlpha16, PixelFormat.Rgb24, PixelFormat.Rgba32, PixelFormat.Rgba32Premultiplied, PixelFormat.Bgra32Premultiplied, PixelFormat.Rgb48,
        PixelFormat.Rgba64,
    ];

    [TestMethod]
    [Requirement("NFR-IMG-010")]
    public void PreparedFactors_DivideEveryDividendExactly()
    {
        ushort[] table = new ushort[64];
        for (int quantizer = 1; quantizer <= 255; quantizer++)
        {
            Array.Fill(table, (ushort)quantizer);
            short[] prepared = JpegEncodeSimd.PrepareQuantization(table);
            int divisor = quantizer * 8;
            Assert.AreEqual(divisor / 2, prepared[0]);
            for (int dividend = 0; dividend < 16_384; dividend++)
            {
                int quotient = (((dividend * prepared[64]) >> 15) * prepared[128]) >> 15;
                if (quotient != dividend / divisor)
                {
                    Assert.Fail($"{dividend} / {divisor} gives {quotient}.");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    [Requirement("NFR-IMG-010")]
    public void TransformAndQuantize_GivesTheCoefficientsOfTheScalarForm()
    {
        RequireKernels();
        var random = new Random(3);
        ushort[] table = new ushort[64];
        int[] work = new int[64];
        short[] expected = new short[64];
        short[] actual = new short[64];
        for (int round = 0; round < 20_000; round++)
        {
            byte[] samples = CreateBlock(random, round);
            JpegStandardTables.Scale(round % 2 == 0 ? JpegStandardTables.LuminanceQuantization : JpegStandardTables.ChrominanceQuantization, 1 + (round % 100), table);
            for (int i = 0; i < 64; i++)
            {
                work[i] = samples[i] - 128;
            }

            ForwardDct.Transform(work);
            ForwardDct.Quantize(work, table, expected);
            JpegEncodeSimd.TransformAndQuantize(samples, 8, JpegEncodeSimd.PrepareQuantization(table), actual);
            CollectionAssert.AreEqual(expected, actual, $"Round {round}.");
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-273")]
    [Requirement("FR-IMG-274")]
    [Requirement("NFR-IMG-010")]
    public void BlockSource_GivesTheBlocksOfTheScalarForms()
    {
        RequireKernels();
        var random = new Random(4);
        ushort[] fine = [.. Enumerable.Repeat((ushort)1, 64)];
        foreach (PixelFormat format in s_formats)
        {
            foreach ((int horizontal, int vertical) in new[] { (1, 1), (2, 1), (2, 2) })
            {
                foreach (int width in new[] { 1, 15, 16, 17, 31, 33, 50 })
                {
                    foreach (bool opaque in new[] { true, false })
                    {
                        using RasterImage image = CreateImage(random, format, width, 19, opaque);
                        JpegEncodeComponent[] components = format is PixelFormat.Gray8 or PixelFormat.GrayAlpha16
                            ? [new JpegEncodeComponent(1, 1, 1, 0)]
                            : [new JpegEncodeComponent(1, horizontal, vertical, 0), new JpegEncodeComponent(2, 1, 1, 1), new JpegEncodeComponent(3, 1, 1, 1)];
                        var background = new Rgba32(200, 200, 200, 255);
                        var scalar = new JpegBlockSource(image, components, [fine, fine], background, scalar: true);
                        var kernels = new JpegBlockSource(image, components, [fine, fine], background);
                        for (int row = 0; row < scalar.McuRows; row++)
                        {
                            short[] expected = scalar.GetMcuRow(row).ToArray();
                            CollectionAssert.AreEqual(expected, kernels.GetMcuRow(row).ToArray(), $"{format}, {horizontal} x {vertical}, width {width}, row {row}");
                        }

                        Assert.AreEqual(scalar.SawTranslucency, kernels.SawTranslucency);
                    }
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-272")]
    public void WriteBlock_WritesTheBitsOfTheSymbolsOneByOne()
    {
        var random = new Random(6);
        var dc = HuffmanEncoder.FromCounts(JpegStandardTables.LuminanceDcCounts, JpegStandardTables.DcSymbols);
        var ac = HuffmanEncoder.FromCounts(JpegStandardTables.LuminanceAcCounts, JpegStandardTables.LuminanceAcSymbols);
        using var expected = new MemoryStream();
        using var actual = new MemoryStream();
        var reference = new JpegBitWriter(expected);
        var writer = new JpegBitWriter(actual);
        int predictor = 0;
        for (int round = 0; round < 5_000; round++)
        {
            // From empty blocks to full ones, with long runs and with the largest values, whose bits are all ones.
            short[] block = new short[64];
            int density = round % 8;
            for (int k = 0; k < 64; k++)
            {
                if (random.Next(7) < density || (k == 63 && round % 3 == 0))
                {
                    block[k] = (short)(random.Next(4) == 0 ? 1023 : random.Next(-1023, 1024) >> random.Next(11));
                }
            }

            int difference = block[0] - predictor;
            predictor = block[0];
            writer.WriteBlock(block, difference, dc, ac);
            WriteSymbols(reference, block, difference, dc, ac);
            ulong map = JpegEncodeSimd.NonZero(block);
            for (int k = 0; k < 64; k++)
            {
                Assert.AreEqual(block[k] != 0, ((map >> k) & 1) != 0);
            }

            if (round % 100 == 99)
            {
                writer.AlignWithOnes();
                writer.WriteMarker(0xD0);
                reference.AlignWithOnes();
                reference.WriteMarker(0xD0);
            }
        }

        writer.Flush();
        reference.Flush();
        CollectionAssert.AreEqual(expected.ToArray(), actual.ToArray());
    }

    private static void RequireKernels()
    {
        if (!JpegEncodeSimd.IsSupported)
        {
            Assert.Inconclusive("This machine does not have the instructions of the kernels.");
        }
    }

    // T.81 F.1.2.1 and F.1.2.2, symbol by symbol.
    private static void WriteSymbols(JpegBitWriter writer, short[] block, int difference, HuffmanEncoder dc, HuffmanEncoder ac)
    {
        Write(writer, dc, 0, difference);
        int run = 0;
        for (int k = 1; k < 64; k++)
        {
            if (block[k] == 0)
            {
                run++;
                continue;
            }

            for (; run >= 16; run -= 16)
            {
                ac.Write(writer, 0xF0);
            }

            Write(writer, ac, run, block[k]);
            run = 0;
        }

        if (run > 0)
        {
            ac.Write(writer, 0x00);
        }
    }

    private static void Write(JpegBitWriter writer, HuffmanEncoder table, int run, int value)
    {
        int size = value == 0 ? 0 : BitOperations.Log2((uint)Math.Abs(value)) + 1;
        table.Write(writer, (run << 4) | size);
        writer.PutBits((uint)(value < 0 ? value - 1 : value) & ((1u << size) - 1), size);
    }

    // Noise, two levels, one level, and the signs of the basis functions, which give the largest coefficients.
    private static byte[] CreateBlock(Random random, int round)
    {
        byte[] samples = new byte[64];
        int u = random.Next(8);
        int v = random.Next(8);
        for (int i = 0; i < 64; i++)
        {
            samples[i] = (round % 5) switch
            {
                0 => (byte)random.Next(256),
                1 => (byte)(random.Next(2) * 255),
                2 => (byte)(round / 5 % 256),
                3 => Math.Cos(((2 * (i % 8)) + 1) * u * Math.PI / 16) * Math.Cos(((2 * (i / 8)) + 1) * v * Math.PI / 16) > 0 ? (byte)255 : (byte)0,
                _ => (byte)(100 + random.Next(20)),
            };
        }

        return samples;
    }

    private static RasterImage CreateImage(Random random, PixelFormat format, int width, int height, bool opaque)
    {
        var image = RasterImage.Create(width, height, format);
        int bytes = format.GetBytesPerPixel();
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y)[..(width * bytes)];
            random.NextBytes(row);
            for (int x = 0; x < width; x++)
            {
                Span<byte> pixel = row.Slice(x * bytes, bytes);
                if (random.Next(4) == 0)
                {
                    pixel.Fill((byte)(random.Next(2) * 255));
                }

                if (format is PixelFormat.GrayAlpha16 or PixelFormat.Rgba32 or PixelFormat.Rgba32Premultiplied or PixelFormat.Bgra32Premultiplied or PixelFormat.Rgba64)
                {
                    if (opaque)
                    {
                        pixel[^1] = 255;
                        pixel[^(format == PixelFormat.Rgba64 ? 2 : 1)] = 255;
                    }

                    for (int i = 0; format is PixelFormat.Rgba32Premultiplied or PixelFormat.Bgra32Premultiplied && i < 3; i++)
                    {
                        pixel[i] = Math.Min(pixel[i], pixel[3]);
                    }
                }
            }
        }

        return image;
    }
}
