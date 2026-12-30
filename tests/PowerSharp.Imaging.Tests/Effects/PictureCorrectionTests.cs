// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Imaging.Effects;
using PowerSharp.Imaging.Processing;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Effects;

/// <summary>
/// The picture corrections (T10.13.01). The tables hold what PowerPoint 16.0 build 20729 for Windows made of the test picture of <c>eng/windows/office/New-PictureCorrections.ps1</c>;
/// <c>docs/research/picture-corrections.md</c> has the scores of the whole pictures.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-170")]
[Requirement("FR-FMT-172")]
public sealed class PictureCorrectionTests
{
    private static RasterImage Image(int width, params byte[] pixels)
    {
        var image = RasterImage.Create(width, pixels.Length / 4 / width, PixelFormat.Rgba32);
        for (int y = 0; y < image.Height; y++)
        {
            pixels.AsSpan(4 * width * y, 4 * width).CopyTo(image.GetRowSpan(y));
        }

        return image;
    }

    private static byte[] Bytes(RasterImage image)
    {
        using (image)
        {
            byte[] bytes = new byte[4 * image.Width * image.Height];
            for (int y = 0; y < image.Height; y++)
            {
                image.GetRowSpan(y)[..(4 * image.Width)].CopyTo(bytes.AsSpan(4 * image.Width * y));
            }

            return bytes;
        }
    }

    // A gradient with color, and with an alpha that is not opaque everywhere.
    private static byte[] Ramp(int width, int height)
    {
        byte[] pixels = new byte[4 * width * height];
        for (int i = 0; i < width * height; i++)
        {
            pixels[4 * i] = (byte)(i * 7);
            pixels[(4 * i) + 1] = (byte)(255 - (i * 3));
            pixels[(4 * i) + 2] = (byte)(i * 13);
            pixels[(4 * i) + 3] = (byte)(i % 3 == 0 ? 128 : 255);
        }

        return pixels;
    }

    // The 18 grays 0, 15, 30 and so on up to 255.
    private static RasterImage Grays()
    {
        return Image(18, [.. Enumerable.Range(0, 18).SelectMany(static i => new byte[] { (byte)(15 * i), (byte)(15 * i), (byte)(15 * i), 255 })]);
    }

    // The lower third of the test picture; what lies above it does not reach row 150.
    private static byte[] TestPicture(int x, int y)
    {
        return x < 135
            ? [(byte)(x < 67 ? 0 : 255), (byte)(x < 67 ? 0 : 255), (byte)(x < 67 ? 0 : 255), 255]
            : [(byte)((x * 7) + (y * 3)), (byte)((x * 3) + (y * 11)), (byte)(x * y), 255];
    }

    private static void AssertNear(IEnumerable<int> expected, IEnumerable<byte> actual, int tolerance)
    {
        int[] theirs = [.. expected];
        byte[] ours = [.. actual];
        Assert.HasCount(theirs.Length, ours);
        for (int i = 0; i < ours.Length; i++)
        {
            Assert.IsLessThanOrEqualTo(tolerance, Math.Abs(theirs[i] - ours[i]), $"{i}: {string.Join(' ', ours)} for {string.Join(' ', theirs)}");
        }
    }

    [TestMethod]
    public void NeutralValues_ChangeNothing()
    {
        byte[] pixels = Ramp(9, 7);
        using RasterImage image = Image(9, pixels);

        CollectionAssert.AreEqual(pixels, Bytes(PictureCorrections.AdjustBrightnessContrast(image, 0, 0)));
        CollectionAssert.AreEqual(pixels, Bytes(PictureCorrections.AdjustSaturation(image, 1)));
        CollectionAssert.AreEqual(pixels, Bytes(PictureCorrections.AdjustTemperature(image, PictureCorrections.NeutralTemperature)));
        CollectionAssert.AreEqual(pixels, Bytes(PictureCorrections.SharpenSoften(image, 0)));
        CollectionAssert.AreEqual(pixels, Bytes(PixelConverter.Convert(image, PixelFormat.Rgba32)), "The source has changed.");
    }

