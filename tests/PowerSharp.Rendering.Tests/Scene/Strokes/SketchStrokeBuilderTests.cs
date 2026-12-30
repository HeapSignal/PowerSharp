// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.IO.Compression;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Scene.Strokes;

/// <summary>Sketched lines (T10.13.03). The limits are those of the shapes that PowerPoint 16.118 for macOS sketched itself.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-FMT-025")]
[Requirement("FR-SCN-107")]
public sealed class SketchStrokeBuilderTests
{
    private static readonly GraphicsPath s_box = new PathBuilder().MoveTo(default).LineTo(new(200, 0)).LineTo(new(200, 100)).LineTo(new(0, 100)).Close().ToPath();
    private static readonly GraphicsPath s_line = new PathBuilder().MoveTo(new(10, 20)).LineTo(new(310, 20)).ToPath();

    private static GraphicsPath Build(GraphicsPath path, SketchedLineStyle type, uint? seed = 7, uint shapeId = 4)
    {
        return SketchStrokeBuilder.Build(path, new LineSketch(type, seed), shapeId);
    }

    private static Vector2[] Flatten(GraphicsPath path)
    {
        var points = new ArrayBufferWriter<Vector2>();
        Flattener.Flatten(path, 0.05f, points, new ArrayBufferWriter<FlatSubpath>());
        return points.WrittenSpan.ToArray();
    }

    /// <summary>A longer side has more curves in two of the styles, and a side of the third is one curve.</summary>
    [TestMethod]
    [DataRow(SketchedLineStyle.Curved, 54f, 1, 4.8f)]
    [DataRow(SketchedLineStyle.Curved, 300f, 1, 13.34f)]
    [DataRow(SketchedLineStyle.Freehand, 54f, 1, 2.7f)]
    [DataRow(SketchedLineStyle.Freehand, 110f, 2, 2.7f)]
    [DataRow(SketchedLineStyle.Freehand, 300f, 6, 2.5f)]
    [DataRow(SketchedLineStyle.Scribble, 42f, 1, 5f)]
    [DataRow(SketchedLineStyle.Scribble, 90f, 2, 5.4f)]
    [DataRow(SketchedLineStyle.Scribble, 240f, 6, 4.8f)]
    public void AStraightSide_BecomesAChainOfCurves(SketchedLineStyle type, float length, int curves, float height)
    {
        var line = new PathBuilder().MoveTo(new(10, 20)).LineTo(new(10 + length, 20)).ToPath();
        float highest = 0;
        for (uint seed = 1; seed <= 40; seed++)
        {
            GraphicsPath sketched = Build(line, type, seed);

            Assert.AreSequenceEqual([PathVerb.MoveTo, .. Enumerable.Repeat(PathVerb.CubicTo, curves)], sketched.Verbs.ToArray());
            Assert.AreEqual(new Vector2(10, 20), sketched.Points[0]);
            Assert.AreEqual(new Vector2(10 + length, 20), sketched.Points[^1]);
            for (int i = 3; i < sketched.Points.Length; i += 3)
            {
                Assert.AreEqual(20, sketched.Points[i].Y, 1e-4, "The curves meet on the side.");
            }

            for (int i = 3; i < sketched.Points.Length - 1; i += 3)
            {
                Assert.IsLessThan(1e-3f, Vector2.Distance(sketched.Points[i] - sketched.Points[i - 1], sketched.Points[i + 1] - sketched.Points[i]), "The curves meet smoothly.");
            }

            highest = Math.Max(highest, sketched.Points.ToArray().Max(static point => Math.Abs(point.Y - 20)));
        }

        Assert.IsLessThanOrEqualTo(height, highest);
        Assert.IsGreaterThan(height * 0.85f, highest);
    }

    /// <summary>The corners stay, and the closing side is bent as the others are.</summary>
    [TestMethod]
    public void TheCornersOfABox_Stay()
    {
        GraphicsPath sketched = Build(s_box, SketchedLineStyle.Curved);

        Assert.AreSequenceEqual([PathVerb.MoveTo, PathVerb.CubicTo, PathVerb.CubicTo, PathVerb.CubicTo, PathVerb.CubicTo, PathVerb.Close], sketched.Verbs.ToArray());
        Assert.AreSequenceEqual([new(0, 0), new(200, 0), new(200, 100), new(0, 100), new(0, 0)], sketched.Points.ToArray().Where(static (_, index) => index % 3 == 0));
    }

