// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using PowerSharp.Imaging.Codecs.Avif;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Avif;

/// <summary>The planes of AV1 pictures, equal to those of a second decoder bit by bit (T14.11.01, FR-IMG-382).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-382")]
public sealed class Av1IntraDecoderTests
{
    public static IEnumerable<object[]> Files =>
    [
        [nameof(AvifFixtures.Common420)],
        [nameof(AvifFixtures.Fine420)],
        [nameof(AvifFixtures.Common422)],
        [nameof(AvifFixtures.Common444)],
        [nameof(AvifFixtures.Mono)],
        [nameof(AvifFixtures.Ten420)],
        [nameof(AvifFixtures.Ten444)],
        [nameof(AvifFixtures.Twelve420)],
        [nameof(AvifFixtures.Lossless420)],
        [nameof(AvifFixtures.Lossless422)],
        [nameof(AvifFixtures.Palette)],
        [nameof(AvifFixtures.BlockCopy)],
        [nameof(AvifFixtures.BlockCopyLossless)],
        [nameof(AvifFixtures.BlockCopyColumns)],
        [nameof(AvifFixtures.SmoothPalette)],
        [nameof(AvifFixtures.Superblock128)],
        [nameof(AvifFixtures.Tiles)],
        [nameof(AvifFixtures.SuperResolution)],
        [nameof(AvifFixtures.QuantizerMatrix)],
        [nameof(AvifFixtures.DeltaQuantizer)],
        [nameof(AvifFixtures.Segments)],
        [nameof(AvifFixtures.ReducedTransforms)],
        [nameof(AvifFixtures.FixedProbabilities)],
        [nameof(AvifFixtures.Grain)],
        [nameof(AvifFixtures.TenGrain)],
        [nameof(AvifFixtures.FullGrain)],
    ];

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void Decode_File_GivesThePlanesOfTheReference(string name)
    {
        Av1Result result = Decode(Convert.FromBase64String(AvifDecoderTests.Fixture(name)));

        Assert.AreEqual(Av1Status.Complete, result.Status, name + ": " + result.Message);
        Assert.AreEqual(AvifDecoderTests.Fixture(name + "Hash"), Hash(result.Frame!), name);
    }

    [TestMethod]
    public void Files_UseTheToolsTheyAreFor()
    {
        // An encoder that leaves a tool out would make the comparison say nothing about it.
        Assert.IsTrue(Header(AvifFixtures.Common420).CdefEnabled);
        Assert.IsTrue(Header(AvifFixtures.Common420).LoopFilterLevel[0] > 0);
        Assert.IsTrue(Header(AvifFixtures.Fine420).UsesRestoration);
        Assert.IsTrue(Header(AvifFixtures.Lossless420).AllLossless);
        Assert.IsTrue(Header(AvifFixtures.Palette).AllowScreenContentTools);
        Assert.IsTrue(Header(AvifFixtures.BlockCopy).AllowIntraBlockCopy);
        Assert.IsTrue(Header(AvifFixtures.BlockCopyLossless).AllowIntraBlockCopy);
        Assert.IsTrue(Header(AvifFixtures.BlockCopyColumns).AllowIntraBlockCopy);
        Assert.IsTrue(Decode(Convert.FromBase64String(AvifFixtures.Superblock128)).Frame!.Sequence.Use128x128Superblock);
        Assert.HasCount(3, Header(AvifFixtures.Tiles).TileColumnStarts);
        Assert.AreEqual(13, Header(AvifFixtures.SuperResolution).SuperresDenominator);
        Assert.IsTrue(Header(AvifFixtures.QuantizerMatrix).UsingQuantizerMatrix);
        Assert.IsTrue(Header(AvifFixtures.DeltaQuantizer).DeltaQPresent);
        Assert.IsTrue(Header(AvifFixtures.DeltaQuantizer).DeltaLfPresent);
        Assert.IsTrue(Header(AvifFixtures.Segments).SegmentationEnabled);
        Assert.IsTrue(Header(AvifFixtures.ReducedTransforms).ReducedTxSet);
        Assert.IsTrue(Header(AvifFixtures.FixedProbabilities).DisableCdfUpdate);
        Assert.IsNotNull(Header(AvifFixtures.Grain).FilmGrain);
    }

