// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Xml.Linq;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>Image paints (T28.04.04, FR-XPS-046, SR-XPS-022).</summary>
[TestClass]
public sealed class XpsImagePaintWriterTests
{
    [TestMethod]
    [DataRow(ImageTileMode.None, "None")]
    [DataRow(ImageTileMode.Tile, "Tile")]
    [DataRow(ImageTileMode.FlipX, "FlipX")]
    [DataRow(ImageTileMode.FlipY, "FlipY")]
    [DataRow(ImageTileMode.FlipXY, "FlipXY")]
    public void TileMode_IsWrittenWithTheNaturalViewbox(ImageTileMode mode, string expected)
    {
        XElement brush = Brush(mode, ImageAlignment.TopLeft, 1f, Matrix3x2.Identity);

        Assert.AreEqual(expected, (string?)brush.Attribute("TileMode"));
        // A PNG file states whole pixels per metre, so its 96 dpi are 96.012.
        double[] viewbox = [.. ((string)brush.Attribute("Viewbox")!).Split(',').Select(part => double.Parse(part, CultureInfo.InvariantCulture))];
        Assert.AreEqual(20d, viewbox[2], 0.01);
        Assert.AreEqual(10d, viewbox[3], 0.01);
        Assert.AreEqual("Absolute", (string?)brush.Attribute("ViewboxUnits"));
    }

    [TestMethod]
    [DataRow(ImageAlignment.TopLeft, "10,20,30,15")]
    [DataRow(ImageAlignment.Top, "45,20,30,15")]
    [DataRow(ImageAlignment.Center, "45,52.5,30,15")]
    [DataRow(ImageAlignment.BottomRight, "80,85,30,15")]
    public void Viewport_IsTheScaledImageAtItsAlignmentInTheGeometry(ImageAlignment alignment, string expected)
    {
        // The geometry is 100 x 80 at (10, 20) points and the image 20 x 10 pixels at 96 dpi, which are 15 x 7.5 points, twice as large.
        XElement brush = Brush(ImageTileMode.Tile, alignment, 2f, Matrix3x2.Identity);

        Assert.AreEqual(expected, (string?)brush.Attribute("Viewport"));
        Assert.IsNull(brush.Attribute("Transform"));
    }

    [TestMethod]
    public void Transform_IsWrittenAndTheAlignmentFollowsIt()
    {
        XElement brush = Brush(ImageTileMode.Tile, ImageAlignment.TopLeft, 1f, Matrix3x2.CreateTranslation(5f, 7f));

        Assert.AreEqual("1,0,0,1,5,7", (string?)brush.Attribute("Transform"));
        Assert.AreEqual("5,13,15,7.5", (string?)brush.Attribute("Viewport"));
    }

    [TestMethod]
    public void Viewbox_OfAPatternFollowsTheResolutionOfTheFile()
    {
        // The list states 72 dpi and the file 96: a viewer reads the file, in which 20 pixels are 20 units.
        XElement brush = XpsTestExport.Run((builder, presentation) =>
        {
            ImageId image = builder.AddImage(XpsTestExport.Image(presentation, XpsTestExport.Picture(20, 10, jpeg: false, 96d), 20, 10, jpeg: false, 72f));
            XpsTestExport.Fill(builder, PatternPaint.FromImage(image, new RectangleF(0f, 0f, 16f, 8f)), 10f, 20f, 100f, 80f);
        }).One("ImageBrush");

        // A PNG file states whole pixels per metre, so its 96 dpi are 96.012.
        double[] viewbox = [.. ((string)brush.Attribute("Viewbox")!).Split(',').Select(part => double.Parse(part, CultureInfo.InvariantCulture))];
        Assert.AreEqual(20d, viewbox[2], 0.01);
        Assert.AreEqual(10d, viewbox[3], 0.01);
        Assert.AreEqual("0,0,16,8", (string?)brush.Attribute("Viewport"));
    }

    /// <summary>The tiles of a stroke start at the bounds of its path grown by half of its width, as in the rasterizers.</summary>
    [TestMethod]
    [Requirement("FR-DLS-036")]
    public void TheTilesOfAStroke_StartAtTheBoxOfTheStroke()
    {
        XElement brush = XpsTestExport.Run((builder, presentation) =>
        {
            ImageId image = builder.AddImage(XpsTestExport.Image(presentation, XpsTestExport.Picture(20, 10, jpeg: false, 96d), 20, 10, jpeg: false, 96f));
            builder.StrokePath(builder.AddPath(XpsTestExport.Box(20f, 25f, 100f, 80f)), builder.AddStroke(new StrokeStyle(6f)), builder.AddPaint(new ImagePaint(image, ImageTileMode.Tile)));
        }).One("ImageBrush");

        Assert.StartsWith("17,22,", (string?)brush.Attribute("Viewport"));
    }

    private static XElement Brush(ImageTileMode mode, ImageAlignment alignment, float scale, Matrix3x2 transform)
    {
        return XpsTestExport.Run((builder, presentation) =>
        {
            ImageId image = builder.AddImage(XpsTestExport.Image(presentation, XpsTestExport.Picture(20, 10, jpeg: false, 96d), 20, 10, jpeg: false, 96f));
            XpsTestExport.Fill(builder, new ImagePaint(image, mode, alignment, scale, scale, transform), 10f, 20f, 100f, 80f);
        }).One("ImageBrush");
    }
}