    [TestMethod]
    [DataRow(SketchedLineStyle.Curved, 0.0889f)]
    [DataRow(SketchedLineStyle.Freehand, 0.1f)]
    [DataRow(SketchedLineStyle.Scribble, 0.127f)]
    public void ACurvedSide_KeepsItsEnds_AndMovesItsControlPoints(SketchedLineStyle type, float share)
    {
        var curve = new PathBuilder().MoveTo(default).CubicTo(new(0, 40), new(60, 100), new(300, 100)).QuadTo(new(400, 100), new(400, 0)).ToPath();

        GraphicsPath sketched = Build(curve, type);

        Assert.AreSequenceEqual([PathVerb.MoveTo, PathVerb.CubicTo, PathVerb.CubicTo], sketched.Verbs.ToArray());
        Vector2[] still = [default, new(0, 40), new(60, 100), new(300, 100), new(300 + (200 / 3f), 100), new(400, 200 / 3f), new(400, 0)];
        for (int i = 0; i < still.Length; i++)
        {
            float moved = Vector2.Distance(still[i], sketched.Points[i]);
            float most = i % 3 == 0 ? 1e-3f : share * Vector2.Distance(still[i / 3 * 3], still[(i / 3 * 3) + 3]);
            Assert.IsLessThanOrEqualTo(most, moved, $"{i}");
            Assert.IsTrue(i % 3 == 0 || moved > 0, $"{i}");
        }
    }

    [TestMethod]
    public void TheSameSeed_GivesTheSameLine()
    {
        foreach (SketchedLineStyle type in new[] { SketchedLineStyle.Curved, SketchedLineStyle.Freehand, SketchedLineStyle.Scribble })
        {
            Vector2[] first = Build(s_box, type).Points.ToArray();

            CollectionAssert.AreEqual(first, Build(s_box, type, shapeId: 99).Points.ToArray());
            CollectionAssert.AreNotEqual(first, Build(s_box, type, seed: 8).Points.ToArray());
        }
    }

    [TestMethod]
    public void WithoutASeed_TheShapeGivesIt()
    {
        CollectionAssert.AreEqual(Build(s_box, SketchedLineStyle.Freehand, seed: 4).Points.ToArray(), Build(s_box, SketchedLineStyle.Freehand, seed: null, shapeId: 4).Points.ToArray());
        Assert.IsFalse(Build(s_box, SketchedLineStyle.Freehand, seed: 0).IsEmpty);
    }

    /// <summary>The numbers of the generator are fixed, so that a deck looks the same with every version.</summary>
    [TestMethod]
    public void TheNoise_IsThatOfTheSeed()
    {
        float[] heights = [.. Build(s_line, SketchedLineStyle.Freehand, seed: 1).Points.ToArray().Where(static (_, index) => index % 3 == 1).Select(static point => MathF.Round(point.Y, 2))];

        CollectionAssert.AreEqual(Expected, heights, string.Join(", ", heights));
    }

    private static float[] Expected => [19.84f, 18.99f, 18.59f, 22.08f, 18.09f, 22.4f];

    [TestMethod]
    public void AClosedOutline_StaysClosed()
    {
        GraphicsPath circle = ShapeOutline.Of(new PresetGeometry(PresetShape.Ellipse, []), new SizeF(100, 100)).Paths[0].Path;

        GraphicsPath sketched = Build(circle, SketchedLineStyle.Freehand);

        Assert.AreEqual(PathVerb.Close, sketched.Verbs[^1]);
        Assert.IsLessThan(1e-3f, Vector2.Distance(sketched.Points[0], sketched.Points[^1]));
        Assert.IsTrue(Flatten(sketched).All(static point => Math.Abs(Vector2.Distance(point, new Vector2(50, 50)) - 50) < 7.1f));
    }

    [TestMethod]
    public void ALineWithoutSketch_IsThePathItself()
    {
        Assert.AreSame(s_box, SketchStrokeBuilder.Build(s_box, null, 4));
        Assert.AreSame(s_box, Build(s_box, SketchedLineStyle.None));
    }

