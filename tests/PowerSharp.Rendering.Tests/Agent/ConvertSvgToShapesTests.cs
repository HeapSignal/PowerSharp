// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Formats;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Rendering.Tests.SvgConversion;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary><c>convertSvgToShapes</c> makes editable shapes of a picture with an SVG image (spec 14 section 12.3, FR-IMG-667).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-667")]
public sealed class ConvertSvgToShapesTests
{
    // Nothing of it is symmetric, so that a wrong place, turn or flip shows.
    private const string Drawing = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"96\" height=\"48\"><rect x=\"6\" y=\"6\" width=\"30\" height=\"12\" fill=\"#C00000\"/>"
        + "<circle cx=\"70\" cy=\"30\" r=\"14\" fill=\"#1E88E5\"/><path d=\"M10 44L40 44L25 24Z\" fill=\"#43A047\"/></svg>";

    private static readonly ApplyOptions s_services = new() { Layout = RenderingLayoutServices.Default };

    [TestMethod]
    public void TheGroup_TakesThePlaceAndTheRefOfThePicture()
    {
        using var deck = new CompressionDeck();
        PictureShape frame = Add(deck, Drawing);
        _ = deck.Slide.Shapes.Shapes.AddTextBox(new Rect2D(new Length(0), new Length(0), new Length(CompressionDeck.Inch), new Length(CompressionDeck.Inch)), "In front");
        frame.Name = "Logo";
        frame.AltText = "The logo";
        string target = ElementRef.Of(frame).ToString();

        ApplyResult result = Apply(deck, new ConvertSvgToShapesOperation { Target = target });

        var group = (ShapeGroup)deck.Slide.Shapes.Shapes[0];
        Assert.HasCount(2, deck.Slide.Shapes.Shapes);
        Assert.AreEqual(("Logo", "The logo"), (group.Name, group.AltText));
        Assert.HasCount(3, group.Shapes);
        Assert.AreEqual(target, ElementRef.Of(group).ToString());
        Assert.AreEqual(target, result.Operations[0].Created.Single().ToString());
    }

    [TestMethod]
    public void KeepPicture_PutsTheGroupDirectlyAboveThePicture()
    {
        using var deck = new CompressionDeck();
        PictureShape frame = Add(deck, Drawing);
        _ = deck.Slide.Shapes.Shapes.AddTextBox(new Rect2D(new Length(0), new Length(0), new Length(CompressionDeck.Inch), new Length(CompressionDeck.Inch)), "In front");

        ApplyResult result = Apply(deck, new ConvertSvgToShapesOperation { Target = ElementRef.Of(frame).ToString(), KeepPicture = true });

        Assert.HasCount(3, deck.Slide.Shapes.Shapes);
        Assert.AreSame(frame, deck.Slide.Shapes.Shapes[0]);
        Assert.AreEqual(ElementRef.Of((ShapeGroup)deck.Slide.Shapes.Shapes[1]), result.Operations[0].Created.Single());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TextAsShapes_ChoosesBetweenTextBoxesAndOutlines(bool outlines)
    {
        using var deck = new CompressionDeck();
        PictureShape frame = Add(deck, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"96\" height=\"48\"><text x=\"5\" y=\"30\" font-size=\"20\">Words</text></svg>");

        _ = Apply(deck, new ConvertSvgToShapesOperation { Target = ElementRef.Of(frame).ToString(), TextAsShapes = outlines });

        Assert.AreEqual(!outlines, SvgCase.Walk((ShapeGroup)deck.Slide.Shapes.Shapes[0]).Any(static shape => shape is VectorShape { IsTextBox: true }));
    }

    [TestMethod]
    [DataRow("plain")]
    [DataRow("turned")]
    [DataRow("flipped")]
    [DataRow("turned and flipped")]
    [DataRow("cropped")]
    [DataRow("padded")]
    [DataRow("inset")]
    [DataRow("grouped")]
    public void TheSlide_LooksAsBefore(string name)
    {
        using var deck = new CompressionDeck();
        PictureShape frame = Add(deck, Drawing);
        Point2D at = new(new Length(2 * CompressionDeck.Inch), new Length(2 * CompressionDeck.Inch));
        Size2D size = new(new Length(4 * CompressionDeck.Inch), new Length(2 * CompressionDeck.Inch));
        frame.Transform = new DeclaredTransform(at, size, name.StartsWith("turned", StringComparison.Ordinal) ? Angle.FromDegrees(30) : null, name.EndsWith("flipped", StringComparison.Ordinal) ? true : null, null);
        switch (name)
        {
            case "cropped":
                frame.SetCrop(new CropInsets(new Ratio(20_000), new Ratio(25_000), new Ratio(15_000), Ratio.Zero));
                break;
            case "padded":
                frame.SetCrop(new CropInsets(new Ratio(-20_000), Ratio.Zero, Ratio.Zero, new Ratio(-50_000)));
                break;
            case "inset":
                frame.Fill = frame.Fill with { Mode = new Formatting.StretchMode(new RelativeRect(new Ratio(10_000), new Ratio(20_000), new Ratio(30_000), Ratio.Zero)) };
                break;
            case "grouped":
                VectorShape other = deck.Slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, new Rect2D(new Length(0), new Length(0), new Length(CompressionDeck.Inch), new Length(CompressionDeck.Inch)));
                ShapeGroup outer = deck.Slide.Shapes.Group([frame, other]);
                DeclaredGroupTransform own = outer.DeclaredGroupTransform!;
                outer.DeclaredGroupTransform = new DeclaredGroupTransform(own.Offset, own.Extent, own.ChildOffset, own.ChildExtent, Angle.FromDegrees(10), null, null);
                break;
        }

        using RenderedImage before = deck.Slide.RenderToImage(new RasterOptions { Dpi = 96, Backend = RasterBackendKind.Managed });
        _ = Apply(deck, new ConvertSvgToShapesOperation { Target = ElementRef.Of(frame).ToString() });
        using RenderedImage after = deck.Slide.RenderToImage(new RasterOptions { Dpi = 96, Backend = RasterBackendKind.Managed });

        Assert.IsGreaterThanOrEqualTo(0.98, SvgCase.Similarity(before.Pixels, after.Pixels, before.Pixels.Width, before.Pixels.Height));
    }

