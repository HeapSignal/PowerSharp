// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Imaging.Svg;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Imaging.Svg.Filters;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// The primitives feConvolveMatrix, feDisplacementMap, feDiffuseLighting, feSpecularLighting and feTurbulence (spec 14 section 6.9.10, FR-IMG-520), with values computed by hand
/// from Filter Effects Module Level 1. How they look is compared by the W3C suite (SvgSuiteTests).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-520")]
public sealed class SvgFilterPrimitiveTests
{
    private const float Delta = 1e-5f;

    [TestMethod]
    public void Convolve_TurnsTheMatrixByHalfATurn()
    {
        // The first element belongs to the pixel at the right below: a single 1 there copies that pixel.
        FilterImage source = Alphas(3, 3, 1, 2, 3, 4, 5, 6, 7, 8, 9);
        FilterImage result = Run("<feConvolveMatrix kernelMatrix=\"1 0 0  0 0 0  0 0 0\" edgeMode=\"none\"/>", source);
        AssertAlphas(result, 5, 6, 0, 8, 9, 0, 0, 0, 0);
    }

    [TestMethod]
    [DataRow("duplicate", new float[] { 1, 1, 2, 3 })]
    [DataRow("wrap", new float[] { 4, 1, 2, 3 })]
    [DataRow("none", new float[] { 0, 1, 2, 3 })]
    [DataRow("", new float[] { 1, 1, 2, 3 })]
    public void Convolve_TakesPixelsBeyondTheEdgeFromTheMode(string mode, float[] expected)
    {
        // The last of three elements lies on the pixel to the left.
        FilterImage result = Run($"<feConvolveMatrix order=\"3 1\" kernelMatrix=\"0 0 1\" edgeMode=\"{mode}\"/>", Alphas(4, 1, 1, 2, 3, 4));
        AssertAlphas(result, expected);
    }

    [TestMethod]
    public void Convolve_DividesByTheSumOrTheDivisor()
    {
        FilterImage source = Alphas(3, 1, 3, 3, 6);
        AssertAlphas(Run("<feConvolveMatrix order=\"3 1\" kernelMatrix=\"1 1 1\"/>", source), 3, 4, 5);
        AssertAlphas(Run("<feConvolveMatrix order=\"3 1\" kernelMatrix=\"1 1 1\" divisor=\"6\"/>", source), 1.5f, 2, 2.5f);

        // A sum of 0 divides by 1.
        AssertAlphas(Run("<feConvolveMatrix order=\"3 1\" kernelMatrix=\"1 0 -1\"/>", source), 0, 3, 3);
    }

    [TestMethod]
    public void Convolve_BiasShiftsTheColorsAndLeavesTheAlpha()
    {
        FilterImage source = Image(1, 1, 0.1f, 0.2f, 0.3f, 0.6f);
        FilterImage result = Run("<feConvolveMatrix order=\"1\" kernelMatrix=\"1\" bias=\"0.5\"/>", source);
        AssertPixel(result, 0, 0, 0.4f, 0.5f, 0.6f, 0.6f);
    }

    [TestMethod]
    public void Convolve_PreserveAlpha_WorksOnColorsWithoutAlpha()
    {
        // Colors of 1 and 0.5 with alphas of 0.5 and 1: their mean of 0.75 takes the alpha of the pixel.
        FilterImage source = Image(2, 1, 0.5f, 0, 0, 0.5f, 0.5f, 0, 0, 1);
        FilterImage result = Run("<feConvolveMatrix order=\"2 1\" targetX=\"0\" kernelMatrix=\"1 1\" preserveAlpha=\"true\" edgeMode=\"wrap\"/>", source);
        AssertPixel(result, 0, 0, 0.375f, 0, 0, 0.5f);
        AssertPixel(result, 1, 0, 0.75f, 0, 0, 1);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("kernelMatrix=\"1 2 3\"")]
    [DataRow("order=\"0\" kernelMatrix=\"\"")]
    [DataRow("order=\"1.5 2\" kernelMatrix=\"1 2 3\"")]
    [DataRow("order=\"3 1\" kernelMatrix=\"1 2 3\" targetX=\"3\"")]
    [DataRow("order=\"3 1\" kernelMatrix=\"1 2 3\" targetY=\"-1\"")]
    public void Convolve_InvalidAttributes_PassTheInputThrough(string attributes)
    {
        FilterImage source = Alphas(3, 1, 3, 1, 6);
        AssertAlphas(Run($"<feConvolveMatrix {attributes}/>", source), 3, 1, 6);
    }

