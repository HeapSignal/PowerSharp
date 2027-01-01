// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

extern alias heic;
using heic::PowerSharp.Imaging.Heic;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Avif;
using PowerSharp.Imaging.Codecs.IsoBmff;
using PowerSharp.Imaging.Tests.Codecs.Avif;
using PowerSharp.Imaging.Tests.Codecs.Heic;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.IsoBmff;

/// <summary>Grids of picture items, which AVIF and HEIC share (T14.11.01, FR-IMG-382).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-382")]
public sealed class HeifPictureDecoderTests
{
    private const int Side = 16;

    [TestMethod]
    public void Decode_ItemInSeveralPlaces_IsDecodedOnce()
    {
        var file = new HeifTestFile();
        int first = file.AddItem("av01", [], file.AddData(10, Side, Side));
        int second = file.AddItem("av01", [], file.AddData(200, Side, Side));

        AssertGrid(file.WriteGrid(3, 40, 30, first, second, first, second, first, first), 3, [10, 200, 10, 200, 10, 10], decoded: 2);
    }

    [TestMethod]
    public void Decode_ItemsWithTheSameData_AreDecodedOnce()
    {
        var file = new HeifTestFile();
        int property = file.AddProperty("ispe", new byte[12]);
        (int, int) data = file.AddData(10, Side, Side);
        int first = file.AddItem("av01", [property], data);
        int same = file.AddItem("av01", [property], data);
        int other = file.AddItem("av01", [property], file.AddData(90, Side, Side));

        AssertGrid(file.WriteGrid(2, 32, 32, first, same, other, same), 2, [10, 10, 90, 10], decoded: 2);
    }

    [TestMethod]
    public void Decode_ItemsWithOtherProperties_AreDecodedEach()
    {
        var file = new HeifTestFile();
        (int, int) data = file.AddData(10, Side, Side);
        int first = file.AddItem("av01", [file.AddProperty("lsel", 0, 0)], data);
        int second = file.AddItem("av01", [file.AddProperty("lsel", 0, 1)], data);

        AssertGrid(file.WriteGrid(2, 32, 16, first, second), 2, [10, 10], decoded: 2);
    }

    [TestMethod]
    public void Decode_ItemsThatDoNotFitTheFile_Throws()
    {
        var file = new HeifTestFile();
        (int, int) data = file.AddData([10, Side, Side, .. new byte[8000]]);
        int[] tiles = [.. Enumerable.Range(0, 16).Select(i => file.AddItem("av01", [file.AddProperty("lsel", 0, (byte)i)], data))];
        var decoder = new CountingDecoder();

        Assert.ThrowsExactly<ImageDecodeException>(() => Decode(decoder, file.WriteGrid(16, 16 * Side, Side, tiles)));
        Assert.IsLessThanOrEqualTo(2, decoder.Decoded);
    }

    [TestMethod]
    [DataRow(Side + 2, Side, 0, DisplayName = "wider")]
    [DataRow(Side, Side - 2, 0, DisplayName = "lower")]
    [DataRow(Side, Side, 255, DisplayName = "other coded size")]
    public void Decode_TileOfAnotherSize_IsRefusedBeforeItIsMade(int width, int height, int hidden)
    {
        var file = new HeifTestFile();
        int first = file.AddItem("av01", [], file.AddData(10, Side, Side));
        int second = file.AddItem("av01", [], file.AddData(20, (byte)width, (byte)height, (byte)hidden));
        var decoder = new CountingDecoder();

        Assert.ThrowsExactly<ImageDecodeException>(() => Decode(decoder, file.WriteGrid(2, 2 * Side, Side, first, second)));
        Assert.AreEqual(1, decoder.Decoded);
    }