    [TestMethod]
    public void VeryLongAndVeryShortOutlines_AreDrawn()
    {
        var far = new PathBuilder().MoveTo(default).LineTo(new(4_000_000, 0)).ToPath();
        var dot = new PathBuilder().MoveTo(new(5, 5)).LineTo(new(5, 5)).ToPath();

        Assert.IsLessThan(31_000, Build(far, SketchedLineStyle.Freehand).Points.Length);
        Assert.IsTrue(Build(dot, SketchedLineStyle.Freehand).Points.ToArray().All(static point => point == new Vector2(5, 5)));
    }

    [TestMethod]
    public void AShape_IsDrawnWithItsSketchedLine_AndMeasuredWithIt()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        VectorShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 100, 100, 200, 100);
        shape.Format.Fill = Fill.None;
        shape.Format.Line = new LineProperties(width: Length.FromPoints(2), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)), join: new RoundJoin(), sketch: new LineSketch(SketchedLineStyle.Freehand, 7), alignment: PenAlignment.Inset);

        ScenePage page = scene.BuildSlide(0);

        GraphicsPath drawn = page.DisplayList.Resources.Paths[page.Commands(Opcode.StrokePath).Single().AsStrokePath().Path];
        Assert.HasCount(1 + (3 * (4 + 2 + 4 + 2)), drawn.Points.ToArray());
        RectangleF visual = page.Metrics.Find(ElementRef.Of(shape))!.VisualBounds;
        Assert.AreEqual(100 + drawn.Bounds.X, visual.X, 1.1);
        Assert.AreEqual(drawn.Bounds.Width, visual.Width, 2.2);
        Assert.AreEqual(TestSceneEnvironment.Text(page), TestSceneEnvironment.Text(scene.BuildSlide(0)));
        scene.Sink.AssertNone();
    }

    /// <summary>PowerPoint writes the bent sides as the geometry of the shape and the outline without them beside the line. They are bent once, and a geometry that somebody sets later is bent anew.</summary>
    [TestMethod]
    [DataRow(false, PathVerb.LineTo)]
    [DataRow(true, PathVerb.CubicTo)]
    public void AGeometryThatIsBentInTheFile_IsDrawnAsItIs(bool isEdited, PathVerb verb)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        VectorShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 100, 100, 300, 100);
        shape.Format.Line = new LineProperties(width: Length.FromPoints(2), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)), sketch: new LineSketch(SketchedLineStyle.Freehand, 7));
        using var stream = new MemoryStream();
        scene.Presentation.Save(stream, DocumentFormat.Pptx);
        ReplaceBends(stream, "<a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:lnTo><a:pt x=\"300\" y=\"100\"/></a:lnTo>");
        using var deck = Presentation.Load(stream.ToArray());
        shape = (VectorShape)deck.Slides[0].Shapes.Shapes.Single();
        Assert.IsInstanceOfType<PresetGeometry>(shape.Geometry);
        if (isEdited)
        {
            shape.Geometry = CustomGeometry.FromSvgPathData("M0,0 L300,100");
        }

        using var session = RenderSession.Create(deck, new RenderOptions(), scene.Fonts);
        ScenePage page = session.BuildPage(new PageRef(ScenePageKind.Slide, 0, ElementRef.Of(deck.Slides[0])));

        GraphicsPath drawn = page.DisplayList.Resources.Paths[page.Commands(Opcode.StrokePath).Single().AsStrokePath().Path];
        Assert.AreEqual(verb, drawn.Verbs[1]);
    }

    private static void ReplaceBends(MemoryStream file, string commands)
    {
        using var zip = new ZipArchive(file, ZipArchiveMode.Update, leaveOpen: true);
        ZipArchiveEntry entry = zip.GetEntry("ppt/slides/slide1.xml")!;
        string slide;
        using (var reader = new StreamReader(entry.Open()))
        {
            slide = reader.ReadToEnd();
        }

        int start = slide.IndexOf("<a:pathLst>", StringComparison.Ordinal);
        int end = slide.IndexOf("</a:pathLst>", StringComparison.Ordinal);
        entry.Delete();
        using var writer = new StreamWriter(zip.CreateEntry("ppt/slides/slide1.xml").Open());
        writer.Write(slide[..start] + "<a:pathLst><a:path w=\"300\" h=\"100\">" + commands + "</a:path>" + slide[end..]);
    }
}
