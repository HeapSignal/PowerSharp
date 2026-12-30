// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Strokes;

/// <summary>Sketched lines of shapes on a page (T24.23.02). <see cref="SketchStrokeBuilderTests"/> has the line itself.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-107")]
public sealed class SketchStrokeTests
{
    private const float Width = 3;

    private static readonly SketchedLineStyle[] s_styles = [SketchedLineStyle.Curved, SketchedLineStyle.Freehand, SketchedLineStyle.Scribble];
    private static readonly ColorSpec s_black = ColorSpec.FromSrgb(0, 0, 0);

    /// <summary>A rectangle in each style.</summary>
    [TestMethod]
    [Requirement("TR-SCN-006")]
    public void Rectangles_MatchTheirSnapshots()
    {
        SuiteRunner.Run(
            "lines",
            [.. s_styles.Select(static style => new SceneFixture($"sketch-{style}", scene =>
            {
                Slide slide = scene.AddSlide();
                Add(slide, PresetShape.Rectangle, Line(style), 60, 30);
                return slide;
            }))]);
    }

    /// <summary>The middle of a line leaves the outline by three quarters of what its control points do at most, whatever its width is.</summary>
    [TestMethod]
    [DataRow(SketchedLineStyle.Curved, 10f)]
    [DataRow(SketchedLineStyle.Freehand, 2f)]
    [DataRow(SketchedLineStyle.Scribble, 4.3f)]
    public void ARectangle_IsLeftByTheAmplitudeAtMost(SketchedLineStyle style, float amplitude)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Add(scene.Presentation.Slides[0], PresetShape.Rectangle, Line(style), 200, 100);

        ScenePage page = scene.BuildSlide(0);

        StrokePathView stroke = Assert.ContainsSingle(page.Commands(Opcode.StrokePath)).AsStrokePath();
        Assert.AreEqual(Width, page.DisplayList.Resources.Strokes[stroke.Stroke].Width);
        var points = new System.Buffers.ArrayBufferWriter<Vector2>();
        var figures = new System.Buffers.ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(page.DisplayList.Resources.Paths[stroke.Path], 0.05f, points, figures);
        Assert.AreEqual(1, figures.WrittenCount);
        float largest = 0;
        foreach (Vector2 point in points.WrittenSpan)
        {
            largest = Math.Max(largest, DistanceToBox(point, 200, 100));
        }

