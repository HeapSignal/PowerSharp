// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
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

/// <summary>Shapes without width or height, and lines whose parts lie over each other. The places are those of the paths that PowerPoint 16.118 for macOS writes into a PDF file.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-SHP-007")]
public sealed class FlatOutlineTests
{
    private static readonly StrokeStyle s_style = new(2, StrokeCap.Flat, StrokeJoin.Round);

    /// <summary>A preset 72 pt high without width has the parts of one that is 72 pt wide: the frame is 9 pt thick, the chord starts at 45 degrees of a circle.</summary>
    [TestMethod]
    [DataRow(PresetShape.Frame, new[] { 0f, 9f, 63f, 72f })]
    [DataRow(PresetShape.SquareTabs, new[] { 0f, 5.09f, 66.91f, 72f })]
    [DataRow(PresetShape.MathNotEqual, new[] { 14.83f, 31.77f, 40.23f, 57.17f })]
    [DataRow(PresetShape.Chord, new[] { 61.46f, 0f })]
    [DataRow(PresetShape.Arc, new[] { 0f, 36f })]
    public void APresetWithoutWidth_IsAWholeOnePressedFlat(PresetShape preset, float[] places)
    {
        Vector2[] upright = Points(new SizeF(0, 72));
        Vector2[] level = Points(new SizeF(72, 0));

        Assert.IsTrue(upright.All(static point => point.X == 0) && level.All(static point => point.Y == 0));
        foreach (float place in places)
        {
            Assert.IsLessThan(0.01f, upright.Min(point => Math.Abs(point.Y - place)), $"{place}");
        }

        Vector2[] Points(SizeF size)
        {
            return [.. ShapeOutline.Of(PresetGeometry.Create(preset), size).Paths.SelectMany(static path => path.Path.Points.ToArray())];
        }
    }

    [TestMethod]
    public void AnOutlineOverItself_IsStrokedOnce()
    {
        var path = new PathBuilder().MoveTo(new(5, 0)).LineTo(new(5, 10)).LineTo(new(5, 0)).Close().MoveTo(new(5, 20)).LineTo(new(5, 40)).MoveTo(new(5, 30)).LineTo(new(5, 50)).ToPath();

        (GraphicsPath drawn, StrokeStyle style) = FlatOutline.Simplify(path, s_style);

        // The first part turns back at both ends, which makes them round; the others only end.
        Assert.AreSequenceEqual([new(5, 0.001f), new(5, 0), new(5, 10), new(5, 9.999f), new(5, 20), new(5, 50)], drawn.Points.ToArray());
        Assert.AreEqual(StrokeCap.Flat, style.Cap);
        Assert.AreEqual(StrokeJoin.Round, style.Join);
        Assert.AreEqual(2, style.Width);
    }

    /// <summary>An outline that turns back is over every miter limit, so only a round join reaches beyond its ends.</summary>
    [TestMethod]
    [DataRow(StrokeJoin.Round, StrokeCap.Round)]
    [DataRow(StrokeJoin.Miter, StrokeCap.Flat)]
    [DataRow(StrokeJoin.Bevel, StrokeCap.Flat)]
    public void TheEnds_AreThoseOfTheJoins(StrokeJoin join, StrokeCap cap)
    {
        var path = new PathBuilder().MoveTo(default).LineTo(new(9, 0)).Close().ToPath();

        Assert.AreEqual(cap, FlatOutline.Simplify(path, new StrokeStyle(2, StrokeCap.Flat, join)).Style.Cap);
    }

    /// <summary>A box pressed flat keeps its pointed corners, and lines that only lie over each other keep their caps.</summary>
    [TestMethod]
    public void TheEnds_OfABoxAndOfOpenLines()
    {
        var box = new PathBuilder().MoveTo(default).LineTo(new(9, 0)).LineTo(new(9, 0)).LineTo(default).LineTo(default).Close().ToPath();
        var lines = new PathBuilder().MoveTo(default).LineTo(new(9, 0)).MoveTo(new(9, 0)).LineTo(default).ToPath();
        var back = new PathBuilder().MoveTo(default).LineTo(new(9, 0)).LineTo(new(2, 0)).ToPath();

        GraphicsPath pointed = FlatOutline.Simplify(box, new StrokeStyle(2, StrokeCap.Flat, StrokeJoin.Miter)).Path;
        Assert.AreSequenceEqual([new(-1, 0), new(10, 0)], pointed.Points.ToArray());
        Assert.AreEqual(StrokeCap.Round, FlatOutline.Simplify(box, s_style).Style.Cap);
        Assert.AreEqual(StrokeCap.Flat, FlatOutline.Simplify(lines, s_style).Style.Cap);
        Assert.AreSequenceEqual([new(0, 0), new(9, 0), new(8.999f, 0)], FlatOutline.Simplify(back, s_style).Path.Points.ToArray());
    }