    [TestMethod]
    public void Convolve_KernelUnit_IsAPixelOfTheViewportOrTheGivenLength()
    {
        FilterImage source = Alphas(6, 1, 1, 2, 3, 4, 5, 6);
        const string Matrix = "<feConvolveMatrix order=\"3 1\" kernelMatrix=\"1 0 0\" edgeMode=\"none\"";
        AssertAlphas(Run(Matrix + "/>", source), 2, 3, 4, 5, 6, 0);
        AssertAlphas(Run(Matrix + "/>", source, Frame(source) with { KernelUnitX = 2, KernelUnitY = 2 }), 3, 4, 5, 6, 0, 0);
        AssertAlphas(Run(Matrix + " kernelUnitLength=\"3\"/>", source), 4, 5, 6, 0, 0, 0);

        // Between two pixels both count.
        AssertAlphas(Run(Matrix + " kernelUnitLength=\"1.5\"/>", source), 2.5f, 3.5f, 4.5f, 5.5f, 3, 0);
    }

    [TestMethod]
    public void Displacement_MovesByTheComponentsOfTheMap()
    {
        // The map is 1 in red and 0.5 in green: 4 × (1 − 0.5) = 2 pixels along x and none along y.
        FilterImage source = Alphas(5, 1, 1, 2, 3, 4, 5);
        FilterImage result = Run("<feFlood flood-color=\"rgb(100%,50%,0%)\" result=\"m\"/><feDisplacementMap in=\"SourceGraphic\" in2=\"m\" scale=\"4\" xChannelSelector=\"R\" yChannelSelector=\"G\"/>", source);
        AssertAlphas(result, 3, 4, 5, 0, 0);

        // The default is the alpha: 1 along both axes, which leaves a single row.
        AssertAlphas(Run("<feFlood flood-color=\"red\" result=\"m\"/><feDisplacementMap in=\"SourceGraphic\" in2=\"m\" scale=\"4\"/>", source), 0, 0, 0, 0, 0);

        // A map without color moves by −0.5, also where it is transparent.
        AssertAlphas(Run("<feFlood flood-opacity=\"0\" result=\"m\"/><feDisplacementMap in=\"SourceGraphic\" in2=\"m\" scale=\"2\" xChannelSelector=\"R\" yChannelSelector=\"R\"/>", Alphas(1, 3, 1, 2, 3)), 0, 0, 0);
        AssertAlphas(Run("<feFlood result=\"m\"/><feDisplacementMap in=\"SourceGraphic\" in2=\"m\" scale=\"0\"/>", source), 1, 2, 3, 4, 5);
    }

    [TestMethod]
    public void DiffuseLighting_OfAFlatSurface_IsTheAngleOfTheLight()
    {
        FilterImage flat = Alphas(2, 2, 1, 1, 1, 1);
        const string Open = "<feDiffuseLighting diffuseConstant=\"0.8\" lighting-color=\"rgb(100%,50%,0%)\">";
        AssertPixel(Run(Open + "<feDistantLight azimuth=\"40\" elevation=\"90\"/></feDiffuseLighting>", flat), 1, 1, 0.8f, 0.4f, 0, 1, 0.002f);
        AssertPixel(Run(Open + "<feDistantLight azimuth=\"40\" elevation=\"30\"/></feDiffuseLighting>", flat), 0, 1, 0.4f, 0.2f, 0, 1, 0.002f);
        AssertPixel(Run(Open + "<feDistantLight elevation=\"270\"/></feDiffuseLighting>", flat), 0, 0, 0, 0, 0, 1);

        // Without a light nothing is drawn.
        AssertPixel(Run(Open + "</feDiffuseLighting>", flat), 0, 0, 0, 0, 0, 0);
    }