    [TestMethod]
    public void Errors()
    {
        using var deck = new CompressionDeck();
        PictureShape drawing = Add(deck, Drawing);
        PictureShape raster = deck.Picture(deck.Add(CompressionDeck.Png(10, 10)), CompressionDeck.Inch, CompressionDeck.Inch);
        PictureShape empty = Add(deck, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"96\" height=\"48\"/>");

        string Code(PictureShape frame, ApplyOptions options)
        {
            ApplyResult result = deck.Presentation.Apply([new ConvertSvgToShapesOperation { Target = ElementRef.Of(frame).ToString() }], options);
            Assert.HasCount(3, deck.Slide.Shapes.Shapes);
            return result.Errors[0].Code;
        }

        Assert.AreEqual("PSA1410", Code(raster, s_services));
        Assert.AreEqual("PSA1410", Code(empty, s_services));
        Assert.AreEqual("PSA1413", Code(drawing, ApplyOptions.Default));
    }

    [TestMethod]
    public void ADryRun_LeavesTheFileAsItWas()
    {
        using var deck = new CompressionDeck();
        PictureShape frame = Add(deck, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"96\" height=\"48\"><defs><filter id=\"f\"><feGaussianBlur stdDeviation=\"3\"/></filter></defs><rect x=\"20\" y=\"9\" width=\"40\" height=\"25\" filter=\"url(#f)\"/></svg>");
        byte[] before = deck.Save(null, LayoutServices.None);
        var operation = new ConvertSvgToShapesOperation { Target = ElementRef.Of(frame).ToString() };

        ApplyResult dry = deck.Presentation.Apply([operation], s_services with { DryRun = true });

        Assert.AreEqual(ApplyStatus.Applied, dry.Status, string.Join("; ", dry.Errors));
        CollectionAssert.AreEqual(before, deck.Save(null, LayoutServices.None));
        ApplyResult real = Apply(deck, operation);
        CollectionAssert.AreEqual(dry.Operations[0].Created.ToArray(), real.Operations[0].Created.ToArray());
    }

    [TestMethod]
    public void TheTypedCall_ReturnsNullForADamagedImage_AndRefusesARasterPicture()
    {
        using var deck = new CompressionDeck();
        IImageProcessingService service = RenderingLayoutServices.Default.Images!;
        PictureShape empty = Add(deck, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"96\" height=\"48\"/>");
        PictureShape raster = deck.Picture(deck.Add(CompressionDeck.Png(10, 10)), CompressionDeck.Inch, CompressionDeck.Inch);

        Assert.IsNull(empty.ConvertSvgToShapes(service));
        Assert.AreSame(empty, deck.Slide.Shapes.Shapes[0]);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => raster.ConvertSvgToShapes(service));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => new PictureShape().ConvertSvgToShapes(service));
    }

    private static ApplyResult Apply(CompressionDeck deck, ConvertSvgToShapesOperation operation)
    {
        ApplyResult result = deck.Presentation.Apply([operation], s_services);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        return result;
    }

    private static PictureShape Add(CompressionDeck deck, string svg)
    {
        SvgImagePair pair = deck.Presentation.Images.AddSvg(SvgPicture.FromText(svg), new AddSvgOptions(Policy: SvgFallbackPolicy.Placeholder));
        PictureShape frame = deck.Picture(pair.Fallback, 2 * CompressionDeck.Inch, CompressionDeck.Inch);
        frame.Fill = frame.Fill with { Blip = deck.Presentation.Images.CreateBlip(pair.Svg) };
        return frame;
    }
}