        Assert.IsLessThan(amplitude, largest);
        Assert.IsGreaterThan(amplitude * 0.3f, largest);
    }

    /// <summary>PowerPoint 16.118 for macOS bends the fill with other numbers than the line: both have the corners in common, and a gap shows between them here and there.</summary>
    [TestMethod]
    public void TheFill_IsBentOnItsOwn()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        VectorShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddGeometry(PresetShape.Rectangle, TestSceneEnvironment.Box(50, 100, 200, 100));
        shape.Format.Fill = Fill.Solid(s_black);
        shape.Format.Line = Line(SketchedLineStyle.Curved);

        ScenePage page = scene.BuildSlide(0);

        Graphics.Paths.Path line = page.DisplayList.Resources.Paths[page.Commands(Opcode.StrokePath).Single().AsStrokePath().Path];
        Graphics.Paths.Path fill = page.DisplayList.Resources.Paths[page.Commands(Opcode.FillPath).Single().AsFillPath().Path];
        CollectionAssert.AreEqual(line.Verbs.ToArray(), fill.Verbs.ToArray());
        for (int i = 0; i < line.Points.Length; i++)
        {
            Assert.AreEqual(i % 3 == 0, line.Points[i] == fill.Points[i], $"point {i}");
        }
    }

    /// <summary>A frame without width is pressed flat with its bends; a line without height keeps them.</summary>
    [TestMethod]
    [DataRow(PresetShape.Frame, false)]
    [DataRow(PresetShape.Line, true)]
    public void AShapeWithoutWidth_IsPressedFlatAfterItWasBent(PresetShape preset, bool hasBends)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Add(scene.Presentation.Slides[0], preset, Line(SketchedLineStyle.Scribble), 0, 120);

        ScenePage page = scene.BuildSlide(0);

        foreach (Command command in page.Commands(Opcode.StrokePath))
        {
            Graphics.Paths.Path path = page.DisplayList.Resources.Paths[command.AsStrokePath().Path];
            Assert.AreEqual(hasBends, path.Points.ToArray().Any(static point => Math.Abs(point.X) > 0.1f));
        }
    }

    /// <summary>The heads sit on the ends of the sketched line and look along it, not along the straight one.</summary>
    [TestMethod]
    public void Arrowheads_FollowTheSketchedLine()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        LineProperties line = Line(SketchedLineStyle.Freehand) with { Tail = new LineEnd(LineEndType.Triangle, LineEndSize.Large, LineEndSize.Large) };
        Add(scene.Presentation.Slides[0], PresetShape.Line, line, 300, 0);

        ScenePage page = scene.BuildSlide(0);

        Graphics.Paths.Path head = page.DisplayList.Resources.Paths[Assert.ContainsSingle(page.Commands(Opcode.FillPath)).AsFillPath().Path];
        Vector2 tip = head.Points.ToArray().MinBy(static point => Vector2.Distance(point, new Vector2(300, 0)));
        Assert.IsLessThan(0.01f, Vector2.Distance(tip, new Vector2(300, 0)));
        Graphics.Paths.Path stroke = page.DisplayList.Resources.Paths[page.Commands(Opcode.StrokePath).Single().AsStrokePath().Path];
        Vector2 end = stroke.Points[^1];
        Vector2 back = head.Points.ToArray().Where(point => point != tip).Aggregate(Vector2.Zero, static (sum, point) => sum + point) / head.Points.ToArray().Count(point => point != tip);
        Assert.IsGreaterThan(0.999f, Vector2.Dot(Vector2.Normalize(end - tip), Vector2.Normalize(back - tip)));
        Assert.IsGreaterThan(0.01f, Math.Abs(end.Y), "The end of the line lies on the straight line, so the test shows nothing.");
    }

    [TestMethod]
    public void WithoutASeed_TwoShapesDiffer_AndEachStaysTheSame()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        LineProperties line = Line(SketchedLineStyle.Freehand) with { Sketch = new LineSketch(SketchedLineStyle.Freehand, null) };
        Add(scene.Presentation.Slides[0], PresetShape.Rectangle, line, 100, 50);
        Add(scene.Presentation.Slides[0], PresetShape.Rectangle, line, 100, 50);

        ScenePage page = scene.BuildSlide(0);

        PathId[] drawn = [.. page.Commands(Opcode.StrokePath).Select(static command => command.AsStrokePath().Path)];
        Assert.HasCount(2, drawn);
        Assert.AreNotEqual(drawn[0], drawn[1]);
        Assert.AreEqual(TestSceneEnvironment.Text(page), TestSceneEnvironment.Text(scene.BuildSlide(0)));
    }

    /// <summary>The file has the bends that the scene has, also of a shape in a group that is drawn at another size, so that the deck looks the same after it was saved (T10.13.03).</summary>
    [TestMethod]
    [DataRow(PresetShape.Ellipse, 200f, 100f, false)]
    [DataRow(PresetShape.Rectangle, 200f, 100f, true)]
    [DataRow(PresetShape.Plus, 120f, 100f, false)]
    [DataRow(PresetShape.Line, 300f, 0f, false)]
    [DataRow(PresetShape.Frame, 0f, 80f, false)]
    [Requirement("RR-FMT-025")]
    public void ASavedDeck_LooksTheSame(PresetShape preset, float width, float height, bool isInScaledGroup)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        Add(slide, preset, Line(SketchedLineStyle.Scribble), width, height);
        if (isInScaledGroup)
        {
            Add(slide, PresetShape.Ellipse, Line(SketchedLineStyle.Curved), width, height);
            ShapeGroup group = slide.Shapes.Group([.. slide.Shapes.Shapes]);
            group.Transform = group.Transform! with { Extent = new Size2D(Length.FromPoints(width * 2), Length.FromPoints(height * 3)) };
        }

        using var stream = new MemoryStream();
        scene.Presentation.Save(stream, DocumentFormat.Pptx);
        using var loaded = Presentation.Load(stream.ToArray());

        using RenderedImage before = slide.RenderToImage(new RasterOptions { Dpi = 96 });
        using RenderedImage after = loaded.Slides[0].RenderToImage(new RasterOptions { Dpi = 96 });
        int largest = 0;
        for (int y = 0; y < before.Pixels.Height; y++)
        {
            ReadOnlySpan<byte> expected = before.Pixels.GetRowSpan(y);
            ReadOnlySpan<byte> actual = after.Pixels.GetRowSpan(y);
            for (int x = 0; x < expected.Length; x++)
            {
                largest = Math.Max(largest, Math.Abs(expected[x] - actual[x]));
            }
        }

        Assert.IsLessThanOrEqualTo(2, largest);
    }

    /// <summary>The picture has ink where the scene has the sketched line and none where only the straight one would be.</summary>
    [TestMethod]
    public void ThePixels_ShowTheSketchedLine()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Add(scene.Presentation.Slides[0], PresetShape.Line, Line(SketchedLineStyle.Freehand) with { Width = Length.FromPoints(2) }, 300, 0);

        using RenderedImage image = scene.Presentation.Slides[0].RenderToImage(new RasterOptions { Dpi = 144 });

        var middles = new List<double>();
        for (int x = 140; x < 700; x += 20)
        {
            double weight = 0;
            double sum = 0;
            for (int y = 160; y < 240; y++)
            {
                ReadOnlySpan<byte> row = image.Pixels.GetRowSpan(y);
                double ink = 255 - row[x * (row.Length / image.Pixels.Width)];
                weight += ink;
                sum += ink * y;
            }

            Assert.IsGreaterThan(200.0, weight, $"nothing at {x}");
            middles.Add(sum / weight);
        }

        Assert.IsGreaterThan(1.5, middles.Max() - middles.Min());
    }

    private static LineProperties Line(SketchedLineStyle style)
    {
        return new LineProperties(Length.FromPoints(Width), fill: Fill.Solid(s_black), join: new RoundJoin(), sketch: new LineSketch(style, 7));
    }

    private static void Add(Slide slide, PresetShape preset, LineProperties line, float width, float height)
    {
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(preset, TestSceneEnvironment.Box(50, 100, width, height));
        shape.Format.Fill = Fill.None;
        shape.Format.Line = line;
    }

    private static float DistanceToBox(Vector2 point, float width, float height)
    {
        var inside = new Vector2(Math.Clamp(point.X, 0, width), Math.Clamp(point.Y, 0, height));
        float outside = Vector2.Distance(point, inside);
        return outside > 0 ? outside : Math.Min(Math.Min(point.X, width - point.X), Math.Min(point.Y, height - point.Y));
    }
}
