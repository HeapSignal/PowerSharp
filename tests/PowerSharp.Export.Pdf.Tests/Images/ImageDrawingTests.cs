// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Images;

[TestClass]
public sealed class ImagePaintWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-133")]
    [DataRow(ImageTileMode.Tile, "/BBox[0 0 7.5 7.5]/XStep 7.5/YStep 7.5", 1)]
    [DataRow(ImageTileMode.FlipX, "/BBox[0 0 15 7.5]/XStep 15/YStep 7.5", 2)]
    [DataRow(ImageTileMode.FlipXY, "/BBox[0 0 15 15]/XStep 15/YStep 15", 4)]
    public void TiledPaint_IsAPatternWithOneTwoOrFourCopies(ImageTileMode mode, string cell, int copies)
    {
        using var pictures = new PictureDeck();

        // 10 x 10 pixels at 96 dpi are 7.5 x 7.5 points.
        byte[] file = Fill(pictures, mode);

        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/PatternType 1", text);
        Assert.Contains(cell, text);
        string tile = ExportedPdf.TopLevelStreams(file).Where(static s => s.Dictionary.Contains("/PatternType 1", StringComparison.Ordinal))
            .Select(static s => System.Text.Encoding.ASCII.GetString(s.Data)).Single();
        Assert.AreEqual(copies, tile.Split("Do\n").Length - 1);
    }

    [TestMethod]
    [Requirement("FR-PDF-133")]
    public void PaintThatDoesNotTile_IsOneClippedDo()
    {
        using var pictures = new PictureDeck();

        byte[] file = Fill(pictures, ImageTileMode.None);

        Assert.DoesNotContain("/PatternType", TestDeck.ExportedPdfText(file));
        string content = ExportedPdf.ContentStreams(file).Single();
        Assert.Contains("W\nn\n", content);
        Assert.Contains("/Im1 Do\n", content);
    }

    // The faces of a 3D bar are pictures with a translucent shade over each: the next picture was as translucent as the shade before it.
    [TestMethod]
    [Requirement("FR-PDF-096")]
    public void PictureAfterATranslucentFill_IsOpaque()
    {
        using var pictures = new PictureDeck();
        var builder = new DisplayListBuilder(new SizeF(200, 200));
        PathId square = builder.AddPath(new PathBuilder().MoveTo(new Vector2(20, 20)).LineTo(new Vector2(120, 20)).LineTo(new Vector2(120, 90)).Close().ToPath());
        PaintId shade = builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 0f, 0.25f)));
        builder.FillPath(square, shade);
        ImageId image = builder.AddImage(pictures.Png(10, 10, static (x, y) => ((byte)(25 * x), (byte)(25 * y), 0, 255)));
        builder.FillPath(square, builder.AddPaint(new ImagePaint(image, ImageTileMode.None)));

        byte[] file = ExportedPdf.Export([builder.Build()], pictures.Settings(null));

        string text = TestDeck.ExportedPdfText(file);
        string content = ExportedPdf.ContentStreams(file).Single(static stream => stream.Contains("/GS1 gs", StringComparison.Ordinal));
        int fill = content.IndexOf("\nf\n", StringComparison.Ordinal);
        int second = content.IndexOf("/GS2 gs", StringComparison.Ordinal);
        Assert.IsGreaterThan(fill, second, content);
        Assert.IsGreaterThan(second, content.IndexOf(" Do\n", StringComparison.Ordinal), content);
        Assert.Contains("/ca 0.25", text);
        Assert.Contains("/ca 1", text);
    }

    /// <summary>A tile of 0.75 points is less than a pixel at 72 dpi, but the shape is not empty for that.</summary>
    [TestMethod]
    [Requirement("FR-PDF-133")]
    [Requirement("FR-PDF-158")]
    public void TextureOfOnePixel_FillsItsShapeAtAnyResolution()
    {
        using var pictures = new PictureDeck();

        byte[] file = Fill(pictures, ImageTileMode.Tile, 1, 72f);

        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/PatternType 1", text);
        Assert.Contains("/Width 1/Height 1/", text);
    }

    /// <summary>The tiles of a stroke start at the bounds of its path grown by half of its width, as in the rasterizers.</summary>
    [TestMethod]
    [Requirement("FR-DLS-036")]
    public void TheTilesOfAStroke_StartAtTheBoxOfTheStroke()
    {
        using var pictures = new PictureDeck();
        string[] matrices = [.. Enumerable.Range(0, 2).Select(index =>
        {
            bool isStroke = index == 0;
            var builder = new DisplayListBuilder(new SizeF(200, 200));
            PaintId paint = builder.AddPaint(new ImagePaint(builder.AddImage(pictures.Png(10, 10, static (x, y) => ((byte)(25 * x), (byte)(25 * y), 0, 255))), ImageTileMode.Tile));
            Vector2 corner = isStroke ? new Vector2(20, 25) : new Vector2(17, 22);
            PathId path = builder.AddPath(new PathBuilder().MoveTo(corner).LineTo(corner + new Vector2(60, 0)).LineTo(corner + new Vector2(60, 40)).LineTo(corner + new Vector2(0, 40)).Close().ToPath());
            if (isStroke)
            {
                builder.StrokePath(path, builder.AddStroke(new StrokeStyle(6f)), paint);
            }
            else
            {
                builder.FillPath(path, paint);
            }

            string text = TestDeck.ExportedPdfText(ExportedPdf.Export([builder.Build()], pictures.Settings(null)));
            return Regex.Match(text, @"/PatternType 1.*?/Matrix\[([^\]]*)\]", RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5)).Groups[1].Value;
        })];

        Assert.AreNotEqual(string.Empty, matrices[0]);
        Assert.AreEqual(matrices[1], matrices[0]);
    }

    private static byte[] Fill(PictureDeck pictures, ImageTileMode mode, int size = 10, float? resolution = null)
    {
        var builder = new DisplayListBuilder(new SizeF(200, 200));
        ImageId image = builder.AddImage(pictures.Png(size, size, static (x, y) => ((byte)(25 * x), (byte)(25 * y), 0, 255)));
        PaintId paint = builder.AddPaint(new ImagePaint(image, mode));
        PathId path = builder.AddPath(new PathBuilder().MoveTo(new Vector2(20, 20)).LineTo(new Vector2(120, 20)).LineTo(new Vector2(120, 90)).Close().ToPath());
        builder.FillPath(path, paint);
        return ExportedPdf.Export([builder.Build()], pictures.Settings(resolution));
    }
}

