// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Imaging.Tests.Conformance;

/// <summary>
/// The test of ITU-T T.83 for decoders (T14.26.01, TR-IMG-003): the samples of every component go through the reference transform and the quantization of the stream, and each coefficient may
/// differ from the reference data of the suite by one step. The reference transform is written here with <see cref="double"/> after T.81 A.3.3, apart from the code of the library, and is
/// itself tested with the source pictures and the reference data for encoders. Without the cache the tests are inconclusive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMG-003")]
public sealed class JpegComplianceTests
{
    private const string Suite = "itu-t-t.83-jpeg";
    private const int BlockSize = 8;
    private const int BlockLength = 64;

    // The components of the picture of the suite, in the order of the streams.
    private static readonly (string Name, int Width, int Height)[] s_components = [("A", 85, 65), ("B", 85, 129), ("C", 255, 65), ("D", 85, 257)];

    private static readonly double[] s_basis = Basis();

    [TestMethod]
    [DataRow(8, "A1")]
    [DataRow(12, "E1")]
    public void ReferenceTransform_OfTheSourcePicture_GivesTheReferenceDataForEncoders(int precision, string stream)
    {
        Dictionary<string, byte[]> files = Open();
        double[][] steps = QuantizationOf(files[stream + ".JPG"]);
        for (int c = 0; c < s_components.Length; c++)
        {
            (string name, int width, int height) = s_components[c];

            // The source for 12 bits is the one for 8 bits with four more bits.
            int[] samples = [.. files[name + "8.SRC"].Select(sample => sample << (precision - 8))];

            int most = Compare(Coefficients(samples, width, height, precision, steps[c]), files[$"EREF_{name}{precision}.DCT"]);

            Assert.IsLessThanOrEqualTo(1, most, name);
        }
    }

    [TestMethod]
    [DataRow("A1", 8)]
    [DataRow("C1", 8)]
    [DataRow("C2", 8)]
    [DataRow("D1", 8)]
    [DataRow("D2", 8)]
    [DataRow("G1", 8)]
    [DataRow("H1", 8)]
    [DataRow("K1", 8)]
    [DataRow("L1", 8)]
    [DataRow("E1", 12)]
    [DataRow("E2", 12)]
    [DataRow("F1", 12)]
    [DataRow("F2", 12)]
    [DataRow("J1", 12)]
    [DataRow("N1", 12)]
    public void DecodedSamples_GiveTheReferenceCoefficients(string stream, int precision)
    {
        Dictionary<string, byte[]> files = Open();
        byte[] data = files[stream + ".JPG"];
        double[][] steps = QuantizationOf(data);
        using var request = DecodeRequest.Create(new DecodeOptions(), CancellationToken.None);
        using JpegDecodedFrame frame = JpegScanDecoder.Decode(data, request);
        Assert.AreEqual((255, 257, precision, s_components.Length), (frame.Frame.Width, frame.Frame.Height, frame.Frame.Precision, frame.PlaneCount));
        for (int c = 0; c < s_components.Length; c++)
        {
            (string name, int width, int height) = s_components[c];
            JpegComponent component = frame.GetScaledComponent(c);
            Assert.AreEqual((width, height), (component.Width, component.Height), name);
            RasterImage plane = frame.GetPlane(c);

            // The blocks at the edge: the reference data for 8 bits were made of whole blocks, with the samples beyond the edge that the stream gives, those for 12 bits of the picture
            // with its last column and row repeated. The other way round only these blocks differ, by more than a step.
            int columns = precision == 8 ? component.BlocksPerLine * BlockSize : width;
            int rows = precision == 8 ? component.BlocksPerColumn * BlockSize : height;
            int[] samples = precision == 8
                ? [.. Enumerable.Range(0, rows).SelectMany(y => plane.GetRowSpan(y)[..columns].ToArray()).Select(static sample => (int)sample)]
                : [.. Enumerable.Range(0, rows).SelectMany(y => Jpeg12BitPath.GetRow(plane, y)[..columns].ToArray()).Select(static sample => (int)sample)];

            int most = Compare(Coefficients(samples, columns, rows, precision, steps[c]), files[$"DREF_{name}{precision}.DCT"]);

            Assert.IsLessThanOrEqualTo(1, most, $"{stream}, component {name}");
        }
    }

