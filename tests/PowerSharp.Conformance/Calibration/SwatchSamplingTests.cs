// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Calibration;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Conformance.Calibration;

/// <summary>The sampling of color swatches and the candidates of tools/calibration (T04.09.02), on a synthetic PNG with known colors.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SwatchSamplingTests
{
    private const int Side = 12;

    [TestMethod]
    [Requirement("TR-CORE-005")]
    public void Sample_IsTheMedianOfNinePixels()
    {
        RgbaImage picture = Draw([(10, 20, 30)]);
        int middle = Side / 2;

        // Four of the nine pixels are wrong, one of them the middle.
        foreach ((int x, int y) in new[] { (middle, middle), (middle - 1, middle), (middle + 1, middle + 1), (middle, middle - 1) })
        {
            new byte[] { 255, 0, 255, 255 }.CopyTo(picture.Pixels, 4 * ((y * picture.Width) + x));
        }

        Assert.AreEqual(((byte)10, (byte)20, (byte)30), SwatchSampling.Sample(picture, middle, middle));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SwatchSampling.Sample(picture, 0, middle));
    }

    [TestMethod]
    [Requirement("TR-CORE-005")]
    public void Compare_FindsTheSpaceAndTheTieRuleOfThePicture()
    {
        // Half a tint of black: 0.5 in linear light is 187.5 of 255 in sRGB, which rounds to 188; in encoded components it is 127.5, an exact half.
        ColorSpec tint = ColorSpec.FromSrgb(0, 0, 0).AddTransform(ColorTransform.Tint(Ratio.FromPercent(50)));
        IReadOnlyList<SwatchError> linear = Compare(tint, (188, 188, 188));
        IReadOnlyList<SwatchError> down = Compare(tint, (127, 127, 127));
        IReadOnlyList<SwatchError> up = Compare(tint, (128, 128, 128));

        Assert.HasCount(6, linear);
        Assert.IsTrue(linear.All(static error => (error.Space == CandidateSpace.Linear) == (error.Largest == 0)));
        Assert.AreEqual((CandidateSpace.Encoded, CandidateTie.Down), Equal(down).Single());
        CollectionAssert.AreEqual(new[] { (CandidateSpace.Encoded, CandidateTie.Up), (CandidateSpace.Encoded, CandidateTie.Even) }, Equal(up));
    }

    [TestMethod]
    [Requirement("TR-CORE-005")]
    public void Compare_HasOneSpaceForTheOtherTransforms()
    {
        var plain = ColorSpec.FromSrgb(10, 200, 30);
        IReadOnlyList<SwatchError> errors = Compare(plain, (12, 200, 29));

        Assert.IsTrue(errors.All(static error => error.Space == CandidateSpace.Fixed && error.Difference == (-2, 0, 1) && error.Largest == 2));
    }

    [TestMethod]
    [Requirement("TR-CORE-005")]
    public void Csv_HasTheErrorOfEveryChannel()
    {
        ColorSpec shade = ColorSpec.FromSrgb(200, 100, 50).AddTransform(ColorTransform.Shade(Ratio.FromPercent(50)));
        IReadOnlyList<SwatchError> errors = Compare(shade, (100, 51, 25));
        string[] lines = SwatchSampling.ToCsv(errors).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.HasCount(7, lines);
        Assert.AreEqual("swatch,base,transforms,space,tie,sampled,resolved,red,green,blue", lines[0]);
        Assert.AreEqual("s,C86432,shade=50000,Encoded,Up,643319,643219,0,-1,0", lines[4]);
        Assert.Contains("shade | Encoded | Up | 1 | 0 | 0 | 1", SwatchSampling.Summary(errors));
    }

    private static (CandidateSpace Space, CandidateTie Tie)[] Equal(IReadOnlyList<SwatchError> errors)
    {
        return [.. errors.Where(static error => error.Largest == 0).Select(static error => (error.Space, error.Tie))];
    }

    // The swatch stands second in the picture, which goes through the PNG codec.
    private static IReadOnlyList<SwatchError> Compare(ColorSpec color, (byte R, byte G, byte B) drawn)
    {
        RgbaImage picture = TestPng.Read(TestPng.Write(Draw([(255, 0, 0), drawn])));
        return SwatchSampling.Compare(picture, [new Swatch("s", color, Side + (Side / 2), Side / 2)]);
    }

    private static RgbaImage Draw((byte R, byte G, byte B)[] colors)
    {
        var picture = new RgbaImage(colors.Length * Side, Side);
        for (int i = 0; i < picture.Width * Side; i++)
        {
            (byte r, byte g, byte b) = colors[i % picture.Width / Side];
            new byte[] { r, g, b, 255 }.CopyTo(picture.Pixels, 4 * i);
        }

        return picture;
    }
}
