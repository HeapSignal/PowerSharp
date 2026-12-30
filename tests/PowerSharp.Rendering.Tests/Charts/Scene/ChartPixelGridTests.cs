// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Charts.Scene;

/// <summary>T25.15.01, RR-CHR-183: the places were read from pictures of PowerPoint for Windows at 1280 by 720.</summary>
[TestClass]
public sealed class ChartPixelGridTests
{
    private static readonly SizeF s_page = new(960, 540);

    // A line of 0.75 points is one pixel wide at 4 pixels for 3 points.
    [TestMethod]
    [DataRow(107.553, 107)]
    [DataRow(114.0, 114)]
    [DataRow(160.836, 160)]
    [DataRow(617.495, 617)]
    [DataRow(646.0, 646)]
    [DataRow(106.86, 106)]
    public void AlignLines_OnePixelWide_CoverThePixelOfTheirMiddle(double place, int pixel)
    {
        var corner = new Vector2(12, 7);
        float x = (float)(place * 0.75);
        var path = new PathBuilder().MoveTo(new(x - 12, 3)).LineTo(new(x - 12, 50.1f)).MoveTo(new(5, x - 7)).LineTo(new(20.3f, x - 7)).ToPath();

        ReadOnlySpan<Vector2> points = NewGrid().AlignLines(path, 0.75, corner).Points;

        Assert.AreEqual(pixel + 0.5, (points[0].X + 12) / 0.75, 1e-3);
        Assert.AreEqual(points[0].X, points[1].X);
        Assert.AreEqual(3, points[0].Y);
        Assert.AreEqual(50.1f, points[1].Y);
        Assert.AreEqual(pixel + 0.5, (points[2].Y + 7) / 0.75, 1e-3);
        Assert.AreEqual(20.3f, points[3].X);
    }

    [TestMethod]
    public void AlignLines_OtherPaths_StayAsTheyAre()
    {
        var slanted = new PathBuilder().MoveTo(new(1.1f, 2.2f)).LineTo(new(3.3f, 5.5f)).ToPath();
        var curve = new PathBuilder().MoveTo(new(1.1f, 2.2f)).QuadTo(new(2, 2), new(1.1f, 5.5f)).ToPath();

        CollectionAssert.AreEqual(slanted.Points.ToArray(), NewGrid().AlignLines(slanted, 0.75, default).Points.ToArray());
        Assert.AreSame(curve, NewGrid().AlignLines(curve, 0.75, default));
    }

    // Bars without a line, and then one with a white line, which is on the pixels 170 and 214.
    [TestMethod]
    [DataRow(159.04, 206.06, null, 159.0, 206.0)]
    [DataRow(218.76, 265.78, null, 219.0, 266.0)]
    [DataRow(278.48, 325.5, null, 278.0, 326.0)]
    [DataRow(420.6, 421.3, null, 420.6, 421.3)]
    [DataRow(170.4, 214.3, 0.7, 170.5, 214.5)]
    public void AlignBoxes_AreOnPixels(double from, double to, double? width, double first, double last)
    {
        (float left, float right) = ((float)(from * 0.75), (float)(to * 0.75));

        ReadOnlySpan<Vector2> points = NewGrid().AlignBoxes(ChartAreaLayout.GetOutline(new ChartRect(left, left, right - left, right - left)), width, default).Points;

        Assert.AreEqual(first, points[0].X / 0.75, 2e-3);
        Assert.AreEqual(first, points[0].Y / 0.75, 2e-3);
        Assert.AreEqual(last, points[2].X / 0.75, 2e-3);
        Assert.AreEqual(last, points[2].Y / 0.75, 2e-3);
    }

    [TestMethod]
    public void AlignBoxes_OtherShapes_StayAsTheyAre()
    {
        var path = new PathBuilder().MoveTo(new(1.1f, 2.2f)).LineTo(new(3.3f, 5.5f)).LineTo(new(8, 9)).LineTo(new(4, 1)).Close().ToPath();

        Assert.AreSame(path, NewGrid().AlignBoxes(path, null, default));
    }

    // The plot area of a 3D chart takes every pixel that it touches, but not one that it only reaches because of rounding (charts-axes, 621.059 pixels; charts-view3d).
    [TestMethod]
    [DataRow(102.23, 621.059, 102, 622)]
    [DataRow(101.985, 621.015, 102, 621)]
    [DataRow(101.97, 621.03, 101, 622)]
    [DataRow(102.0, 621.0, 102, 621)]
    public void Enclose_Area_IsWholePixels(double from, double to, int first, int last)
    {
        var corner = new Vector2(12, 7);
        var area = ChartRect.FromEdges((from * 0.75) - 12, (from * 0.75) - 7, (to * 0.75) - 12, (to * 0.75) - 7);

        ChartRect pixels = NewGrid().Enclose(area, corner);

        Assert.AreEqual(first, (pixels.X + 12) / 0.75, 1e-9);
        Assert.AreEqual(first, (pixels.Y + 7) / 0.75, 1e-9);
        Assert.AreEqual(last, (pixels.Right + 12) / 0.75, 1e-9);
        Assert.AreEqual(last, (pixels.Bottom + 7) / 0.75, 1e-9);
    }

    // Only an image has pixels, and a part of a page has them from the corner of the part.
    [TestMethod]
    public void Create_Region_CountsFromItsCorner()
    {
        Assert.IsNull(ChartPixelGrid.Create(s_page, null));
        var path = new PathBuilder().MoveTo(new(10.6f, 0)).LineTo(new(10.6f, 5)).ToPath();

        ReadOnlySpan<Vector2> points = ChartPixelGrid.Create(s_page, new RasterOptions { Dpi = 72, Region = new RectangleF(0.25f, 0, 100, 100) })!.AlignLines(path, 1, default).Points;

        Assert.AreEqual(10.75, points[0].X, 1e-3);
    }

    // The drawing entry points of images say what image it is; a scene for anything else has no pixels.
    [TestMethod]
    public void RasterDispatch_Session_KnowsTheImage()
    {
        using var deck = new ChartTestDeck();
        var image = new RasterOptions { Width = 1280 };

        using var dispatch = new RasterDispatch(deck.Presentation, image, new RenderOptions(), deck.Fonts);

        Assert.AreEqual(image, dispatch.Session.Options.ChartImage);
        Assert.IsNull(new RenderOptions().ChartImage);
    }

    private static ChartPixelGrid NewGrid()
    {
        return ChartPixelGrid.Create(s_page, new RasterOptions { Width = 1280 })!;
    }
}
