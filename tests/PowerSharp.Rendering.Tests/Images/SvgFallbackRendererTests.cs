// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Svg;
using PowerSharp.Pictures;
using PowerSharp.Rendering.Images;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Images;

/// <summary>SVG fallbacks (T14.16.02, FR-IMG-092, FR-IMG-095).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-092")]
[Requirement("FR-IMG-095")]
public sealed class SvgFallbackRendererTests
{
    [TestMethod]
    [DataRow("width='100' height='40'", 200, 80)]
    [DataRow("width='10000' height='5000'", 4096, 2048)]
    [DataRow("width='0.2' height='0.2'", 1, 1)]
    [DataRow("viewBox='0 0 30 20'", -1, -1)]
    public void AddSvg_RendersTheFallbackAtTwiceTheSize(string size, int width, int height)
    {
        using var deck = new CompressionDeck();
        SvgPicture svg = Svg(size, "#ff0000");
        if (width < 0)
        {
            // Without a size the intrinsic size of section 6.1.9 counts.
            (width, height) = ((int)Math.Round(svg.IntrinsicSize!.Value.Width.Emu / 9525.0 * 2), (int)Math.Round(svg.IntrinsicSize!.Value.Height.Emu / 9525.0 * 2));
        }

        SvgImagePair pair = Add(deck, svg);

        Assert.AreEqual((width, height), (pair.Fallback.Info.PixelWidth, pair.Fallback.Info.PixelHeight));
    }

    [TestMethod]
    public void RenderSvgFallback_EqualsADirectRasterization()
    {
        using var deck = new CompressionDeck();
        byte[] data = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' width='40' height='30'><circle cx='20' cy='15' r='12' fill='#336699'/></svg>");
        SvgImagePair pair = Add(deck, SvgPicture.FromBytes(data));
        var document = SvgDocument.Load(data, new SvgLoadOptions());
        using RasterImage direct = new ManagedRasterBackend().Rasterize(document.Interpret(new SvgInterpretOptions()).Content, new PixelSize(80, 60), CancellationToken.None);

        using var fallback = RasterImage.Decode(pair.Fallback.ReadAllBytes().Span);

        // The corner is transparent and the centre has the colour of the circle; the edge pixels agree with the direct picture after unpremultiplication.
        Assert.AreEqual(0, fallback.GetRowSpan(0)[3]);
        Assert.AreEqual(0x33, fallback.GetRowSpan(30)[160]);
        for (int y = 0; y < 60; y++)
        {
            for (int x = 0; x < 80; x++)
            {
                Assert.AreEqual(direct.GetRowSpan(y)[(4 * x) + 3], fallback.GetRowSpan(y)[(4 * x) + 3], $"alpha at {x},{y}");
            }
        }
    }

    // PowerPoint draws a thin line of a shape a whole pixel wide (FR-RAS-112); SVG gives it the part of the pixel that it covers.
    [TestMethod]
    [Requirement("FR-IMG-509")]
    [DataRow("0.125", 64)]
    [DataRow("0.25", 128)]
    [DataRow("0.5", 255)]
    public void RenderSvgFallback_AStrokeUnderAPixel_CoversItsShareOfThePixel(string width, int alpha)
    {
        using var deck = new CompressionDeck();
        SvgImagePair pair = Add(deck, SvgPicture.FromBytes(Encoding.UTF8.GetBytes(
            "<svg xmlns='http://www.w3.org/2000/svg' width='40' height='30'><path d='M5 10.25H35' stroke='#000000' stroke-width='" + width + "'/></svg>")));

        using var fallback = RasterImage.Decode(pair.Fallback.ReadAllBytes().Span);

        // The picture has two pixels for a unit, so the middle of the line is that of row 20.
        Assert.AreEqual(alpha, fallback.GetRowSpan(20)[(40 * 4) + 3], 2);
        Assert.AreEqual(0, fallback.GetRowSpan(19)[(40 * 4) + 3]);
        Assert.AreEqual(0, fallback.GetRowSpan(21)[(40 * 4) + 3]);
    }

    [TestMethod]
    public void ReplaceEverywhere_TakesTheFallbackOfTheNewSvg()
    {
        using var deck = new CompressionDeck();
        SvgImagePair old = Add(deck, Svg("width='10' height='10'", "#ff0000"));
        SvgImagePair next = Add(deck, Svg("width='10' height='10'", "#00ff00"));
        PictureShape frame = deck.Picture(old.Svg, CompressionDeck.Inch, CompressionDeck.Inch);

        deck.Presentation.Images.ReplaceEverywhere(old.Svg, next.Svg);

        Assert.AreSame(next.Svg, frame.Fill.Blip.SvgPicture!.Value.Resolve(deck.Presentation));
        Assert.AreSame(next.Fallback, frame.Fill.Blip.Image!.Value.Resolve(deck.Presentation));
    }

    private static SvgPicture Svg(string size, string fill)
    {
        return SvgPicture.FromText($"<svg xmlns='http://www.w3.org/2000/svg' {size}><rect width='100%' height='100%' fill='{fill}'/></svg>");
    }

    private static SvgImagePair Add(CompressionDeck deck, SvgPicture svg)
    {
        return deck.Presentation.Images.AddSvg(svg, new AddSvgOptions(Service: RenderingLayoutServices.Default.Images));
    }
}