    /// <summary>
    /// Where the lines of presets 72 pt high without width end, with pointed joins of 2 pt: at the edges that are at least a third of the shape long the corners reach a point farther, and points and
    /// short edges are cut off. A connector has the round join at its corner alone. Measured in the pictures that PowerPoint 16.0 build 20729 exports.
    /// </summary>
    [TestMethod]
    [DataRow(PresetShape.Chevron, -1f, 73f)]
    [DataRow(PresetShape.Plus, -1f, 73f)]
    [DataRow(PresetShape.UpArrow, 0f, 73f)]
    [DataRow(PresetShape.DownArrow, -1f, 72f)]
    [DataRow(PresetShape.Star5, 0f, 72f)]
    [DataRow(PresetShape.MathPlus, 9.54f, 62.46f)]
    [DataRow(PresetShape.MathMinus, 26.53f, 45.47f)]
    public void TheEnds_ShowTheLongEdges(PresetShape preset, float top, float bottom)
    {
        GraphicsPath outline = ShapeOutline.Of(PresetGeometry.Create(preset), new SizeF(0, 72)).Paths.Single(static path => path.HasLine).Path;

        Vector2[] points = FlatOutline.Simplify(outline, new StrokeStyle(2, StrokeCap.Flat, StrokeJoin.Miter)).Path.Points.ToArray();

        Assert.AreEqual(top, points.Min(static point => point.Y), 0.01f);
        Assert.AreEqual(bottom, points.Max(static point => point.Y), 0.01f);
    }

    [TestMethod]
    public void AConnector_HasARoundJoinAtItsCornerOnly()
    {
        GraphicsPath outline = ShapeOutline.Of(PresetGeometry.Create(PresetShape.BentConnector2), new SizeF(0, 72)).Paths.Single().Path;

        (GraphicsPath drawn, StrokeStyle style) = FlatOutline.Simplify(outline, s_style);

        Assert.AreEqual(StrokeCap.Flat, style.Cap);
        Assert.AreEqual(new Vector2(0, 0), drawn.Points[1]);
        Assert.AreEqual(new Vector2(0, 72), drawn.Points[^1]);
        Assert.HasCount(3, drawn.Points.ToArray());
    }

    /// <summary>The frame, the bar and the lines of a preset are paths of their own. Without width they lie over each other and are one stroke; dashed or with a width they stay apart.</summary>
    [TestMethod]
    [DataRow(PresetShape.AccentBorderCallout1, 0, false, 1)]
    [DataRow(PresetShape.FlowChartOr, 0, false, 1)]
    [DataRow(PresetShape.FlowChartOr, 72, false, 2)]
    [DataRow(PresetShape.FlowChartOr, 0, true, 2)]
    public void PathsOverEachOther_AreStrokedOnce(PresetShape preset, double width, bool isDashed, int strokes)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        VectorShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddGeometry(preset, TestSceneEnvironment.Box(50, 100, width, 72));
        shape.Format.Line = new LineProperties(Length.FromPoints(2), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)), dash: isDashed ? new PresetDash(PresetLineDash.Dash) : null);

        ScenePage page = scene.BuildSlide(0);

        Assert.HasCount(strokes, page.Commands(Opcode.StrokePath).ToArray());
    }

    [TestMethod]
    public void OtherOutlines_StayAsTheyAre()
    {
        var box = new PathBuilder().MoveTo(default).LineTo(new(9, 0)).LineTo(new(9, 9)).Close().ToPath();
        var line = new PathBuilder().MoveTo(default).LineTo(new(4, 0)).LineTo(new(9, 0)).ToPath();
        var flat = new PathBuilder().MoveTo(default).LineTo(new(9, 0)).Close().ToPath();
        var dashed = new StrokeStyle(2, dashArray: [3, 1]);

        Assert.AreSame(box, FlatOutline.Simplify(box, s_style).Path);
        Assert.AreSame(line, FlatOutline.Simplify(line, s_style).Path);
        Assert.AreSame(flat, FlatOutline.Simplify(flat, dashed).Path);
        Assert.AreNotSame(flat, FlatOutline.Simplify(flat, s_style).Path);
    }

    /// <summary>The legs of open arrows at both ends of a short line meet, so all of it is one stroke. With another head, or dashed, every part is drawn by itself.</summary>
    [TestMethod]
    [Requirement("FR-SCN-104")]
    [DataRow(LineEndType.Arrow, false, 1)]
    [DataRow(LineEndType.Triangle, false, 2)]
    [DataRow(LineEndType.Arrow, true, 3)]
    public void OpenArrowsAtBothEnds_AreOneStrokeWithTheLine(LineEndType head, bool isDashed, int strokes)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        VectorShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddGeometry(PresetShape.Line, TestSceneEnvironment.Box(50, 100, 72, 0));
        shape.Format.Line = new LineProperties(
            Length.FromPoints(6),
            fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)),
            dash: isDashed ? new PresetDash(PresetLineDash.Dash) : null,
            head: new LineEnd(head, LineEndSize.Small, LineEndSize.Large),
            tail: new LineEnd(LineEndType.Arrow, LineEndSize.Small, LineEndSize.Large));

        ScenePage page = scene.BuildSlide(0);

        Assert.HasCount(strokes, page.Commands(Opcode.StrokePath).ToArray());
    }
}