    [TestMethod]
    public void DiffuseLighting_TakesTheNormalFromTheSobelOperator()
    {
        // The alpha rises by 0.1 from pixel to pixel along x, and the surface by 10 times that. The normal of the middle pixel is (−1/4 × 8 × 10 × 0.1, 0, 1): the operator of the
        // standard sums four weights over two pixels and divides by four. At the left edge it takes 1/2 of four weights over one pixel, which is the same slope.
        float[] rows = [0.1f, 0.2f, 0.3f, 0.1f, 0.2f, 0.3f, 0.1f, 0.2f, 0.3f];
        FilterImage source = Alphas(3, 3, [.. rows.Select(static value => value * 10)]);
        FilterImage result = Run("<feDiffuseLighting surfaceScale=\"10\" lighting-color=\"white\"><feDistantLight azimuth=\"180\" elevation=\"0\"/></feDiffuseLighting>", source);
        float expected = (float)(2 / Math.Sqrt(5));
        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < 3; x++)
            {
                AssertPixel(result, x, y, expected, expected, expected, 1);
            }
        }
    }

    [TestMethod]
    public void SpecularLighting_ShinesWhereTheSurfaceFacesTheMiddleOfEyeAndLight()
    {
        FilterImage flat = Alphas(1, 1, 1);

        // The light stands 30 degrees above the horizon, so the middle is 30 degrees off the vertical: cos(30°)⁴ = 9/16.
        FilterImage result = Run("<feSpecularLighting specularConstant=\"1\" specularExponent=\"4\" lighting-color=\"rgb(100%,50%,0%)\"><feDistantLight elevation=\"30\"/></feSpecularLighting>", flat);
        AssertPixel(result, 0, 0, 0.5625f, 0.28125f, 0, 0.5625f, 0.002f);
    }

    [TestMethod]
    public void PointAndSpotLight_StandInUserSpace()
    {
        // The pixel lies at (0.5, 0.5, 1) and the light 3 to the right and 4 above: the cosine is 4/5.
        FilterImage flat = Alphas(1, 1, 10);
        AssertPixel(Run("<feDiffuseLighting><fePointLight x=\"3.5\" y=\"0.5\" z=\"5\"/></feDiffuseLighting>", flat), 0, 0, 0.8f, 0.8f, 0.8f, 1);

        // A spot light that points straight down is seen under the same angle: 4/5 × (4/5)².
        const string Spot = "<feDiffuseLighting><feSpotLight x=\"3.5\" y=\"0.5\" z=\"5\" pointsAtX=\"3.5\" pointsAtY=\"0.5\" pointsAtZ=\"0\" specularExponent=\"2\"";
        AssertPixel(Run(Spot + "/></feDiffuseLighting>", flat), 0, 0, 0.512f, 0.512f, 0.512f, 1);
        AssertPixel(Run(Spot + " limitingConeAngle=\"30\"/></feDiffuseLighting>", flat), 0, 0, 0, 0, 0, 1);
        AssertPixel(Run(Spot + " limitingConeAngle=\"45\"/></feDiffuseLighting>", flat), 0, 0, 0.512f, 0.512f, 0.512f, 1);
    }

    [TestMethod]
    public void Turbulence_GivesTheNumbersOfTheReferenceAlgorithm()
    {
        // Computed with the algorithm of the standard, written a second time, at the user space point (3, 2): the noise of a pixel is that of its left upper corner.
        var source = new FilterImage(8, 8);
        AssertStraight(Run("<feTurbulence type=\"fractalNoise\" baseFrequency=\"0.13 0.07\" numOctaves=\"3\"/>", source), 3, 2, 0.620253, 0.28404, 0.570177, 0.497268);
        AssertStraight(Run("<feTurbulence baseFrequency=\"0.13 0.07\" numOctaves=\"2\" seed=\"5\"/>", source), 3, 2, 0.671681, 0.30067, 0.477758, 0.145595);
    }

    [TestMethod]
    public void Turbulence_WithoutAFrequencyOrOctaves_IsEven()
    {
        var source = new FilterImage(2, 2);
        AssertStraight(Run("<feTurbulence type=\"fractalNoise\"/>", source), 1, 1, 0.5, 0.5, 0.5, 0.5);
        AssertPixel(Run("<feTurbulence/>", source), 1, 1, 0, 0, 0, 0);
        AssertPixel(Run("<feTurbulence baseFrequency=\"0.3\" numOctaves=\"0\"/>", source), 1, 1, 0, 0, 0, 0);
        AssertPixel(Run("<feTurbulence baseFrequency=\"-1\"/>", source), 1, 1, 0, 0, 0, 0);
    }

    [TestMethod]
    [DataRow("1e30")]
    [DataRow("1e300")]
    public void Turbulence_AbsurdNumbers_GiveNumbers(string frequency)
    {
        FilterImage result = Run($"<feTurbulence type=\"fractalNoise\" baseFrequency=\"{frequency}\" numOctaves=\"1e9\" seed=\"-1e300\" stitchTiles=\"stitch\"/>", new FilterImage(4, 4));
        Assert.IsTrue(result.Pixels.All(static value => value is >= 0 and <= 1));
    }

    [TestMethod]
    public void Turbulence_Stitched_FitsAtTheEdges()
    {
        // The first column of the tile and the one after its last are neighbours of the same lattice cell: the step over the edge is no larger than one inside.
        var source = new FilterImage(64, 8);
        FilterImage result = Run("<feTurbulence type=\"fractalNoise\" baseFrequency=\"0.05\" stitchTiles=\"stitch\"/>", source);
        FilterImage loose = Run("<feTurbulence type=\"fractalNoise\" baseFrequency=\"0.05\"/>", source);
        Assert.IsLessThan(0.03, Jump(result));
        Assert.IsGreaterThan(0.03, Jump(loose));

        static double Jump(FilterImage image)
        {
            double sum = 0;
            for (int y = 0; y < image.Height; y++)
            {
                sum += Math.Abs(image.Pixels[(y * image.Width * 4) + 3] - image.Pixels[(((y + 1) * image.Width) - 1) * 4 + 3]);
            }

            return sum / image.Height;
        }
    }

    [TestMethod]
    public void Work_CountsWhatAPixelCosts()
    {
        Assert.AreEqual(1, Graph("<feOffset/>").Work);
        Assert.AreEqual(5, Graph("<feTurbulence numOctaves=\"4\"/>").Work);
        Assert.AreEqual(17, Graph("<feTurbulence numOctaves=\"1e9\"/>").Work);
        Assert.AreEqual(3, Graph("<feDiffuseLighting/>").Work);
        Assert.AreEqual(9, Graph($"<feConvolveMatrix order=\"8\" kernelMatrix=\"{string.Join(' ', Enumerable.Repeat("1", 64))}\"/>").Work);
    }

    [TestMethod]
    public void Inputs_OfTheElement_ComeFromTheCaller()
    {
        FilterImage source = Alphas(1, 1, 10);
        FilterImage paint = Image(1, 1, 0.25f, 0.5f, 0, 1);
        FilterImage Evaluate(string input)
        {
            return Graph($"<feOffset in=\"{input}\"/>").Evaluate(source, Frame(source), null, kind => kind is FilterInputKind.StrokePaint or FilterInputKind.BackgroundImage ? paint : null, CancellationToken.None);
        }

        AssertPixel(Evaluate("StrokePaint"), 0, 0, 0.25f, 0.5f, 0, 1);
        AssertPixel(Evaluate("BackgroundImage"), 0, 0, 0.25f, 0.5f, 0, 1);
        AssertPixel(Evaluate("BackgroundAlpha"), 0, 0, 0, 0, 0, 1);
        AssertPixel(Evaluate("FillPaint"), 0, 0, 0, 0, 0, 0);
    }

    private static SvgFilterGraph Graph(string primitives)
    {
        var document = SvgDocument.Load(
            Encoding.UTF8.GetBytes($"<svg xmlns=\"http://www.w3.org/2000/svg\"><filter id=\"f\" color-interpolation-filters=\"sRGB\">{primitives}</filter></svg>"),
            new SvgLoadOptions(),
            CancellationToken.None);
        return SvgFilterGraph.Create(document.GetElementById("f")!, Cascade.Create(document, new DiagnosticsReporter(DiagnosticsSinks.Null), new CancellationCheckpoint(CancellationToken.None)));
    }

    private static FilterFrame Frame(FilterImage source)
    {
        return new FilterFrame(0, 0, source.Width, source.Height, source.Width, source.Height, null, false, 100, 100);
    }

    private static FilterImage Run(string primitives, FilterImage source, FilterFrame? frame = null)
    {
        return Graph(primitives).Evaluate(source, frame ?? Frame(source), CancellationToken.None);
    }

    private static FilterImage Image(int width, int height, params float[] samples)
    {
        var image = new FilterImage(width, height);
        samples.CopyTo(image.Pixels, 0);
        return image;
    }

    // An image of black pixels with these alphas in tenths.
    private static FilterImage Alphas(int width, int height, params float[] tenths)
    {
        return Image(width, height, [.. tenths.SelectMany(static value => new[] { 0, 0, 0, value / 10 })]);
    }

    private static void AssertAlphas(FilterImage image, params float[] tenths)
    {
        for (int i = 0; i < tenths.Length; i++)
        {
            Assert.AreEqual(tenths[i] / 10, image.Pixels[(i * 4) + 3], Delta, $"pixel {i}");
        }
    }

    private static void AssertPixel(FilterImage image, int x, int y, float red, float green, float blue, float alpha, float delta = Delta)
    {
        int at = ((y * image.Width) + x) * 4;
        float[] expected = [red, green, blue, alpha];
        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(expected[i], image.Pixels[at + i], delta, $"component {i} at {x}, {y}");
        }
    }

    // Compares the components without the alpha in them.
    private static void AssertStraight(FilterImage image, int x, int y, double red, double green, double blue, double alpha)
    {
        AssertPixel(image, x, y, (float)(red * alpha), (float)(green * alpha), (float)(blue * alpha), (float)alpha);
    }
}
