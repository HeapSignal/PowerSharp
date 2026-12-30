// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SvgConversion;

/// <summary>T14.26.03: the image elements of an SVG become pictures with their place, clip and opacity (spec 14 section 6.10, FR-IMG-570).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-570")]
public sealed class ImageMapperTests
{
    private static readonly Lazy<string> s_png = new(static () => DataUri(jpeg: false));
    private static readonly Lazy<string> s_jpeg = new(static () => DataUri(jpeg: true));

    [TestMethod]
    [DataRow("x=\"20\" y=\"30\" width=\"120\" height=\"80\"", 20, 30, 120, 80)]
    [DataRow("x=\"20\" y=\"30\" width=\"120\" height=\"120\"", 20, 50, 120, 80)]
    [DataRow("x=\"20\" y=\"30\" width=\"120\" height=\"40\" preserveAspectRatio=\"none\"", 20, 30, 120, 40)]
    [DataRow("x=\"10\" y=\"10\" width=\"60\" height=\"40\" transform=\"translate(20 10) scale(2)\"", 40, 30, 120, 80)]
    public void Image_KeepsItsPlace(string place, int left, int top, int width, int height)
    {
        using var scene = new SvgCase(Image(place));

        PictureShape picture = Picture(scene);
        AssertFrame(picture, left, top, width, height);
        Assert.IsNull(picture.Fill.SourceRect);
        Assert.IsGreaterThan(0.97, scene.Similarity());
    }