    // The quantized coefficients of every block, in zigzag order; a block at the edge is completed with the last column and row (T.81 A.2.4).
    private static int[] Coefficients(int[] samples, int width, int height, int precision, double[] steps)
    {
        int columns = (width + BlockSize - 1) / BlockSize;
        int rows = (height + BlockSize - 1) / BlockSize;
        int[] result = new int[columns * rows * BlockLength];
        double[] block = new double[BlockLength];
        double[] half = new double[BlockLength];
        for (int index = 0; index < columns * rows; index++)
        {
            for (int i = 0; i < BlockLength; i++)
            {
                int x = Math.Min((index % columns * BlockSize) + (i % BlockSize), width - 1);
                int y = Math.Min((index / columns * BlockSize) + (i / BlockSize), height - 1);
                block[i] = samples[(y * width) + x] - (1 << (precision - 1));
            }

            for (int i = 0; i < BlockLength; i++)
            {
                double sum = 0;
                for (int x = 0; x < BlockSize; x++)
                {
                    sum += block[(i / BlockSize * BlockSize) + x] * s_basis[(i % BlockSize * BlockSize) + x];
                }

                half[i] = sum;
            }

            for (int k = 0; k < BlockLength; k++)
            {
                int natural = JpegZigzag.ToNatural[k];
                double sum = 0;
                for (int y = 0; y < BlockSize; y++)
                {
                    sum += half[(y * BlockSize) + (natural % BlockSize)] * s_basis[(natural / BlockSize * BlockSize) + y];
                }

                result[(index * BlockLength) + k] = (int)Math.Round(sum / steps[k], MidpointRounding.AwayFromZero);
            }
        }

        return result;
    }

    // The largest difference of a coefficient, in steps of the quantization.
    private static int Compare(int[] actual, byte[] reference)
    {
        Assert.HasCount(actual.Length * 2, reference);
        return actual.Select((value, i) => Math.Abs(value - BinaryPrimitives.ReadInt16BigEndian(reference.AsSpan(i * 2)))).Max();
    }

    // The steps of the four tables in zigzag order: component n of the streams uses table n.
    private static double[][] QuantizationOf(byte[] data)
    {
        double[][] tables = new double[4][];
        for (int position = 2; data[position + 1] != 0xDA;)
        {
            // Any number of fill bytes may stand before a marker (T.81 B.1.1.2).
            if (data[position + 1] == 0xFF)
            {
                position++;
                continue;
            }

            int end = position + 2 + BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(position + 2));
            for (int at = position + 4; data[position + 1] == 0xDB && at < end;)
            {
                int size = 1 + (data[at] >> 4);
                double[] table = tables[data[at++] & 15] = new double[BlockLength];
                for (int k = 0; k < BlockLength; k++, at += size)
                {
                    table[k] = size == 1 ? data[at] : BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(at));
                }
            }

            position = end;
        }

        return tables;
    }

    private static double[] Basis()
    {
        double[] basis = new double[BlockLength];
        for (int i = 0; i < BlockLength; i++)
        {
            int frequency = i / BlockSize;
            basis[i] = (frequency == 0 ? Math.Sqrt(0.125) : 0.5) * Math.Cos(((2 * (i % BlockSize)) + 1) * frequency * Math.PI / 16);
        }

        return basis;
    }

    // The files by their name; the folders of the processes hold copies of the same files.
    private static Dictionary<string, byte[]> Open()
    {
        var suites = ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory));
        if (!suites.AreCached(Suite))
        {
            Assert.Inconclusive($"The suite {Suite} is not in the cache; run '{ExternalSuites.FetchCommand}'.");
        }

        using var archive = new ZipArchive(new MemoryStream(suites.Read(Suite)[0]));
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => Path.GetExtension(entry.Name) is ".JPG" or ".DCT" or ".SRC"))
        {
            if (!files.ContainsKey(entry.Name))
            {
                using Stream stream = entry.Open();
                using var content = new MemoryStream();
                stream.CopyTo(content);
                files.Add(entry.Name, content.ToArray());
            }
        }

        return files;
    }
}
