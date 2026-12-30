// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Globalization;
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
    [DataRow(SketchedLineStyle.Curved, 54f, 1, 1, 4.86f)]
    [DataRow(SketchedLineStyle.Curved, 300f, 1, 1, 13.39f)]
    [DataRow(SketchedLineStyle.Freehand, 54f, 1, 1, 2.7f)]
    [DataRow(SketchedLineStyle.Freehand, 110f, 2, 2, 2.92f)]
    [DataRow(SketchedLineStyle.Freehand, 300f, 5, 7, 5.09f)]
    [DataRow(SketchedLineStyle.Scribble, 42f, 1, 1, 5.04f)]
    [DataRow(SketchedLineStyle.Scribble, 90f, 2, 2, 5.72f)]
    [DataRow(SketchedLineStyle.Scribble, 240f, 5, 7, 11f)]
    public void AStraightSide_BecomesAChainOfCurves(SketchedLineStyle type, float length, int fewest, int most, float height)
    {
        var line = new PathBuilder().MoveTo(new(10, 20)).LineTo(new(10 + length, 20)).ToPath();
        float highest = 0;
        for (uint seed = 1; seed <= 40; seed++)
        {
            GraphicsPath sketched = Build(line, type, seed);

            Assert.IsInRange(fewest, most, sketched.Verbs.Length - 1);
            Assert.AreSequenceEqual([PathVerb.MoveTo, .. Enumerable.Repeat(PathVerb.CubicTo, sketched.Verbs.Length - 1)], sketched.Verbs.ToArray());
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
        Assert.IsGreaterThan(height * 0.6f, highest);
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
    [DataRow(SketchedLineStyle.Curved, 0.2f)]
    [DataRow(SketchedLineStyle.Freehand, 0.25f)]
    [DataRow(SketchedLineStyle.Scribble, 0.3f)]
    public void ACurvedSide_KeepsItsEnds_AndMovesItsControlPoints(SketchedLineStyle type, float share)
    {
        var curve = new PathBuilder().MoveTo(default).CubicTo(new(0, 40), new(60, 100), new(300, 100)).QuadTo(new(400, 100), new(400, 0)).ToPath();

        GraphicsPath sketched = Build(curve, type);

        Assert.AreSequenceEqual([PathVerb.MoveTo, PathVerb.CubicTo, PathVerb.CubicTo], sketched.Verbs.ToArray());
        Vector2[] still = [default, new(0, 40), new(60, 100), new(300, 100), new(300 + (200 / 3f), 100), new(400, 200 / 3f), new(400, 0)];
        for (int i = 0; i < still.Length; i++)
        {
            float moved = Vector2.Distance(still[i], sketched.Points[i]);
            float most = i % 3 == 0 ? 1e-3f : (share * Math.Min(Vector2.Distance(still[(i / 3 * 3) + 1], still[(i / 3 * 3) + 2]), Vector2.Distance(still[(i / 3 * 3) + 2], still[(i / 3 * 3) + 3]))) + 1e-3f;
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

    /// <summary>
    /// The points that PowerPoint 16.0 for Windows wrote for these outlines into a PDF file, in points from the corner of the shape. Not all are here that were compared: 1,026 of 1,029 outlines had
    /// every point within 0.06 pt (T24.23.03).
    /// </summary>
    [TestMethod]
    [DataRow(SketchedLineStyle.Curved, 1u, "rect 100 60", "0.00,0.00 40.89,-4.66 53.47,-8.78 100.00,0.00 105.05,20.68 99.88,34.43 100.00,60.00 59.25,56.92 22.40,68.79 0.00,60.00 3.94,39.54 -4.00,22.45 0.00,0.00")]
    [DataRow(SketchedLineStyle.Freehand, 1u, "rect 100 60", "0.00,0.00 22.90,1.55 26.09,-2.12 48.00,0.00 69.91,2.12 75.85,-0.28 100.00,0.00 98.86,6.85 100.57,22.60 100.00,31.20 99.43,39.80 100.04,52.47 100.00,60.00 81.57,60.86 69.05,57.86 53.00,60.00 36.95,62.14 22.33,58.59 0.00,60.00 -1.12,52.57 -0.39,39.79 0.00,30.00 0.39,20.21 1.03,10.99 0.00,0.00")]
    [DataRow(SketchedLineStyle.Freehand, 1u, "rect 300 60", "0.00,0.00 20.73,0.15 23.94,1.28 44.00,0.00 64.06,-1.28 76.15,1.32 88.00,0.00 99.85,-1.32 124.11,-0.74 144.00,0.00 163.89,0.74 174.34,-1.36 194.00,0.00 213.66,1.36 228.05,1.16 238.00,0.00 247.95,-1.16 283.12,-2.86 300.00,0.00 300.17,13.38 299.20,18.22 300.00,28.20 300.80,38.18 301.40,47.90 300.00,60.00 275.73,58.21 270.32,61.59 244.00,60.00 217.68,58.41 218.69,61.10 194.00,60.00 169.31,58.90 154.44,60.37 138.00,60.00 121.56,59.63 105.59,60.76 91.00,60.00 76.41,59.24 35.81,56.45 0.00,60.00 0.64,47.95 0.59,43.70 0.00,30.00 -0.59,16.30 1.29,6.24 0.00,0.00")]
    [DataRow(SketchedLineStyle.Scribble, 2u, "rect 100 60", "0.00,0.00 8.02,-0.85 23.37,1.02 30.33,0.00 37.30,-1.02 55.72,3.29 63.67,0.00 71.61,-3.29 92.59,2.90 100.00,0.00 103.07,8.12 97.43,16.55 100.00,28.80 102.57,41.05 96.79,51.48 100.00,60.00 91.85,63.05 79.97,56.82 69.67,60.00 59.37,63.18 47.49,57.08 38.33,60.00 29.18,62.92 9.00,57.74 0.00,60.00 -1.84,47.00 0.79,36.31 0.00,28.80 -0.79,21.29 2.79,7.82 0.00,0.00")]
    [DataRow(SketchedLineStyle.Scribble, 1u, "rect 200 60", "0.00,0.00 9.08,-0.85 23.12,4.12 36.00,0.00 48.88,-4.12 54.42,3.36 72.00,0.00 89.58,-3.36 102.01,1.74 116.00,0.00 129.99,-1.74 138.26,2.14 156.00,0.00 173.74,-2.14 190.05,0.72 200.00,0.00 203.56,10.90 199.56,20.65 200.00,30.00 200.44,39.35 198.63,48.50 200.00,60.00 190.92,62.51 182.56,56.16 166.00,60.00 149.44,63.84 136.41,56.07 128.00,60.00 119.59,63.93 107.94,59.60 88.00,60.00 68.06,60.40 59.64,57.41 44.00,60.00 28.36,62.59 20.69,58.75 0.00,60.00 -0.59,51.81 3.05,35.41 0.00,28.80 -3.05,22.19 1.51,12.13 0.00,0.00")]
    [DataRow(SketchedLineStyle.Curved, 1u, "rect 600 300", "0.00,0.00 211.12,5.21 303.87,-5.25 600.00,0.00 599.98,68.68 609.74,154.70 600.00,300.00 349.17,304.38 272.35,294.39 0.00,300.00 -8.35,159.37 -2.57,46.14 0.00,0.00")]
    [DataRow(SketchedLineStyle.Curved, 4294967295u, "rect 100 60", "0.00,0.00 27.76,6.86 84.86,8.25 100.00,0.00 94.69,14.13 97.97,31.74 100.00,60.00 63.06,58.30 16.92,60.48 0.00,60.00 0.49,42.82 -0.58,7.33 0.00,0.00")]
    [DataRow(SketchedLineStyle.Curved, 8u, "ellipse 78 118", "0.00,59.00 0.43,26.17 16.97,-1.09 39.00,0.00 61.22,-2.24 80.56,23.91 78.00,59.00 79.05,91.38 63.70,115.28 39.00,118.00 14.59,120.97 1.35,93.26 0.00,59.00")]
    [DataRow(SketchedLineStyle.Curved, 9u, "open 78 118", "0.00,118.00 10.85,15.59 32.90,-0.77 39.00,59.00 45.78,75.99 53.65,95.20 58.00,100.00 60.16,83.11 71.88,11.17 78.00,0.00")]
    [DataRow(SketchedLineStyle.Freehand, 17u, "ellipse 78 118", "0.00,59.00 -0.58,25.35 18.61,-0.57 39.00,0.00 59.18,0.46 76.46,21.34 78.00,59.00 79.67,89.90 62.83,116.09 39.00,118.00 21.78,111.87 -1.43,92.66 0.00,59.00")]
    [DataRow(SketchedLineStyle.Freehand, 18u, "open 78 118", "0.00,118.00 8.27,18.34 26.91,4.63 39.00,59.00 44.99,74.61 52.21,85.51 58.00,100.00 62.86,85.04 61.73,76.11 67.40,53.00 73.07,29.89 73.10,22.28 78.00,0.00")]
    [DataRow(SketchedLineStyle.Scribble, 26u, "ellipse 78 118", "0.00,59.00 -0.37,25.08 22.55,3.49 39.00,0.00 55.58,-3.81 77.41,20.71 78.00,59.00 76.48,90.82 58.18,118.93 39.00,118.00 22.79,122.71 2.12,88.34 0.00,59.00")]
    [DataRow(SketchedLineStyle.Scribble, 27u, "open 78 118", "0.00,118.00 12.99,18.47 31.34,-0.34 39.00,59.00 48.26,76.15 44.25,81.64 58.00,100.00 57.78,88.69 62.97,75.18 64.67,66.67 66.36,58.15 69.61,43.18 71.13,34.33 72.66,25.49 77.83,13.20 78.00,0.00")]
    public void TheOutline_IsThatOfPowerPoint(SketchedLineStyle type, uint seed, string outline, string expected)
    {
        string[] parts = outline.Split(' ');
        var size = new SizeF(float.Parse(parts[1], CultureInfo.InvariantCulture), float.Parse(parts[2], CultureInfo.InvariantCulture));
        GraphicsPath path = parts[0] switch
        {
            "rect" => ShapeOutline.Of(new PresetGeometry(PresetShape.Rectangle, []), size).Paths[0].Path,
            "ellipse" => ShapeOutline.Of(new PresetGeometry(PresetShape.Ellipse, []), size).Paths[0].Path,
            _ => new PathBuilder().MoveTo(new(0, 118)).CubicTo(new(10, 20), new(30, 0), new(39, 59)).LineTo(new(58, 100)).LineTo(new(78, 0)).ToPath(),
        };

        Vector2[] points = [.. expected.Split(' ').Select(static point => point.Split(',')).Select(static point => new Vector2(float.Parse(point[0], CultureInfo.InvariantCulture), float.Parse(point[1], CultureInfo.InvariantCulture)))];
        Vector2[] actual = Build(path, type, seed).Points.ToArray();

        Assert.HasCount(points.Length, actual);
        for (int i = 0; i < points.Length; i++)
        {
            Assert.IsLessThan(0.03f, Vector2.Distance(points[i], actual[i]), $"{i}: {points[i]} is {actual[i]}");
        }
    }

    /// <summary>PowerPoint takes a curve whose control points are on the line between its ends for a straight side.</summary>
    [TestMethod]
    public void ACurveWithoutHeight_IsAStraightSide()
    {
        var curve = new PathBuilder().MoveTo(default).CubicTo(new(20, 0), new(50, 0), new(100, 0)).ToPath();
        var line = new PathBuilder().MoveTo(default).LineTo(new(100, 0)).ToPath();

        CollectionAssert.AreEqual(Build(line, SketchedLineStyle.Freehand).Points.ToArray(), Build(curve, SketchedLineStyle.Freehand).Points.ToArray());
    }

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
        Assert.IsGreaterThan(1 + (3 * 4), drawn.Points.Length);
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