    // Every 15th value from 0 to 255.
    [TestMethod]
    [DataRow(-1, 0, new[] { 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8 })]
    [DataRow(-0.5, 0, new[] { 0, 6, 12, 18, 24, 30, 35, 41, 47, 53, 59, 67, 76, 86, 96, 107, 117, 128 })]
    [DataRow(-0.2, 0, new[] { 0, 11, 21, 32, 43, 53, 64, 75, 86, 99, 112, 125, 138, 151, 164, 177, 191, 204 })]
    [DataRow(0.2, 0, new[] { 0, 21, 43, 64, 86, 107, 125, 142, 160, 177, 194, 211, 228, 245, 255, 255, 255, 255 })]
    [DataRow(0.5, 0, new[] { 0, 42, 85, 127, 154, 178, 201, 223, 244, 255, 255, 255, 255, 255, 255, 255, 255, 255 })]
    [DataRow(1, 0, new[] { 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255 })]
    [DataRow(0, -1, new[] { 127, 127, 127, 127, 127, 127, 127, 127, 127, 128, 128, 128, 128, 128, 128, 128, 128, 128 })]
    [DataRow(0, -0.5, new[] { 0, 50, 70, 83, 93, 102, 110, 117, 124, 131, 138, 145, 153, 162, 172, 185, 205, 255 })]
    [DataRow(0, -0.2, new[] { 0, 21, 40, 58, 73, 86, 99, 111, 122, 133, 144, 156, 169, 182, 197, 215, 234, 255 })]
    [DataRow(0, 0.2, new[] { 0, 11, 22, 34, 47, 62, 79, 98, 118, 137, 157, 176, 193, 208, 221, 233, 244, 255 })]
    [DataRow(0, 0.5, new[] { 0, 3, 6, 12, 22, 36, 55, 81, 111, 144, 174, 200, 219, 233, 243, 249, 252, 255 })]
    [DataRow(0, 1, new[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 255, 255, 255, 255, 255, 255, 255, 255, 255 })]
    public void BrightnessAndContrast_AreThoseOfPowerPoint(double brightness, double contrast, int[] expected)
    {
        using RasterImage image = Grays();

        byte[] actual = Bytes(PictureCorrections.AdjustBrightnessContrast(image, brightness, contrast));

        AssertNear(expected, Enumerable.Range(0, 18).Select(i => actual[4 * i]), 1);
    }

    [TestMethod]
    [DataRow(0, new[] { 57, 57, 57, 129, 129, 129, 106, 106, 106, 161, 161, 161, 138, 138, 138, 113, 113, 113, 170, 170, 170, 177, 177, 177, 191, 191, 191, 127, 127, 127 })]
    [DataRow(0.33, new[] { 68, 57, 46, 153, 121, 105, 90, 122, 100, 164, 175, 147, 101, 175, 143, 121, 90, 136, 196, 144, 185, 154, 164, 200, 211, 170, 170, 169, 85, 169 })]
    [DataRow(0.66, new[] { 79, 58, 35, 177, 114, 81, 74, 138, 94, 167, 188, 134, 64, 212, 147, 130, 66, 160, 223, 117, 200, 130, 151, 224, 232, 149, 149, 211, 43, 211 })]
    [DataRow(2, new[] { 100, 58, 14, 225, 99, 33, 35, 177, 79, 175, 223, 99, 24, 252, 152, 145, 23, 203, 252, 88, 217, 103, 136, 251, 254, 127, 127, 254, 0, 254 })]
    [DataRow(4, new[] { 107, 59, 7, 239, 94, 19, 19, 193, 73, 178, 237, 85, 22, 254, 152, 148, 12, 214, 254, 86, 218, 101, 135, 253, 255, 126, 126, 254, 0, 254 })]
    public void Saturation_IsThatOfPowerPoint(double saturation, int[] expected)
    {
        using RasterImage image = Image(
            10,
            [
                90, 58, 24, 255, 202, 106, 56, 255, 58, 154, 88, 255, 170, 202, 120, 255, 26, 250, 152, 255,
                138, 42, 184, 255, 250, 90, 216, 255, 106, 138, 248, 255, 254, 127, 127, 255, 254, 0, 254, 255,
            ]);

        byte[] actual = Bytes(PictureCorrections.AdjustSaturation(image, saturation));

        AssertNear(expected, actual.Where(static (_, i) => i % 4 != 3), 0);
    }

