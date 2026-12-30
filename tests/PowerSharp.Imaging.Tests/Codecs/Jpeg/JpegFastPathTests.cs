// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Imaging.Processing.Simd;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// The fast paths of the JPEG decoder give what the plain ones give: the coefficients read by table with the state of the reader (FR-IMG-250), and the rows of
/// <see cref="JpegRowKernels"/> at every vector width (FR-IMG-582, TR-IMG-018).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class JpegFastPathTests
{
    // Codes of 2 to 16 bits: end of block, ZRL, short codes with short and with long values, a symbol of size 0 that is neither, and codes beyond both tables.
    private static readonly byte[] s_counts = [0, 1, 2, 2, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 1, 2];
    private static readonly byte[] s_symbols = [0x01, 0x00, 0x11, 0x02, 0x08, 0x05, 0x21, 0xF0, 0x0A, 0x32, 0x20, 0x71, 0xF3, 0x0F, 0xA4, 0x43];

    [TestMethod]
    [Requirement("FR-IMG-250")]
    [DataRow(0.0)]
    [DataRow(0.02)]
    [DataRow(0.3)]
    public void DecodeCoefficients_EqualsDecodingStepByStep(double markers)
    {
        Assert.IsTrue(HuffmanTable.TryCreate(s_counts, s_symbols, HuffmanTable.MaxAcSymbol, out HuffmanTable? table, out string? problem), problem);
        var random = new Random(250);
        ushort[] quantization = [.. Enumerable.Range(1, 64).Select(static i => (ushort)(i * 3))];
        int byTable = 0;
        for (int run = 0; run < 3_000; run++)
        {
            byte[] data = new byte[random.Next(1, 200)];
            random.NextBytes(data);
            for (int i = 0; i < data.Length; i++)
            {
                // Mostly stuffed, so that the data goes on; at times a marker, which ends it.
                if (random.NextDouble() < markers)
                {
                    data[i] = 0xFF;
                    if (i + 1 < data.Length && random.Next(10) > 0)
                    {
                        data[++i] = 0;
                    }
                }
            }

            var fast = new JpegBitReader(data, 0);
            var plain = new JpegBitReader(data, 0);
            for (int blocks = 0; blocks < 20 && !plain.Overrun; blocks++)
            {
                int[] actual = new int[64];
                int[] expected = new int[64];
                int last = 0;
                int k = fast.DecodeCoefficients(table!, quantization, actual, 1, ref last);
                byTable += k - 1;

                // The same number of coefficients, one bit field after the other.
                int at = 1;
                int expectedLast = 0;
                while (at < k)
                {
                    Assert.IsTrue(plain.TryDecode(table!, out int symbol));
                    int size = symbol & 15;
                    if (size == 0)
                    {
                        Assert.IsTrue(symbol is 0x00 or 0xF0, "Only the steps of the decoder know what the other symbols without a value mean.");
                        at += symbol == 0 ? HuffmanTable.EndOfBlock : 16;
                        continue;
                    }

                    at += symbol >> 4;
                    int value = JpegScanDecoder.Extend(plain.Receive(size), size);
                    if (value != 0)
                    {
                        expected[JpegZigzag.ToNatural[at]] = value * quantization[at];
                        expectedLast = at;
                    }

                    at++;
                }

                Assert.AreEqual(at, k);
                Assert.AreEqual(expectedLast, last);
                CollectionAssert.AreEqual(expected, actual);
                if (k < 64)
                {
                    // The table looked at the next code, as the step after it does.
                    _ = plain.Peek16();
                }

                AssertSameState(ref plain, ref fast);

                // What the table does not have is left to the steps, for both readers alike.
                if (k < 64)
                {
                    bool expectedCode = plain.TryDecode(table!, out int expectedSymbol);
                    Assert.AreEqual(expectedCode, fast.TryDecode(table!, out int actualSymbol));
                    Assert.AreEqual(expectedSymbol, actualSymbol);
                    Assert.AreEqual(plain.Receive(expectedSymbol & 15), fast.Receive(actualSymbol & 15));
                    AssertSameState(ref plain, ref fast);
                    if (!expectedCode)
                    {
                        break;
                    }
                }
            }
        }

        Assert.IsGreaterThan(10_000, byTable, "The table has to decode something for the test to mean anything.");
    }

    [TestMethod]
    [Requirement("FR-IMG-582")]
    [Requirement("TR-IMG-018")]
    public void ConvertYCbCr_EveryLevelEqualsScalar()
    {
        var random = new Random(256);
        foreach (int width in new[] { 1, 15, 16, 17, 31, 32, 47, 64, 100, 257 })
        {
            foreach (PixelFormat format in new[] { PixelFormat.Rgba32, PixelFormat.Rgb24 })
            {
                byte[][] rows = [new byte[width], new byte[width], new byte[width]];
                foreach (byte[] row in rows)
                {
                    random.NextBytes(row);
                }

                // The extremes, whose sums are outside 0 to 255.
                rows[0][0] = 255;
                rows[1][0] = 255;
                rows[2][0] = 255;
                rows[0][width - 1] = 0;
                rows[1][width - 1] = 0;
                rows[2][width - 1] = 0;
                int length = width * (format == PixelFormat.Rgba32 ? 4 : 3);
                byte[] scalar = Convert(rows, format, length, SimdLevel.Scalar);
                foreach (SimdLevel level in SimdLevels.All)
                {
                    CollectionAssert.AreEqual(scalar, Convert(rows, format, length, level), $"{level}, {format}, width {width}");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-582")]
    [Requirement("TR-IMG-018")]
    [DataRow(2, 2)]
    [DataRow(2, 1)]
    [DataRow(1, 2)]
    public void Upsampling_EveryLevelEqualsScalar(int horizontal, int vertical)
    {
        var random = new Random(252);
        foreach (int width in new[] { 1, 2, 16, 17, 33, 64, 65, 131, 300 })
        {
            const int Height = 7;
            var frame = JpegFrame.Create(JpegBytes.Sof0, 8, width, Height, [1, (byte)((horizontal << 4) | vertical), 0, 2, 0x11, 0]);
            JpegComponent component = frame.Components[1];
            using var plane = RasterImage.Create(component.PaddedBlocksPerLine * 8, component.PaddedBlocksPerColumn * 8, PixelFormat.Gray8);
            for (int y = 0; y < plane.Height; y++)
            {
                random.NextBytes(plane.GetRowSpan(y));
            }

            plane.GetRowSpan(0).Fill(255);
            foreach (SimdLevel level in SimdLevels.All)
            {
                for (int y = 0; y < Height; y++)
                {
                    byte[] scalar = new byte[width + 1];
                    byte[] actual = new byte[width + 1];
                    new JpegUpsampler(component, horizontal, vertical, width, SimdLevel.Scalar).ReadRow(plane, y, scalar);
                    new JpegUpsampler(component, horizontal, vertical, width, level).ReadRow(plane, y, actual);
                    CollectionAssert.AreEqual(scalar, actual, $"{level}, width {width}, row {y}");
                }
            }
        }
    }

    private static byte[] Convert(byte[][] rows, PixelFormat format, int length, SimdLevel level)
    {
        // One byte more than the row: nothing is written behind it.
        byte[] result = new byte[length + 1];
        result[length] = 0xA5;
        JpegColorConverter.ConvertRow(JpegColorTransform.YCbCr, false, rows[0], rows[1], rows[2], default, format, result, level);
        Assert.AreEqual(0xA5, result[length]);
        return result;
    }

    private static void AssertSameState(ref JpegBitReader expected, ref JpegBitReader actual)
    {
        Assert.AreEqual(expected.Position, actual.Position);
        Assert.AreEqual(expected.Overrun, actual.Overrun);
        Assert.AreEqual(expected.Peek16(), actual.Peek16());
        Assert.AreEqual(expected.Position, actual.Position);
    }
}