    [TestMethod]
    [DataRow("rotate(30 100 100)", 30, false, false)]
    [DataRow("rotate(-90 100 100)", -90, false, false)]
    [DataRow("matrix(-1 0 0 1 200 0)", 0, true, false)]
    [DataRow("matrix(1 0 0 -1 0 200)", 0, false, true)]
    [DataRow("rotate(40 100 100) matrix(1 0 0 -1 0 200)", 40, false, true)]
    [DataRow("rotate(180 100 100)", 180, false, false)]
    public void TurnedAndMirroredImage_IsATurnedAndMirroredPicture(string transform, int degrees, bool horizontal, bool vertical)
    {
        using var scene = new SvgCase(Image($"x=\"40\" y=\"60\" width=\"120\" height=\"80\" transform=\"{transform}\""));

        PictureShape picture = Picture(scene);
        Assert.AreEqual(degrees, picture.Transform!.Rotation?.Degrees ?? 0, 0.02);
        Assert.AreEqual((horizontal, vertical), (picture.Transform.FlipHorizontal ?? false, picture.Transform.FlipVertical ?? false));
        Assert.AreEqual(120 * SvgCase.Px, picture.Transform.Extent!.Value.Width.Emu, 40);
        Assert.IsGreaterThan(0.96, scene.Similarity());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" transform=\"rotate(25 100 100)\"")]
    public void SlicedImage_IsCropped(string transform)
    {
        // 120 by 80 pixels cover 80 by 80: 20 pixels go at the left and at the right.
        using var scene = new SvgCase(Image("x=\"60\" y=\"60\" width=\"80\" height=\"80\" preserveAspectRatio=\"xMidYMid slice\"" + transform));

        PictureShape picture = Picture(scene);
        Assert.AreEqual(1 / 6.0, picture.Fill.SourceRect!.Value.Left.Percent / 100, 0.0005);
        Assert.AreEqual(1 / 6.0, picture.Fill.SourceRect!.Value.Right.Percent / 100, 0.0005);
        Assert.AreEqual(0, picture.Fill.SourceRect!.Value.Top.Units);
        Assert.AreEqual(80 * SvgCase.Px, picture.Transform!.Extent!.Value.Width.Emu, 40);
        Assert.IsGreaterThan(0.96, scene.Similarity());
    }

    [TestMethod]
    public void RectangularClip_IsACrop()
    {
        using var scene = new SvgCase("<clipPath id=\"c\"><rect x=\"40\" y=\"40\" width=\"60\" height=\"30\"/></clipPath>" + Image("x=\"10\" y=\"20\" width=\"120\" height=\"80\" clip-path=\"url(#c)\""));

        PictureShape picture = Picture(scene);
        AssertFrame(picture, 40, 40, 60, 30);
        Assert.AreEqual(0.25, picture.Fill.SourceRect!.Value.Left.Percent / 100, 0.0005);
        Assert.AreEqual(0.375, picture.Fill.SourceRect!.Value.Bottom.Percent / 100, 0.0005);
        Assert.IsGreaterThan(0.97, scene.Similarity());
    }

    [TestMethod]
    [DataRow("<clipPath id=\"c\"><circle cx=\"70\" cy=\"60\" r=\"30\"/></clipPath>", "x=\"10\" y=\"20\" width=\"120\" height=\"80\" clip-path=\"url(#c)\"")]
    [DataRow("", "x=\"40\" y=\"60\" width=\"90\" height=\"60\" transform=\"skewX(20)\"")]
    [DataRow("<filter id=\"f\"><feColorMatrix type=\"saturate\" values=\"0\"/></filter>", "x=\"30\" y=\"20\" width=\"120\" height=\"80\" filter=\"url(#f)\"")]
    public void WhatAPictureShapeCannotShow_IsDrawn(string definition, string place)
    {
        using var scene = new SvgCase(definition + Image(place));

        Assert.IsNull(Picture(scene).Fill.SourceRect);
        Assert.IsGreaterThan(0.96, scene.Similarity());
    }

    [TestMethod]
    public void Opacity_IsThatOfThePicture()
    {
        using var scene = new SvgCase("<g opacity=\".5\"><rect x=\"10\" y=\"150\" width=\"40\" height=\"20\" fill=\"#C00000\"/>" + Image("x=\"10\" y=\"20\" width=\"120\" height=\"80\" opacity=\".8\"") + "</g>");

        Assert.AreEqual(2, scene.Leaves.Count);
        var effect = (AlphaModulateFixedEffect)scene.Leaves.OfType<PictureShape>().Single().Fill.Blip.Effects.Single();
        Assert.AreEqual(40_000, effect.Amount.Units, 2);
        Assert.IsGreaterThan(0.97, scene.Similarity());
    }

    [TestMethod]
    public void JpegFile_IsKept_AndUsedOnce()
    {
        using var scene = new SvgCase(Image("width=\"60\" height=\"40\"", s_jpeg.Value) + Image("y=\"100\" width=\"60\" height=\"40\"", s_jpeg.Value));

        PictureShape[] pictures = [.. scene.Leaves.Cast<PictureShape>()];
        Assert.AreEqual(2, pictures.Length);
        Assert.AreEqual(pictures[0].Image, pictures[1].Image);
        Assert.AreEqual(ImageFormat.Jpeg, pictures[0].Presentation!.Images.FindForUse(pictures[0].Image!.Value)!.Info.Format);
        Assert.IsGreaterThan(0.97, scene.Similarity());
    }

    [TestMethod]
    public void NestedDrawing_IsAPictureOfIt()
    {
        string inner = Convert.ToBase64String("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"40\" height=\"40\"><circle cx=\"20\" cy=\"20\" r=\"18\" fill=\"#0070C0\"/></svg>"u8);
        using var scene = new SvgCase("<image x=\"20\" y=\"20\" width=\"100\" height=\"100\" href=\"data:image/svg+xml;base64," + inner + "\"/>");

        _ = Picture(scene);
        Assert.IsGreaterThan(0.97, scene.Similarity());
    }

    [TestMethod]
    [DataRow("photo.png")]
    [DataRow("https://example.com/photo.png")]
    [DataRow("file:///photo.png")]
    [DataRow("data:image/png;base64,AAAA")]
    public void ReferencesToFilesAndAddresses_AreNotRead(string reference)
    {
        using var scene = new SvgCase("<rect width=\"50\" height=\"50\" fill=\"#C00000\"/>" + Image("width=\"60\" height=\"40\"", reference));

        Assert.IsInstanceOfType<VectorShape>(scene.Leaves.Single());
    }

    private static PictureShape Picture(SvgCase scene)
    {
        return (PictureShape)scene.Leaves.Single();
    }

    private static void AssertFrame(PictureShape picture, int left, int top, int width, int height)
    {
        DeclaredTransform transform = picture.Transform!;
        Assert.AreEqual(left * SvgCase.Px, transform.Offset!.Value.X.Emu, 40);
        Assert.AreEqual(top * SvgCase.Px, transform.Offset!.Value.Y.Emu, 40);
        Assert.AreEqual(width * SvgCase.Px, transform.Extent!.Value.Width.Emu, 40);
        Assert.AreEqual(height * SvgCase.Px, transform.Extent!.Value.Height.Emu, 40);
    }

    private static string Image(string place, string? reference = null)
    {
        return $"<image {place} href=\"{reference ?? s_png.Value}\"/>";
    }

    // 120 by 80 pixels without symmetry: soft colors with a dark corner, so that a mirrored or turned picture is another one.
    private static string DataUri(bool jpeg)
    {
        using var image = RasterImage.Create(120, 80, PixelFormat.Rgba32);
        for (int y = 0; y < 80; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < 120; x++)
            {
                bool corner = x < 40 && y < 20;
                row[x * 4] = (byte)(corner ? 20 : 60 + x);
                row[(x * 4) + 1] = (byte)(corner ? 20 : 240 - (y * 2));
                row[(x * 4) + 2] = (byte)(corner ? 60 : 120);
                row[(x * 4) + 3] = 255;
            }
        }

        using var file = new MemoryStream();
        image.Encode(file, jpeg ? new JpegEncoderOptions() : new PngEncoderOptions());
        return $"data:image/{(jpeg ? "jpeg" : "png")};base64,{Convert.ToBase64String(file.ToArray())}";
    }
}