    // Every 15th value from 0 to 255 of one channel; the other channels have no part in it.
    [TestMethod]
    [DataRow(4700, 0, new[] { 0, 13, 26, 40, 53, 66, 79, 92, 106, 121, 135, 149, 163, 178, 192, 206, 221, 235 })]
    [DataRow(4700, 1, new[] { 0, 15, 31, 46, 61, 77, 92, 107, 122, 138, 153, 168, 183, 198, 213, 228, 243, 255 })]
    [DataRow(4700, 2, new[] { 0, 19, 38, 57, 76, 95, 112, 129, 146, 162, 178, 195, 211, 227, 243, 255, 255, 255 })]
    [DataRow(5300, 0, new[] { 0, 14, 28, 42, 55, 69, 83, 97, 112, 126, 141, 155, 170, 185, 199, 214, 228, 243 })]
    [DataRow(5300, 1, new[] { 0, 15, 30, 46, 61, 76, 91, 106, 121, 136, 151, 167, 182, 197, 212, 227, 242, 255 })]
    [DataRow(5300, 2, new[] { 0, 17, 34, 52, 69, 86, 103, 119, 135, 151, 166, 182, 198, 214, 229, 245, 255, 255 })]
    [DataRow(5900, 0, new[] { 0, 14, 29, 43, 58, 72, 87, 101, 116, 131, 146, 161, 175, 190, 205, 220, 235, 250 })]
    [DataRow(5900, 1, new[] { 0, 15, 30, 45, 60, 75, 90, 105, 121, 136, 151, 166, 181, 196, 211, 226, 241, 255 })]
    [DataRow(5900, 2, new[] { 0, 16, 32, 48, 64, 80, 96, 111, 126, 142, 157, 173, 188, 203, 219, 234, 249, 255 })]
    [DataRow(7200, 0, new[] { 0, 16, 31, 47, 62, 78, 93, 108, 124, 139, 154, 169, 184, 200, 215, 230, 245, 255 })]
    [DataRow(7200, 1, new[] { 0, 15, 30, 45, 60, 75, 90, 105, 120, 135, 150, 165, 179, 194, 209, 224, 239, 254 })]
    [DataRow(7200, 2, new[] { 0, 14, 28, 43, 57, 71, 85, 99, 114, 129, 143, 158, 173, 187, 202, 217, 232, 246 })]
    [DataRow(8800, 0, new[] { 0, 16, 33, 49, 66, 82, 99, 114, 130, 146, 161, 177, 192, 208, 223, 239, 254, 255 })]
    [DataRow(8800, 1, new[] { 0, 15, 30, 45, 59, 74, 89, 104, 119, 134, 149, 164, 179, 194, 209, 224, 239, 254 })]
    [DataRow(8800, 2, new[] { 0, 13, 26, 39, 52, 65, 77, 90, 104, 118, 133, 147, 161, 175, 189, 203, 218, 232 })]
    [DataRow(11200, 0, new[] { 0, 17, 35, 52, 70, 87, 104, 120, 136, 152, 168, 184, 200, 215, 231, 247, 255, 255 })]
    [DataRow(11200, 1, new[] { 0, 15, 30, 44, 59, 74, 89, 104, 119, 134, 149, 164, 178, 193, 208, 223, 238, 253 })]
    [DataRow(11200, 2, new[] { 0, 12, 24, 36, 47, 59, 71, 83, 96, 109, 123, 137, 150, 164, 178, 192, 205, 219 })]
    public void Temperature_IsThatOfPowerPoint(int kelvin, int channel, int[] expected)
    {
        using RasterImage image = Grays();

        byte[] actual = Bytes(PictureCorrections.AdjustTemperature(image, kelvin));

        AssertNear(expected, Enumerable.Range(0, 18).Select(i => actual[(4 * i) + channel]), 2);
    }