    [TestMethod]
    public void Decode_DamagedTileInSeveralPlaces_KeepsTheRowsAboveTheFirst()
    {
        var file = new HeifTestFile();
        int whole = file.AddItem("av01", [], file.AddData(10, Side, Side));
        int damaged = file.AddItem("av01", [], file.AddData(200, Side, Side, 0, 4));
        using var request = DecodeRequest.Create(null, default);
        using RasterImage image = new CountingDecoder().Decode(file.WriteGrid(1, Side, 4 * Side, whole, damaged, whole, damaged), request);

        Assert.AreEqual(10, Sample(image, 0, Side - 1));
        Assert.AreEqual(200, Sample(image, 0, Side + 3));
        Assert.AreNotEqual(200, Sample(image, 0, Side + 4));
        Assert.AreNotEqual(10, Sample(image, 0, 2 * Side));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Decode_RealItemInSeveralPlaces_GivesItsPixelsInEach(bool heic)
    {
        // Pictures with whole chroma, so that the size of a tile may be odd.
        (int width, int height) = (77, 69);
        if (heic)
        {
            HevcPicture picture = HevcTestData.Decode(Convert.FromBase64String(HeicFixtures.Common444)).Picture!;
            (width, height) = (picture.Width, picture.Height);
        }

        var single = new HeifTestFile();
        var grid = new HeifTestFile();
        byte[] one = single.WriteGrid(1, width, height, AddReal(single, heic));
        int tile = AddReal(grid, heic);
        IImageDecoder decoder = heic ? new CustomDecoderAdapter(new HeicImageDecoder()) : new AvifDecoder();
        using var request = DecodeRequest.Create(null, default);
        using RasterImage expected = decoder.Decode(one, request);
        using RasterImage image = decoder.Decode(grid.WriteGrid(3, (3 * width) - 5, (2 * height) - 5, tile, tile, tile, tile, tile, tile), request);

        Assert.AreEqual(((3 * width) - 5, (2 * height) - 5), (image.Width, image.Height));
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                Assert.AreEqual(Sample(expected, x % width, y % height), Sample(image, x, y), $"{x}, {y}");
            }
        }
    }

    private static int AddReal(HeifTestFile file, bool heic)
    {
        if (!heic)
        {
            return file.AddItem("av01", [], file.AddData(Convert.FromBase64String(AvifFixtures.Common444)));
        }

        (byte[] configuration, byte[] data) = HevcTestData.Wrap(Convert.FromBase64String(HeicFixtures.Common444));
        return file.AddItem("hvc1", [file.AddProperty("hvcC", configuration)], file.AddData(data));
    }

    private static void AssertGrid(byte[] data, int columns, byte[] values, int decoded)
    {
        var decoder = new CountingDecoder();
        using RasterImage image = Decode(decoder, data);

        Assert.AreEqual(decoded, decoder.Decoded);
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                Assert.AreEqual(values[(y / Side * columns) + (x / Side)], Sample(image, x, y), $"{x}, {y}");
            }
        }
    }

    private static RasterImage Decode(CountingDecoder decoder, byte[] data)
    {
        using var request = DecodeRequest.Create(null, default);
        return decoder.Decode(data, request);
    }

    private static int Sample(RasterImage image, int x, int y)
    {
        return image.GetRowSpan(y)[x * image.PixelFormat.GetBytesPerPixel()];
    }

    /// <summary>Items of one gray value: the value, the width, the height, the megabytes that the coded size takes more, and the rows without damage.</summary>
    private sealed class CountingDecoder : HeifPictureDecoder
    {
        public override ImageFormat Format => ImageFormat.Avif;

        internal int Decoded { get; private set; }

        protected override bool IsCoded(uint type)
        {
            return type == IsoBmffReader.Code("av01"u8);
        }

        protected override bool IsKnownProperty(uint type)
        {
            return false;
        }

        protected override HeifPicture DecodeCoded(IsoBmffReader reader, IsoBmffItem item, byte[] data, Action<int, int, long> checkSize, HeifHost host)
        {
            int width = data[1];
            int height = data[2];
            int hidden = data.Length > 3 ? data[3] : 0;
            bool damaged = data.Length == 5;
            checkSize(width, height, (width * height) + (hidden * 1_000_000L));
            Decoded++;
            ushort[] samples = new ushort[width * height];
            samples.AsSpan().Fill(data[0]);
            return new HeifPicture
            {
                Width = width,
                Height = height,
                BitDepth = 8,
                ChromaBitDepth = 8,
                SubsamplingX = 0,
                SubsamplingY = 0,
                Planes = [new HeifPlane(samples, width, width, height)],
                Color = new HeifColor(1, 13, 1, true),
                Damage = damaged ? "The rest is missing." : null,
                IntactRows = damaged ? data[4] : height,
            };
        }
    }
}
