// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Images.Compression;

/// <summary>The pictures of backgrounds and of the fills of shapes are compressed too, to the size in which they are shown (spec 14 section 6.5.1, FR-IMG-130).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-130")]
public sealed class FillCompressionTests
{
    private static readonly PictureCompressionOptions s_screen = new(PictureResolution.Ppi96);

    [TestMethod]
    public void ABackground_HasTheSizeOfThePage()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(2600, 1500));
        deck.Slide.Background.Properties = new BackgroundProperties(Fill(image));

        CompressionReport report = deck.Presentation.CompressImages(s_screen);

        Assert.HasCount(1, report.Images);
        var fill = (PictureFill)deck.Slide.Background.Properties!.Fill!;
        PresentationImage smaller = fill.Blip.Image!.Value.Resolve(deck.Presentation);
        Size2D page = new(deck.Presentation.DeckSize.Width, deck.Presentation.DeckSize.Height);
        Assert.AreEqual(Needed(page.Width, page.Height, 2600, 1500), (smaller.Info.PixelWidth, smaller.Info.PixelHeight));
        Assert.AreEqual(BlipCompression.Email, fill.Blip.Compression);
    }

    [TestMethod]
    public void AShape_IsMeasuredWithTheInsetsAndTheCropOfItsFill()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(1600, 800));
        var half = new RelativeRect(new Ratio(25_000), Ratio.Zero, new Ratio(25_000), Ratio.Zero);

        // Half of the image on all of 2 inches, and all of it on half of 3 inches: 384 and 144 pixels.
        VectorShape cropped = Shape(deck, 2, 1, Fill(image) with { SourceRect = half });
        VectorShape inset = Shape(deck, 3, 1, Fill(image) with { Mode = new StretchMode(half) });

        _ = deck.Presentation.CompressImages(s_screen);

        Assert.AreEqual(384, ImageOf(deck, cropped).Info.PixelWidth);
        Assert.AreSame(ImageOf(deck, cropped), ImageOf(deck, inset));
    }

    [TestMethod]
    public void TheLargestUse_Decides()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(1600, 800));
        PictureShape frame = deck.Picture(image, 2 * CompressionDeck.Inch, CompressionDeck.Inch);
        VectorShape shape = Shape(deck, 4, 2, Fill(image));

        _ = deck.Presentation.CompressImages(s_screen);

        Assert.AreEqual(384, ImageOf(deck, shape).Info.PixelWidth);
        Assert.AreSame(ImageOf(deck, shape), deck.ImageOf(frame));
    }

    [TestMethod]
    public void AShapeInAGroup_CountsTheScaleOfTheGroup()
    {
        using var deck = new CompressionDeck();
        VectorShape shape = Shape(deck, 2, 1, Fill(deck.Add(CompressionDeck.Png(1600, 800))));
        ShapeGroup group = deck.Slide.Shapes.Group([shape, deck.Slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 1))]);
        DeclaredGroupTransform own = group.DeclaredGroupTransform!;
        group.DeclaredGroupTransform = new DeclaredGroupTransform(own.Offset, new Size2D(own.Extent!.Value.Width * 2, own.Extent.Value.Height * 2), own.ChildOffset, own.ChildExtent, null, null, null);

        _ = deck.Presentation.CompressImages(s_screen);

        Assert.AreEqual(384, ImageOf(deck, shape).Info.PixelWidth);
    }

    [TestMethod]
    public void AnUprightImageOfATurnedShape_CoversTheBoxAroundIt()
    {
        using var deck = new CompressionDeck();
        VectorShape shape = Shape(deck, 3, 4, Fill(deck.Add(CompressionDeck.Png(1600, 1600))) with { RotateWithShape = false });
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(40) };

        _ = deck.Presentation.CompressImages(s_screen);

        // The diagonal of 3 by 4 inches is 5 inches.
        Assert.AreEqual(480, ImageOf(deck, shape).Info.PixelWidth);
    }

    [TestMethod]
    [DataRow("tiled")]
    [DataRow("no mode")]
    [DataRow("placeholder of the layout")]
    [DataRow("bullet")]
    public void AUseWithoutAKnownSize_KeepsTheImageForAll(string use)
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(1600, 800));
        PictureShape frame = deck.Picture(image, 2 * CompressionDeck.Inch, CompressionDeck.Inch);
        switch (use)
        {
            case "tiled":
                _ = Shape(deck, 2, 1, Fill(image) with { Mode = TileMode.Default });
                break;
            case "no mode":
                _ = Shape(deck, 2, 1, Fill(image) with { Mode = null });
                break;
            case "bullet":
                VectorShape text = Shape(deck, 2, 1, null);
                text.EnsureTextBody().SetText("Point");
                text.TextBody!.Paragraphs[0].Properties.Bullet = new PowerSharp.RichText.Bullet.Picture(image.Reference);
                break;
            default:
                VectorShape place = deck.Slide.Layout!.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(2, 1));
                place.Placeholder = new Placeholder(PlaceholderRole.Body);
                place.Format.Fill = Fill(image);
                break;
        }

        CompressionReport report = deck.Presentation.CompressImages(s_screen);

        Assert.IsEmpty(report.Images);
        Assert.AreSame(image, deck.ImageOf(frame));
    }

    [TestMethod]
    public void AScope_HoldsForFillsToo()
    {
        using var deck = new CompressionDeck();
        VectorShape inside = Shape(deck, 2, 1, Fill(deck.Add(CompressionDeck.Png(1600, 800))));
        VectorShape outside = Shape(deck, 2, 1, Fill(deck.Add(CompressionDeck.Png(1601, 800))));

        _ = deck.Presentation.CompressImages(s_screen, [inside]);

        Assert.AreEqual(192, ImageOf(deck, inside).Info.PixelWidth);
        Assert.AreEqual(1601, ImageOf(deck, outside).Info.PixelWidth);
    }

    [TestMethod]
    public void ASave_CompressesFillsAndKeepsThePresentation()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(1600, 800));
        VectorShape shape = Shape(deck, 2, 1, Fill(image));

        using var loaded = Presentation.Load(deck.Save(s_screen, RenderingLayoutServices.Default));

        var fill = (PictureFill)((VectorShape)loaded.Slides[0].Shapes.Shapes[0]).Format.Fill!;
        Assert.AreEqual(192, fill.Blip.Image!.Value.Resolve(loaded).Info.PixelWidth);
        Assert.AreEqual(BlipCompression.Email, fill.Blip.Compression);
        Assert.AreSame(image, ImageOf(deck, shape));
    }

    private static PictureFill Fill(PresentationImage image)
    {
        return new PictureFill(new Blip(image.Reference), null, new StretchMode(null));
    }

    private static Rect2D Box(long width, long height)
    {
        return new Rect2D(new Length(0), new Length(0), new Length(width * CompressionDeck.Inch), new Length(height * CompressionDeck.Inch));
    }

    private static VectorShape Shape(CompressionDeck deck, long width, long height, PictureFill? fill)
    {
        VectorShape shape = deck.Slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(width, height));
        shape.Format.Fill = fill;
        return shape;
    }

    private static PresentationImage ImageOf(CompressionDeck deck, VectorShape shape)
    {
        return ((PictureFill)shape.Format.Fill!).Blip.Image!.Value.Resolve(deck.Presentation);
    }

    // Spec 14 section 6.5.1 at 96 pixels per inch.
    private static (int Width, int Height) Needed(Length width, Length height, int pixelWidth, int pixelHeight)
    {
        double scale = Math.Max(Math.Ceiling(96.0 * width.Emu / CompressionDeck.Inch) / pixelWidth, Math.Ceiling(96.0 * height.Emu / CompressionDeck.Inch) / pixelHeight);
        return ((int)Math.Ceiling(scale * pixelWidth), (int)Math.Ceiling(scale * pixelHeight));
    }
}
