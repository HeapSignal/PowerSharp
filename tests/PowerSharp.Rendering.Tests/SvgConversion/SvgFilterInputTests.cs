// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Images;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SvgConversion;

/// <summary>The inputs FillPaint, StrokePaint, BackgroundImage and BackgroundAlpha of the filters of an SVG, the clip property and dominant-baseline, as drawn pixels (spec 14 section 6.9).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-520")]
public sealed class SvgFilterInputTests
{
    private const string Region = "filterUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"40\" height=\"40\" color-interpolation-filters=\"sRGB\"";

    [TestMethod]
    [DataRow("FillPaint", "ff0000ff")]
    [DataRow("StrokePaint", "0000ffff")]
    public void Paint_FillsTheRegionOfTheFilter(string input, string color)
    {
        using RasterImage image = Draw($"<filter id=\"f\" {Region}><feOffset in=\"{input}\"/></filter><rect x=\"10\" y=\"10\" width=\"5\" height=\"5\" fill=\"red\" stroke=\"blue\" filter=\"url(#f)\"/>");

        AssertColor(color, image, 35, 35);
        AssertColor("00000000", image, 45, 35);
    }

    [TestMethod]
    public void Paint_OfAGradient_RefersToTheElement()
    {
        using RasterImage image = Draw($"<linearGradient id=\"g\"><stop offset=\".5\" stop-color=\"lime\"/><stop offset=\".5\" stop-color=\"blue\"/></linearGradient><filter id=\"f\" {Region}><feOffset in=\"FillPaint\"/></filter>"
            + "<g fill=\"url(#g)\" filter=\"url(#f)\"><rect x=\"10\" y=\"10\" width=\"5\" height=\"5\"/><rect x=\"15\" y=\"10\" width=\"5\" height=\"5\"/></g>");

        AssertColor("00ff00ff", image, 13, 30);
        AssertColor("0000ffff", image, 17, 30);
    }

    [TestMethod]
    [DataRow("BackgroundImage", "ff0000ff", "008000ff")]
    [DataRow("BackgroundAlpha", "000000ff", "000000ff")]
    public void Background_IsWhatLiesBelow(string input, string first, string second)
    {
        // The green square lies in a group between the container and the element, whose transforms cancel out; what comes after the element does not belong to it.
        using RasterImage image = Draw($"<filter id=\"f\" {Region}><feOffset in=\"{input}\" dx=\"20\"/></filter><rect x=\"0\" y=\"30\" width=\"10\" height=\"10\"/>"
            + "<g enable-background=\"new\"><rect width=\"10\" height=\"10\" fill=\"red\"/><g transform=\"translate(5 5)\"><rect x=\"-5\" y=\"5\" width=\"10\" height=\"10\" fill=\"green\"/>"
            + "<rect transform=\"translate(-5 -5)\" width=\"2\" height=\"2\" filter=\"url(#f)\"/><rect x=\"-5\" y=\"15\" width=\"10\" height=\"5\"/></g></g>");

        AssertColor(first, image, 25, 5);
        AssertColor(second, image, 25, 15);
        AssertColor("00000000", image, 25, 22);
        AssertColor("00000000", image, 25, 35);
    }

    [TestMethod]
    public void Background_WithoutAContainerThatHasOne_IsEmpty()
    {
        using RasterImage image = Draw($"<filter id=\"f\" {Region}><feOffset in=\"BackgroundImage\" dx=\"20\"/></filter><rect width=\"10\" height=\"10\" fill=\"red\"/><rect width=\"2\" height=\"2\" filter=\"url(#f)\"/>");

        AssertColor("00000000", image, 25, 5);
    }

    [TestMethod]
    public void Background_OfManyElements_EndsSoon()
    {
        // Each background would render those before it again: without a limit this doubles with every element.
        var body = new StringBuilder($"<filter id=\"f\" {Region}><feOffset in=\"BackgroundImage\"/></filter><g enable-background=\"new\">");
        for (int i = 0; i < 300; i++)
        {
            _ = body.Append("<rect width=\"10\" height=\"10\" fill=\"red\" filter=\"url(#f)\"/>");
        }

        using RasterImage image = Draw(body.Append("</g>").ToString());

        Assert.AreEqual(100, image.Width);
    }

    [TestMethod]
    [Requirement("FR-IMG-502")]
    [DataRow("rect(10, 20, 30, 40)", 40, 10, 80, 70)]
    [DataRow("rect(10px auto auto 40px)", 40, 10, 100, 100)]
    [DataRow("auto", 0, 0, 100, 100)]
    [DataRow("rect(10%, 0, 0, 0)", 0, 0, 100, 100)]
    [DataRow("circle(3)", 0, 0, 100, 100)]
    public void Clip_TakesFromTheEdgesOfAViewport(string clip, int left, int top, int right, int bottom)
    {
        using RasterImage image = Draw($"<svg width=\"100\" height=\"100\" clip=\"{clip}\"><rect width=\"100\" height=\"100\"/></svg>");

        foreach (int x in new[] { 1, 38, 42, 78, 82, 98 })
        {
            foreach (int y in new[] { 1, 8, 12, 68, 72, 98 })
            {
                bool inside = x >= left && x < right && y >= top && y < bottom;
                Assert.AreEqual(inside ? "000000ff" : "00000000", At(image, x, y), $"{x}, {y}");
            }
        }
    }

    private static RasterImage Draw(string body)
    {
        byte[] svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100\" height=\"100\">" + body + "</svg>");
        using RasterImage drawn = SvgFallbackRenderer.Draw(svg, 100, 100, null, PowerSharp.Imaging.Codecs.ImageDecoderSet.Default, PowerSharp.Primitives.Limits.ResourceLimits.Server, default);
        return PixelConverter.Convert(drawn, PixelFormat.Rgba32);
    }

    // Two levels of difference are allowed: a filter is computed at twice the size of the picture, and scaling it down rounds.
    private static void AssertColor(string expected, RasterImage image, int x, int y)
    {
        byte[] wanted = Convert.FromHexString(expected);
        Span<byte> actual = image.GetRowSpan(y).Slice(x * 4, 4);
        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(wanted[i], actual[i], 2.0, $"component {i} at {x}, {y}");
        }
    }

    private static string At(RasterImage image, int x, int y)
    {
        return Convert.ToHexStringLower(image.GetRowSpan(y).Slice(x * 4, 4));
    }
}
