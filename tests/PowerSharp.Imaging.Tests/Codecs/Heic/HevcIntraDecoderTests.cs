// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

extern alias heic;

using System.Globalization;
using System.Reflection;
using PowerSharp.Testing;
using heic::PowerSharp.Imaging.Heic;

namespace PowerSharp.Imaging.Tests.Codecs.Heic;

/// <summary>The planes of HEVC pictures, equal to those of a second decoder bit by bit (T14.11.03, FR-IMG-382).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-382")]
public sealed class HevcIntraDecoderTests
{
    public static IEnumerable<object[]> Files =>
    [
        .. Names(typeof(HeicFixtures)).Select(static name => new object[] { name }),
        .. Names(typeof(HevcSyntaxFixtures)).Select(static name => new object[] { name }),
    ];

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void Decode_File_GivesThePlanesOfTheReference(string name)
    {
        HevcResult result = HevcTestData.Decode(Convert.FromBase64String(Fixture(name)));

        Assert.AreEqual(HevcStatus.Complete, result.Status, name + ": " + result.Message);
        Assert.AreEqual(Fixture(name + "Hash"), HevcTestData.Hash(result.Picture!), name);
        Assert.AreEqual(result.Picture!.Height, result.IntactRows, name);
    }

    [TestMethod]
    public void Files_UseTheToolsTheyAreFor()
    {
        // An encoder that leaves a tool out would make the comparison say nothing about it.
        (HevcSequenceParameters sequence, HevcPictureParameters picture) = Parameters(HevcSyntaxFixtures.Tiles);
        Assert.IsTrue(picture.Tiles);
        (_, picture) = Parameters(HeicFixtures.Wavefront);
        Assert.IsTrue(picture.WavefrontSync);
        (_, picture) = Parameters(HevcSyntaxFixtures.DependentSlices);
        Assert.IsTrue(picture.DependentSlices);
        (sequence, _) = Parameters(HevcSyntaxFixtures.Pcm);
        Assert.IsTrue(sequence.Pcm);
        (sequence, _) = Parameters(HeicFixtures.ScalingLists);
        Assert.IsNotNull(sequence.ScalingLists);
        (sequence, picture) = Parameters(HevcSyntaxFixtures.RangeExtensions444);
        Assert.IsTrue(picture.CrossComponentPrediction);
        Assert.IsTrue(sequence.TransformSkipContext);
        (sequence, _) = Parameters(HevcSyntaxFixtures.RiceAndDpcm);
        Assert.IsTrue(sequence.PersistentRice);
        Assert.IsTrue(sequence.ImplicitResidualDpcm);
        (sequence, _) = Parameters(HevcSyntaxFixtures.Rotation);
        Assert.IsTrue(sequence.TransformSkipRotation);
        (_, picture) = Parameters(HevcSyntaxFixtures.ChromaOffsets);
        Assert.IsTrue(picture.ChromaOffsetList);
        (_, picture) = Parameters(HevcSyntaxFixtures.LargeTransformSkip);
        Assert.IsGreaterThan(2, picture.Log2MaxTransformSkip);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(nameof(HeicFixtures.Common420))]
    [DataRow(nameof(HeicFixtures.Slices))]
    [DataRow(nameof(HevcSyntaxFixtures.Tiles))]
    public void Decode_EveryShorterItem_KeepsTheRowsAboveTheDamage(string name)
    {
        (byte[] configuration, byte[] data) = HevcTestData.Wrap(Convert.FromBase64String(Fixture(name)));
        HevcPicture whole = HevcTestData.Decode(configuration, data).Picture!;
        for (int length = 0; length < data.Length; length++)
        {
            HevcResult result = HevcTestData.Decode(configuration, data[..length]);
            string message = length.ToString(CultureInfo.InvariantCulture);
            Assert.AreNotEqual(HevcStatus.Complete, result.Status, message);
            Assert.AreNotEqual(HevcStatus.Unsupported, result.Status, message);
            for (int y = 0; y < result.IntactRows; y++)
            {
                Assert.IsTrue(result.Picture!.Planes[0].GetRow(y).SequenceEqual(whole.Planes[0].GetRow(y)), message);
            }
        }
    }