    [TestMethod]
    public void Temperature_MakesAPictureBluerBelowTheNeutralOne_AndMoreOrangeAbove()
    {
        using RasterImage image = Image(1, 128, 128, 128, 255);

        byte[] cool = Bytes(PictureCorrections.AdjustTemperature(image, 4700));
        byte[] warm = Bytes(PictureCorrections.AdjustTemperature(image, 11200));

        Assert.IsTrue(cool[0] < cool[1] && cool[1] < cool[2], string.Join(' ', cool));
        Assert.IsTrue(warm[0] > warm[1] && warm[1] > warm[2], string.Join(' ', warm));
        for (int kelvin = PictureCorrections.MinTemperature; kelvin <= PictureCorrections.MaxTemperature; kelvin += 500)
        {
            using RasterImage dark = Image(1, 0, 0, 0, 9);
            CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 9 }, Bytes(PictureCorrections.AdjustTemperature(dark, kelvin)));
        }
    }

    // Row 150 of the test picture: red at the edge between black and white, and nine pixels of the detail.
    [TestMethod]
    [DataRow(-1, new[] { 0, 1, 7, 32, 90, 165, 223, 248, 254, 255 }, new[] { 34, 82, 130, 48, 88, 133, 62, 94, 124, 76, 100, 129, 90, 106, 121, 104, 112, 126, 118, 118, 123, 132, 124, 129, 146, 130, 126 })]
    [DataRow(-0.5, new[] { 0, 0, 0, 3, 57, 198, 252, 255, 255, 255 }, new[] { 34, 82, 129, 48, 88, 159, 62, 94, 101, 76, 100, 131, 90, 106, 113, 104, 112, 125, 118, 118, 126, 132, 124, 155, 146, 130, 109 })]
    [DataRow(-0.2, new[] { 0, 0, 0, 0, 7, 248, 255, 255, 255, 255 }, new[] { 34, 82, 178, 48, 88, 222, 62, 94, 39, 76, 100, 83, 90, 106, 112, 104, 112, 149, 118, 118, 186, 132, 124, 230, 146, 130, 47 })]
    [DataRow(0.2, new[] { 0, 0, 0, 0, 0, 255, 255, 255, 255, 255 }, new[] { 34, 82, 192, 48, 88, 236, 62, 94, 24, 76, 100, 68, 90, 106, 112, 104, 112, 156, 118, 118, 200, 132, 124, 244, 146, 130, 32 })]
    [DataRow(0.5, new[] { 0, 0, 0, 0, 0, 255, 255, 255, 255, 255 }, new[] { 40, 88, 198, 57, 97, 245, 53, 85, 15, 70, 94, 62, 90, 106, 112, 105, 113, 157, 126, 127, 208, 144, 136, 255, 137, 121, 23 })]
    [DataRow(1, new[] { 0, 0, 0, 0, 0, 255, 255, 255, 255, 255 }, new[] { 46, 94, 204, 80, 120, 255, 31, 63, 0, 65, 89, 57, 90, 106, 112, 107, 115, 159, 136, 136, 218, 171, 163, 255, 119, 103, 5 })]
    public void Sharpness_IsThatOfPowerPoint(double amount, int[] edge, int[] detail)
    {
        using RasterImage image = Image(270, [.. Enumerable.Range(0, 270 * 180).SelectMany(static i => TestPicture(i % 270, i / 270))]);

        byte[] row = Bytes(PictureCorrections.SharpenSoften(image, amount)).AsSpan(4 * 270 * 150, 4 * 270).ToArray();

        AssertNear(edge, Enumerable.Range(62, 10).Select(x => row[4 * x]), 1);
        AssertNear(detail, Enumerable.Range(0, 27).Select(i => row[(4 * (160 + (i / 3 * 2))) + (i % 3)]), 1);
    }

    /// <summary>A change of a hundredth moves no value by more than a few steps, also between the values that were measured.</summary>
    [TestMethod]
    public void BrightnessAndContrast_AreSteadyAndRising()
    {
        using RasterImage image = Grays();
        byte[]? before = null;
        for (int i = -99; i <= 99; i++)
        {
            byte[] bright = Bytes(PictureCorrections.AdjustBrightnessContrast(image, i / 100.0, 0));
            byte[] contrast = Bytes(PictureCorrections.AdjustBrightnessContrast(image, 0, i / 100.0));
            for (int value = 1; value < 18; value++)
            {
                Assert.IsGreaterThanOrEqualTo(bright[4 * (value - 1)], bright[4 * value], $"brightness {i}");
                Assert.IsGreaterThanOrEqualTo(contrast[4 * (value - 1)], contrast[4 * value], $"contrast {i}");
            }

            if (before is not null && i is > -99 and < 60)
            {
                AssertNear(before.Select(static value => (int)value), bright, 10);
            }

            before = bright;
        }
    }

    [TestMethod]
    public void TheColorOfTransparentPixels_DoesNotBleed()
    {
        using RasterImage image = Image(3, 255, 0, 0, 0, 10, 20, 30, 255, 10, 20, 30, 255);

        byte[] soft = Bytes(PictureCorrections.SharpenSoften(image, -1));

        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 0, 10, 20, 30, 255, 10, 20, 30, 255 }, soft);
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(1, 4)]
    [DataRow(4, 1)]
    [DataRow(2, 2)]
    public void APlainPicture_StaysAsItIs_AtEverySize(int width, int height)
    {
        byte[] pixels = [.. Enumerable.Range(0, width * height).SelectMany(static _ => new byte[] { 90, 60, 30, 255 })];
        using RasterImage image = Image(width, pixels);

        CollectionAssert.AreEqual(pixels, Bytes(PictureCorrections.SharpenSoften(image, 1)));
        CollectionAssert.AreEqual(pixels, Bytes(PictureCorrections.SharpenSoften(image, -1)));
    }

    /// <summary>The bytes of every correction are the same on every machine.</summary>
    [TestMethod]
    public void TheResults_AreFixed()
    {
        using RasterImage image = Image(16, Ramp(16, 16));
        byte[] all =
        [
            .. Bytes(PictureCorrections.AdjustBrightnessContrast(image, 0.13, -0.37)),
            .. Bytes(PictureCorrections.AdjustSaturation(image, 1.7)),
            .. Bytes(PictureCorrections.AdjustTemperature(image, 3100)),
            .. Bytes(PictureCorrections.AdjustTemperature(image, 9700)),
            .. Bytes(PictureCorrections.SharpenSoften(image, 0.6)),
        ];

        Assert.AreEqual("155678FF24AD6C52DE23CA7ECB117FB501C8A5E0F9333EA9A9619B587AF5B908", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(all)));
    }

    [TestMethod]
    public void ValuesOutsideTheRanges_AreRefused()
    {
        using RasterImage image = Image(1, 1, 2, 3, 4);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PictureCorrections.AdjustBrightnessContrast(image, 1.1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PictureCorrections.AdjustBrightnessContrast(image, 0, double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PictureCorrections.AdjustSaturation(image, 4.1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PictureCorrections.AdjustTemperature(image, 1499));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PictureCorrections.SharpenSoften(image, -1.1));
        Assert.ThrowsExactly<ArgumentNullException>(static () => PictureCorrections.AdjustSaturation(null!, 1));
    }
}
