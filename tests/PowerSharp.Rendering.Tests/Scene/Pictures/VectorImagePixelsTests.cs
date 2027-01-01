// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Pictures;

/// <summary>A metafile without a raster picture shows the effects of its picture, and fills a shape with tiles.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-IMG-001")]
public sealed class VectorImagePixelsTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AGrayscaleEffect_TakesTheColorOfAMetafile(bool isWmf)
    {
        using var deck = new CompressionDeck();
        PictureShape frame = deck.Picture(deck.Presentation.Images.Add(isWmf ? TestMetafile.CreateWmf() : TestMetafile.Create()), 2 * CompressionDeck.Inch, CompressionDeck.Inch);
        (int red, int green, int blue) = Pixel(deck.Slide, 96, 48);
        Assert.AreNotEqual(red, blue);

        frame.Fill = frame.Fill with { Blip = frame.Fill.Blip.WithEffects([new GrayscaleEffect()]) };

        (red, green, blue) = Pixel(deck.Slide, 96, 48);
        Assert.AreEqual((red, red), (green, blue));
        Assert.IsLessThan(200, red);
    }

    [TestMethod]
    public void Tiles_OfAMetafileFillAShape()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Presentation.Images.Add(TestMetafile.Create());
        VectorShape shape = deck.Slide.Shapes.Shapes.AddGeometry(
            PresetShape.Rectangle, new Rect2D(Length.Zero, Length.Zero, new Length(4 * CompressionDeck.Inch), new Length(2 * CompressionDeck.Inch)));
        shape.Format.Fill = new PictureFill(new Blip(image.Reference), null, TileMode.Default);
        Size2D tile = image.NaturalSize!.Value;
        int width = (int)(tile.Width.Emu / CompressionDeck.Px);
        int height = (int)(tile.Height.Emu / CompressionDeck.Px);

        (int Red, int Green, int Blue) first = Pixel(deck.Slide, width / 2, height / 2);

        Assert.AreNotEqual(first.Red, first.Blue);
        Assert.AreEqual(first, Pixel(deck.Slide, width + (width / 2), height + (height / 2)));
    }

    private static (int Red, int Green, int Blue) Pixel(Slide slide, int x, int y)
    {
        using RenderedImage drawn = slide.RenderToImage(new RasterOptions { Dpi = 96, Backend = RasterBackendKind.Managed });
        int bytes = drawn.Pixels.PixelFormat == PixelFormat.Rgb24 ? 3 : 4;
        ReadOnlySpan<byte> pixel = drawn.Pixels.GetRowSpan(y).Slice(x * bytes, 3);
        return (pixel[0], pixel[1], pixel[2]);
    }
}