    [TestMethod]
    public void Decode_EveryShorterConfiguration_EndsWithoutAnException()
    {
        (byte[] configuration, byte[] data) = HevcTestData.Wrap(Convert.FromBase64String(HevcSyntaxFixtures.RangeExtensions444));
        for (int length = 0; length < configuration.Length; length++)
        {
            HevcResult result = HevcTestData.Decode(configuration[..length], data);

            // The last bits of the parameters only fill the last byte.
            if (result.Status == HevcStatus.Complete)
            {
                Assert.AreEqual(HevcSyntaxFixtures.RangeExtensions444Hash, HevcTestData.Hash(result.Picture!), length.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Files))]
    public void Decode_DamagedBytes_EndsWithoutAnException(string name)
    {
        (byte[] configuration, byte[] data) = HevcTestData.Wrap(Convert.FromBase64String(Fixture(name)));
        for (int i = 0; i < configuration.Length + data.Length; i++)
        {
            byte[] damagedConfiguration = (byte[])configuration.Clone();
            byte[] damagedData = (byte[])data.Clone();
            (i < configuration.Length ? damagedConfiguration : damagedData)[i < configuration.Length ? i : i - configuration.Length] ^= (byte)(1 << (i & 7));
            HevcResult first = HevcTestData.Decode(damagedConfiguration, damagedData);
            HevcResult second = HevcTestData.Decode(damagedConfiguration, damagedData);
            Assert.AreEqual(first.Status, second.Status);
            if (first.Picture is not null)
            {
                Assert.AreEqual(HevcTestData.Hash(first.Picture), HevcTestData.Hash(second.Picture!), i.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    [TestMethod]
    public void Decode_ParametersInTheItem_AreUsed()
    {
        byte[] stream = Convert.FromBase64String(HeicFixtures.Common420);
        (byte[] configuration, byte[] data) = HevcTestData.Wrap(stream);
        List<byte> units = [];
        for (int at = 23; at < configuration.Length;)
        {
            int length = (configuration[at + 3] << 8) | configuration[at + 4];
            units.AddRange([0, 0, .. configuration.AsSpan(at + 3, length + 2)]);
            at += length + 5;
        }

        HevcResult result = HevcTestData.Decode([.. configuration[..22], 0], [.. units, .. data]);

        Assert.AreEqual(HevcStatus.Complete, result.Status);
        Assert.AreEqual(HeicFixtures.Common420Hash, HevcTestData.Hash(result.Picture!));
    }

    [TestMethod]
    public void Decode_LimitCheck_HasTheSizeBeforeThePictureIsMade()
    {
        (byte[] configuration, byte[] data) = HevcTestData.Wrap(Convert.FromBase64String(HeicFixtures.Common420));
        (int Width, int Height, long Bytes) seen = default;

        Assert.Throws<InsufficientMemoryException>(() => HevcIntraDecoder.Decode(
            configuration,
            data,
            (width, height, bytes) =>
            {
                seen = (width, height, bytes);
                throw new InsufficientMemoryException();
            },
            CancellationToken.None));

        Assert.AreEqual(106, seen.Width);
        Assert.AreEqual(82, seen.Height);
        Assert.IsGreaterThanOrEqualTo(106L * 82 * 3, seen.Bytes);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Decode_CancelledBeforeAPicture_Throws(bool inConfiguration)
    {
        (byte[] configuration, byte[] data) = HevcTestData.Wrap(Convert.FromBase64String(HeicFixtures.Common420));
        if (inConfiguration)
        {
            data = [];
        }
        else
        {
            configuration = configuration[..23];
        }

        Assert.Throws<OperationCanceledException>(() => HevcIntraDecoder.Decode(configuration, data, static (_, _, _) => { }, new CancellationToken(canceled: true)));
    }

    private static (HevcSequenceParameters Sequence, HevcPictureParameters Picture) Parameters(string stream)
    {
        (byte[] configuration, _) = HevcTestData.Wrap(Convert.FromBase64String(stream));
        HevcSequenceParameters? sequence = null;
        HevcPictureParameters? picture = null;
        for (int at = 23; at < configuration.Length;)
        {
            int length = (configuration[at + 3] << 8) | configuration[at + 4];
            byte[] payload = Unescape(configuration.AsSpan(at + 7, length - 2));
            if (configuration[at] == 33)
            {
                sequence = HevcSequenceParameters.Read(payload, out _);
            }
            else if (configuration[at] == 34)
            {
                picture = HevcPictureParameters.Read(payload, out _);
            }

            at += length + 5;
        }

        return (sequence!, picture!);
    }

    private static byte[] Unescape(ReadOnlySpan<byte> data)
    {
        List<byte> result = [];
        foreach (byte value in data)
        {
            if (value != 3 || result.Count < 2 || result[^1] != 0 || result[^2] != 0)
            {
                result.Add(value);
            }
        }

        return [.. result];
    }

    private static IEnumerable<string> Names(Type fixtures)
    {
        return fixtures.GetFields().Select(static field => field.Name).Where(static name => name.EndsWith("Hash", StringComparison.Ordinal)).Select(static name => name[..^4]);
    }

    // Test names would have the whole file if it were an argument.
    private static string Fixture(string name)
    {
        FieldInfo field = typeof(HeicFixtures).GetField(name) ?? typeof(HevcSyntaxFixtures).GetField(name)!;
        return (string)field.GetRawConstantValue()!;
    }
}