[TestClass]
public sealed class VectorImageWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-155")]
    [DataRow(1f, false)]
    [DataRow(0.5f, true)]
    public void VectorPicture_IsAFormOrAGroup_WithoutAnImage(float opacity, bool group)
    {
        var builder = new DisplayListBuilder(new SizeF(200, 200));
        DisplayListBuilder content = builder.BeginSubList();
        PathId path = content.AddPath(new PathBuilder().MoveTo(Vector2.Zero).LineTo(new Vector2(10, 0)).LineTo(new Vector2(10, 10)).Close().ToPath());
        content.FillPath(path, content.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
        ImageId image = builder.AddImage(ImageResource.CreateVector(BlobId.Compute([1]), ImageFormat.Svg, content.EndSubList(), new SizeF(10, 10)));
        builder.DrawImage(image, new Matrix3x2(100, 0, 0, 100, 0, 0), new RectangleF(0, 0, 1, 1), opacity: opacity);
        using var pictures = new PictureDeck();

        byte[] file = ExportedPdf.Export([builder.Build()], pictures.Settings(300f));

        string text = TestDeck.ExportedPdfText(file);
        Assert.Contains("/Subtype/Form", text);
        Assert.DoesNotContain("/Subtype/Image", text);
        Assert.AreEqual(group, text.Contains("/ca 0.5", StringComparison.Ordinal));
    }
}

[TestClass]
public sealed class ImageRuleTests
{
    [TestMethod]
    [Requirement("FR-PDF-151")]
    public void ColorKey_IsAMaskArray_OfAnOpaqueImage()
    {
        using var pictures = new PictureDeck();
        var builder = new DisplayListBuilder(new SizeF(200, 200));
        ImageId image = builder.AddImage(pictures.Png(8, 8, static (x, y) => ((byte)(30 * x), (byte)(30 * y), 9, 255)));
        builder.DrawImage(image, new Matrix3x2(80, 0, 0, 80, 0, 0), new RectangleF(0, 0, 1, 1));

        byte[] file = ExportedPdf.Export([builder.Build()], pictures.Settings(null, new PdfImageSettings { TransparentColor = new ColorKeyMask(new ColorF(0f, 0f, 0f, 1f), 3) }));

        Assert.Contains("/Mask[0 3 0 3 0 3]", TestDeck.ExportedPdfText(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-158")]
    public void PictureSmallerThanAPixel_IsLeftOut()
    {
        using var pictures = new PictureDeck();
        ImageResource image = pictures.Png(8, 8, static (x, y) => (1, 2, 3, 255));

        byte[] file = pictures.Export(72f, image, new Matrix3x2(0.5f, 0, 0, 80, 0, 0));

        Assert.DoesNotContain("/Subtype/Image", TestDeck.ExportedPdfText(file));
    }
}
