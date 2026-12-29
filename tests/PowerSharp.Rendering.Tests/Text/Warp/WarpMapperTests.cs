// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene.Warp;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Text.Warp;
using PowerSharp.RichText;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Text.Warp;

/// <summary>
/// How outlines are mapped through the envelopes of the presets (T12.11.02). The points come from the definitions of the presets in ECMA-376, worked out
/// by hand for the size of the box.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class WarpMapperTests
{
    // The outline of the letter is in font units of 1/1000 em, so its corners can lie a little beside the exact ones.
    private const float Tolerance = 0.05f;

    /// <summary>textTriangle of 400 by 200: the upper path goes from (0, 100) over (200, 0) to (400, 100), the lower one along y = 200.</summary>
    [TestMethod]
    [Requirement("FR-LYT-281")]
    [Requirement("FR-LYT-282")]
    public void TwoPaths_TheSquareFillsTheSpaceBetweenThem()
    {
        using TestSceneEnvironment scene = WarpScene.New("l", TextWarpPreset.Triangle, 400, 200);

        Path outline = Assert.ContainsSingle(WarpScene.GetOutlines(scene.BuildSlide(0)));

        AssertOutline(outline, [new(0, 100), new(200, 0), new(400, 100), new(400, 200), new(0, 200), new(0, 100)]);
    }

    /// <summary>
    /// textDeflateInflate of 400 by 200 with its adjust value 35000. The upper band is between y = 0 and the quadratic curve (0, 90), (200, 30),
    /// (400, 90), whose middle is at y = 60; the lower one between (0, 110), (200, 50), (400, 110) with its middle at y = 80 and y = 200.
    /// </summary>
    [TestMethod]
    [Requirement("FR-LYT-282")]
    public void FourPaths_EachLineFillsItsBand()
    {
        using TestSceneEnvironment scene = WarpScene.New("l\nl", TextWarpPreset.DeflateInflate, 400, 200);

        Path[] outlines = WarpScene.GetOutlines(scene.BuildSlide(0));

        Assert.HasCount(2, outlines);
        AssertOutline(outlines[0], [new(0, 0), new(400, 0), .. Curve(new(400, 90), new(200, 30), new(0, 90)), new(0, 0)]);
        AssertOutline(outlines[1], [.. Curve(new(0, 110), new(200, 50), new(400, 110)), new(400, 200), new(0, 200), new(0, 110)]);
    }

    /// <summary>
    /// textArchUp of 200 by 200 is the upper half of the circle around (100, 100) with the radius 100. The letter keeps its shape: it is turned around the
    /// middle of its advance, which lies on the circle, at half of its advance from the start of the path.
    /// </summary>
    [TestMethod]
    [Requirement("FR-LYT-282")]
    [Requirement("FR-LYT-283")]
    [DataRow(ParagraphAlignment.Left)]
    [DataRow(ParagraphAlignment.Center)]
    [DataRow(ParagraphAlignment.Right)]
    public void OnePath_TheSquareIsTurnedAsAWhole(ParagraphAlignment alignment)
    {
        using TestSceneEnvironment plain = WarpScene.New("l", null, 200, 200);
        using TestSceneEnvironment scene = WarpScene.New("l", TextWarpPreset.ArchUp, 200, 200, alignment);

        Path outline = Assert.ContainsSingle(WarpScene.GetOutlines(scene.BuildSlide(0)));
        Vector2[] corners = [.. outline.Points.ToArray().Distinct()];

        // l has an advance of 258 and a stem that is 88 wide in its middle (Noto Sans, 1000 units); 24 pt.
        Assert.HasCount(4, corners);
        var center = new Vector2(100, 100);
        float advance = 24 * 0.258f;
        float distance = alignment switch
        {
            ParagraphAlignment.Left => advance / 2,
            ParagraphAlignment.Right => (100 * MathF.PI) - (advance / 2),
            _ => 50 * MathF.PI,
        };
        (float sin, float cos) = MathF.SinCos(distance / 100);
        var up = new Vector2(-cos, -sin);
        Vector2 along = new(-up.Y, up.X);
        float[] across = [.. corners.Select(corner => Vector2.Dot(corner - center, along)).Order()];
        float[] heights = [.. corners.Select(corner => Vector2.Dot(corner - center, up)).Order()];
        Assert.AreEqual(-0.044f * 24, across[0], Tolerance);
        Assert.AreEqual(across[0], across[1], 0.02f);
        Assert.AreEqual(across[2], across[3], 0.02f);
        Assert.AreEqual(0.044f * 24, across[3], Tolerance);
        Assert.AreEqual(heights[0], heights[1], 0.02f);
        Assert.AreEqual(heights[2], heights[3], 0.02f);

        // The circle runs through the letter.
        Assert.IsTrue(heights[0] < 100 && heights[3] > 100);
    }

    /// <summary>
    /// Text goes along a path by its length. The curve is x = 100 t², a straight line that a point runs through faster and faster: its half is at
    /// t = 0.707 and not at t = 0.5, where x is 25.
    /// </summary>
    [TestMethod]
    [Requirement("FR-LYT-282")]
    public void Paths_AreMeasuredByTheirLength()
    {
        var guide = WarpGuide.Create(new PathBuilder().MoveTo(Vector2.Zero).QuadTo(Vector2.Zero, new Vector2(100, 0)).ToPath());

        Assert.AreEqual(100, guide.Length, 0.001);
        foreach (int part in new[] { 0, 10, 25, 50, 90, 100 })
        {
            Assert.AreEqual(part, guide.GetAt(part).Point.X, 0.01f);
        }
    }

    /// <summary>
    /// The second line of an arch follows the ellipse whose radii are longer by the distance of the lines. The curve that is everywhere as far away lies up to 2.3 pt away here:
    /// both have the same points at the ends and in the middle.
    /// </summary>
    [TestMethod]
    [Requirement("FR-LYT-282")]
    public void OtherLines_FollowAnEllipseWithLongerRadii()
    {
        const float Distance = 40;
        var center = new Vector2(200, 100);
        Assert.IsTrue(WarpPresets.TryEvaluate("textArchDown", [], new SizeF(400, 200), out IReadOnlyList<Path> paths));

        // The text stands on the inner side of this path, so the line below is at a negative distance.
        var guide = WarpGuide.Create(paths[0]);
        WarpGuide outer = guide.Offset(-Distance, center);

        for (int i = 0; i <= 20; i++)
        {
            Vector2 point = (outer.GetAt(outer.Length * i / 20).Point - center) / new Vector2(200 + Distance, 100 + Distance);
            Assert.AreEqual(1, point.Length(), 0.001f);
        }

        Assert.AreEqual(100 + Distance, outer.GetAt(outer.Length / 2).Point.Y - center.Y, 0.05f);
        Assert.IsGreaterThan(outer.Length + 1, guide.Offset(-Distance).Length);
    }

    /// <summary>A bent straight edge is within 0.02 pt of the exact curve wherever it is looked at.</summary>
    [TestMethod]
    [Requirement("FR-LYT-281")]
    public void BentOutlines_AreWithinTheTolerance()
    {
        var square = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new Vector2(1, 0)).LineTo(Vector2.One).LineTo(new Vector2(0, 1)).Close().ToPath();
        var builder = new PathBuilder();
        WarpMapping.Append(builder, square, Map);

        List<Vector2> bent = WarpScene.Sample(builder.ToPath());
        foreach (Vector2 point in WarpScene.Sample(square, 500))
        {
            Assert.IsLessThan(0.021f, WarpScene.GetDistance(bent, Map(point)), point.ToString());
        }

        static Vector2 Map(Vector2 point)
        {
            return new Vector2(400 * point.X, (200 * point.Y) + (30 * MathF.Sin(point.X * 4 * MathF.PI)));
        }
    }

    private static IEnumerable<Vector2> Curve(Vector2 start, Vector2 control, Vector2 end)
    {
        return Enumerable.Range(0, 101).Select(i => i / 100f).Select(t => ((1 - t) * (1 - t) * start) + (2 * t * (1 - t) * control) + (t * t * end));
    }

    /// <summary>Checks that an outline and a closed line cover each other.</summary>
    private static void AssertOutline(Path outline, Vector2[] expected)
    {
        List<Vector2> actual = WarpScene.Sample(outline);
        foreach (Vector2 point in expected)
        {
            Assert.IsLessThan(Tolerance, WarpScene.GetDistance(actual, point), "expected " + point);
        }

        foreach (Vector2 point in actual)
        {
            Assert.IsLessThan(Tolerance, WarpScene.GetDistance(expected, point), "drawn " + point);
        }
    }
}