    [TestMethod]
    public void Decode_EveryShorterFile_EndsWithoutAnException()
    {
        byte[] data = Convert.FromBase64String(AvifFixtures.Tiles);
        for (int length = 0; length < data.Length; length++)
        {
            Assert.AreNotEqual(Av1Status.Unsupported, Decode(data[..length]).Status, length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [DataRow(nameof(AvifFixtures.BlockCopy))]
    [DataRow(nameof(AvifFixtures.SmoothPalette))]
    [DataRow(nameof(AvifFixtures.Segments))]
    [DataRow(nameof(AvifFixtures.SuperResolution))]
    [DataRow(nameof(AvifFixtures.QuantizerMatrix))]
    [Timeout(TestTimeouts.Slow)] // Two pictures for each byte of the file: more than 10 s on a slow runner.
    public void Decode_DamagedBytes_EndsWithoutAnException(string name)
    {
        byte[] data = Convert.FromBase64String(AvifDecoderTests.Fixture(name));
        for (int i = 0; i < data.Length; i++)
        {
            byte[] damaged = (byte[])data.Clone();
            damaged[i] ^= (byte)(1 << (i & 7));
            Av1Result first = Decode(damaged);
            Av1Result second = Decode(damaged);
            Assert.AreEqual(first.Status, second.Status);
            if (first.Frame is not null)
            {
                Assert.AreEqual(Hash(first.Frame), Hash(second.Frame!), i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }
    }

    // The encoder writes no copy from the last rows, so these numbers are worked out by hand from sections 7.11.3.1 and 7.11.3.4: a picture
    // of 12 by 12 samples has 4 by 4 blocks of 4 samples, so a copy may take samples up to column and row 15 (7 where chroma has half of them),
    // and beyond them the last one is repeated. Each sample is its row times 16 and its column.
    [TestMethod]
    [DataRow(12, 12, 0, new[] { 204, 205, 206, 207, 220, 221, 222, 223, 236, 237, 238, 239, 252, 253, 254, 255 }, DisplayName = "luma")]
    [DataRow(14, 14, 0, new[] { 238, 239, 239, 239, 254, 255, 255, 255, 254, 255, 255, 255, 254, 255, 255, 255 }, DisplayName = "luma beyond the blocks")]
    [DataRow(8, 8, 1, new[] { 68, 69, 70, 71, 84, 85, 86, 87, 100, 101, 102, 103, 116, 117, 118, 119 }, DisplayName = "chroma")]
    [DataRow(9, 9, 1, new[] { 77, 78, 79, 79, 93, 94, 95, 95, 109, 110, 111, 111, 117, 118, 119, 119 }, DisplayName = "chroma between two samples")]
    public void CopyBlock_FromTheLastBlocks_TakesTheSamplesBehindTheEdge(int column, int row, int subsampling, int[] expected)
    {
        ushort[] samples = [.. Enumerable.Range(0, 256).Select(static value => (ushort)value)];
        var plane = new Av1Plane(samples, 16, 12 >> subsampling, 12 >> subsampling);
        Av1TileDecoder.CopyBlock(plane, 0, 0, 4, 4, (row * 8 << 16) | (column * 8), subsampling, subsampling, 4, 4);

        CollectionAssert.AreEqual(expected, Enumerable.Range(0, 16).Select(i => (int)samples[(i / 4 * 16) + (i % 4)]).ToArray());
    }

    [TestMethod]
    public void Decode_CancelledBeforeAPicture_Throws()
    {
        // Two temporal delimiters.
        Assert.Throws<OperationCanceledException>(() => Av1IntraDecoder.Decode([0x12, 0, 0x12, 0], 0, -1, static (_, _, _) => { }, new CancellationToken(canceled: true)));
    }

    private static Av1FrameHeader Header(string file)
    {
        return Decode(Convert.FromBase64String(file)).Frame!.Header;
    }

    private static Av1Result Decode(byte[] data)
    {
        // A damaged size must not make the tests slow; AvifDecoder has the limits of the request in this place.
        try
        {
            return Av1IntraDecoder.Decode(
                data,
                operatingPoint: 0,
                layer: -1,
                static (width, height, bytes) =>
                {
                    if (bytes > 1 << 24)
                    {
                        throw new Av1TileException("Too large for this test.");
                    }
                },
                CancellationToken.None);
        }
        catch (Av1TileException problem)
        {
            return new Av1Result(Av1Status.Invalid, null, problem.Message);
        }
    }

    internal static string Hash(Av1Frame frame)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int bytes = frame.Sequence.BitDepth > 8 ? 2 : 1;
        foreach (Av1Plane plane in frame.Planes)
        {
            byte[] row = new byte[plane.Width * bytes];
            for (int y = 0; y < plane.Height; y++)
            {
                ReadOnlySpan<ushort> samples = plane.GetRow(y);
                for (int x = 0; x < samples.Length; x++)
                {
                    if (bytes == 1)
                    {
                        row[x] = (byte)samples[x];
                    }
                    else
                    {
                        BinaryPrimitives.WriteUInt16LittleEndian(row.AsSpan(x * 2), samples[x]);
                    }
                }

                hash.AppendData(row);
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
