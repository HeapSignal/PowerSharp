// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Visual.SmartArt;

/// <summary>A diagram and the shapes it is converted to look the same (T18.28.03, TR-SMA-018). The picture of the diagram is the reference, so the test needs none of PowerPoint.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SMA-018")]
public sealed class ConvertToShapesVisualTests
{
    private const double LeastSsim = 0.99;

    /// <summary>Every layout that the library has a definition of; one that is added later is tested too.</summary>
    public static IEnumerable<SmartArtLayout> Layouts => SmartArtLibrary.BuiltIn.Layouts.Where(static info => info.IsAvailable).Select(static info => info.Layout);

    [TestMethod]
    [DynamicData(nameof(Layouts))]
    [Timeout(TestTimeouts.Slow)]
    public void ShapesOfAFreshDrawing_LookLikeTheDiagram(SmartArtLayout layout)
    {
        using Presentation deck = Deck(layout, SmartArtColorStyle.ColorfulAccentColors, SmartArtQuickStyle.IntenseEffect);
        DiagramShape frame = Frame(deck);
        RenderedDiagram.Refresh(deck, frame);

        AssertSame(deck, frame, service: null, layout.ToString());
    }

    // Without a drawing the diagram is laid out for the picture, and once more for the shapes.
    [TestMethod]
    [DynamicData(nameof(Layouts))]
    [Timeout(TestTimeouts.Slow)]
    public void ShapesOfAnEditedDiagram_LookLikeTheDiagram(SmartArtLayout layout)
    {
        using Presentation deck = Deck(layout, SmartArtColorStyle.ColoredFillAccent1, SmartArtQuickStyle.SimpleFill);
        DiagramShape frame = Frame(deck);
        frame.Diagram.Nodes[0].SetText("Edited after the drawing");

        AssertSame(deck, frame, RenderedDiagram.Service, layout + "-edited");
    }

    private static void AssertSame(Presentation deck, DiagramShape frame, ISmartArtLayoutService? service, string name)
    {
        RgbaImage diagram = RenderedDiagram.Render(deck);
        ShapeGroup group = frame.ConvertToShapes(service);
        RgbaImage shapes = RenderedDiagram.Render(deck);

        // A slide on which nothing was drawn would pass every comparison. A share of the slide says little: some layouts are thin lines and small circles.
        VectorShape[] texts = [.. group.Shapes.OfType<VectorShape>().Where(static shape => shape.TextBody is { } body && !string.IsNullOrWhiteSpace(body.GetPlainText()))];
        Assert.IsNotEmpty(texts);
        foreach (VectorShape shape in texts)
        {
            Assert.IsTrue(ShowsSomething(diagram, deck, shape), $"The picture of the diagram has one color where '{shape.TextBody!.GetPlainText()}' is.");
        }

        double ssim = Ssim.Compute(diagram, shapes);
        Assert.IsGreaterThanOrEqualTo(LeastSsim, ssim, name);
    }

    // Whether the box around a shape has more than one color, as it has when the text in it was drawn.
    private static bool ShowsSomething(RgbaImage picture, Presentation deck, VectorShape shape)
    {
        Matrix3x2 toSlide = SlideSpaceTransforms.Instance.GetShapeTransform(shape, out SizeF size);
        Vector2[] corners = [.. new Vector2[] { new(0, 0), new(size.Width, 0), new(0, size.Height), new(size.Width, size.Height) }.Select(corner => Vector2.Transform(corner, toSlide))];
        double scale = picture.Width / (deck.DeckSize.Width.Emu / (double)Length.EmuPerPoint);
        int left = Math.Clamp((int)(corners.Min(static corner => corner.X) * scale), 0, picture.Width - 1);
        int right = Math.Clamp((int)(corners.Max(static corner => corner.X) * scale), left, picture.Width - 1);
        int top = Math.Clamp((int)(corners.Min(static corner => corner.Y) * scale), 0, picture.Height - 1);
        int bottom = Math.Clamp((int)(corners.Max(static corner => corner.Y) * scale), top, picture.Height - 1);
        int first = 4 * ((top * picture.Width) + left);
        for (int y = top; y <= bottom; y++)
        {
            for (int x = left; x <= right; x++)
            {
                if (!picture.Pixels.AsSpan(4 * ((y * picture.Width) + x), 4).SequenceEqual(picture.Pixels.AsSpan(first, 4)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static DiagramShape Frame(Presentation deck)
    {
        return deck.Slides[0].Shapes.Shapes.OfType<DiagramShape>().Single();
    }

    // The diagram fills the slide, so that empty space does not hide a difference.
    private static Presentation Deck(SmartArtLayout layout, SmartArtColorStyle colors, SmartArtQuickStyle style)
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        slide.Shapes.Shapes.Clear();
        var bounds = new Rect2D(Length.Zero, Length.Zero, deck.DeckSize.Width, deck.DeckSize.Height);
        _ = slide.Shapes.Shapes.AddSmartArt(bounds, layout, new SmartArtCreateOptions
        {
            Nodes = [new("Plan", [new("Gather what is known"), new("Ask the people who use it")]), new("Build it in small steps", [new("One at a time")]), new("Ship"), new("Learn")],
            ColorStyle = colors,
            QuickStyle = style,
        });
        return deck;
    }
}

/// <summary>Draws the first slide of a deck with the fonts of the tests.</summary>
internal static class RenderedDiagram
{
    /// <summary>Gets the layout service with the fonts of the tests.</summary>
    public static ISmartArtLayoutService Service => RenderingLayoutServices.Create(TestFonts.Provider).SmartArt!;

    /// <summary>Draws a diagram anew.</summary>
    public static void Refresh(Presentation deck, DiagramShape frame)
    {
        Assert.AreSame(deck, frame.Presentation);
        frame.Diagram.RefreshDrawing(Service);
        Assert.AreEqual(SmartArtDrawingState.Fresh, frame.Diagram.DrawingState);
    }

    /// <summary>Draws the slide.</summary>
    public static RgbaImage Render(Presentation deck)
    {
        using RenderedImage image = deck.Slides[0].RenderToImage(new RasterOptions { Width = 960, Backend = RasterBackendKind.Managed }, new RenderOptions { Fonts = TestFonts.Options });
        return ManagedRasterVisualRenderer.Copy(image.Pixels);
    }
}
