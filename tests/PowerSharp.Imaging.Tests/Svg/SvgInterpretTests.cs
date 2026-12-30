// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>The interpretation of an SVG document into a vector image in points (RR-IMG-001).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgInterpretTests
{
    [TestMethod]
    [Requirement("RR-IMG-001")]
    [DataRow("width=\"80\" height=\"40\"", 60f, 30f)]
    [DataRow("width=\"2in\" height=\"1in\"", 144f, 72f)]
    [DataRow("viewBox=\"0 0 200 100\"", 150f, 75f)]
    [DataRow("", 225f, 112.5f)]
    [DataRow("width=\"1000000\" height=\"500000\"", 100_000f, 50_000f)]
    public void Interpret_HasTheNaturalSizeInPoints(string attributes, float width, float height)
    {
        SvgDocument document = Load(attributes, "<rect width=\"10\" height=\"10\"/>");

        VectorImage image = document.Interpret(new SvgInterpretOptions());

        Assert.AreEqual(new SizeF(width, height), image.Size);
        Assert.AreEqual(image.Size, document.IntrinsicSize);
        Assert.AreEqual(new RectangleF(0, 0, width, height), image.Bounds);
        Assert.AreEqual(image.Size, image.Content.PageSize);
    }

    [TestMethod]
    [Requirement("RR-IMG-001")]
    public void Interpret_UsesPaintServers()
    {
        SvgDocument document = Load(
            "width=\"80\" height=\"40\"",
            "<linearGradient id=\"g\"><stop stop-color=\"#F00\"/><stop offset=\"1\" stop-color=\"#00F\"/></linearGradient><rect width=\"80\" height=\"40\" fill=\"url(#g)\"/>");

        string text = DisplayListTextWriter.ToText(document.Interpret(new SvgInterpretOptions()).Content);

        Assert.Contains("LinearGradient", text);
        Assert.Contains("FillPath", text);
    }

    [TestMethod]
    [Requirement("FR-IMG-518")]
    public void Interpret_WithAStore_DrawsTheImagesOfTheFile()
    {
        SvgDocument document = Load("width=\"80\" height=\"40\"", $"<g opacity=\".5\"><image id=\"i\" x=\"8\" y=\"4\" width=\"20\" height=\"10\" preserveAspectRatio=\"none\" href=\"{Pixel()}\"/></g><use href=\"#i\" x=\"30\"/>");
        using var blobs = new BlobStore();

        DisplayList content = document.Interpret(new SvgInterpretOptions { Blobs = blobs }).Content;

        // One picture, whatever the number of elements that show it.
        ImageResource image = content.Resources.Images.AsSpan().ToArray().Cast<ImageResource>().Single();
        Assert.AreEqual(new Size2I(1, 1), image.PixelSize);
        using Stream file = blobs.Get(image.Source).OpenRead();
        using var stored = RasterImage.Decode(file);
        CollectionAssert.AreEqual((byte[])[255, 0, 0], stored.GetRowSpan(0)[..3].ToArray());
        string text = DisplayListTextWriter.ToText(content);
        Assert.AreEqual(2, text.Split("DrawImage").Length - 1, text);
        Assert.DoesNotContain("DrawImage", DisplayListTextWriter.ToText(document.Interpret(new SvgInterpretOptions()).Content));
    }

    [TestMethod]
    [Requirement("RR-IMG-012")]
    public void Interpret_ANestedDocument_IsASubListThatIsDrawnOnce()
    {
        const string Inner = "data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 4 4'%3E%3Crect width='4' height='4'/%3E%3C/svg%3E";
        SvgDocument document = Load("width=\"80\" height=\"40\"", $"<image id=\"i\" width=\"20\" height=\"20\" href=\"{Inner}\"/><use href=\"#i\" x=\"30\"/>");
        using var blobs = new BlobStore();

        DisplayList content = document.Interpret(new SvgInterpretOptions { Blobs = blobs }).Content;

        Assert.AreEqual(1, content.Resources.SubLists.Count);
        Assert.AreEqual(2, content.Commands.ToArray().Count(static command => command.Opcode == Opcode.DrawList));
    }

    /// <summary>A nested document without a size and without a viewBox fills the box of its element; two boxes of one size share the drawing.</summary>
    [TestMethod]
    [Requirement("RR-IMG-012")]
    public void Interpret_ANestedDocumentWithoutASize_HasTheSizeOfItsBox()
    {
        const string Inner = "data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg'%3E%3Crect width='100%25' height='50%25'/%3E%3C/svg%3E";
        SvgDocument document = Load("width=\"80\" height=\"40\"", $"<image id=\"i\" width=\"20\" height=\"30\" href=\"{Inner}\"/><use href=\"#i\" x=\"30\"/>");
        using var blobs = new BlobStore();

        DisplayList content = document.Interpret(new SvgInterpretOptions { Blobs = blobs }).Content;

        Assert.AreEqual(1, content.Resources.SubLists.Count);
        Assert.Contains("M 0 0 L 20 0 L 20 15 L 0 15 Z", DisplayListTextWriter.ToText(content));
    }

    [TestMethod]
    [Requirement("FR-IMG-518")]
    public void Interpret_AnExternalImage_IsBlocked()
    {
        var sink = new CollectingDiagnosticsSink();
        using var blobs = new BlobStore();
        SvgDocument document = Load("width=\"80\" height=\"40\"", "<image width=\"20\" height=\"20\" href=\"https://example.com/a.png\"/>");

        DisplayList content = document.Interpret(new SvgInterpretOptions { Blobs = blobs, Diagnostics = sink }).Content;

        Assert.AreEqual(0, content.Resources.Images.Count);
        Assert.AreEqual("PS1412", sink.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    [Requirement("FR-IMG-520")]
    public void Interpret_AFilterThatNeedsPixels_GoesThroughTheRasterizer()
    {
        SvgDocument document = Load("width=\"80\" height=\"40\"", "<filter id=\"f\"><feColorMatrix type=\"saturate\" values=\".2\"/></filter><rect width=\"20\" height=\"20\" filter=\"url(#f)\"/>");
        var sink = new CollectingDiagnosticsSink();
        using var blobs = new BlobStore();

        DisplayList filtered = document.Interpret(new SvgInterpretOptions { Blobs = blobs, Rasterizer = new Red(), Diagnostics = sink }).Content;

        Assert.AreEqual(1, filtered.Resources.Images.Count);
        Assert.IsEmpty(sink.Diagnostics);

        // Without a store there is nowhere to put the pixels.
        DisplayList plain = document.Interpret(new SvgInterpretOptions { Rasterizer = new Red(), Diagnostics = sink }).Content;
        Assert.AreEqual(0, plain.Resources.Images.Count);
        Assert.AreEqual("PS1410", sink.Diagnostics.Single().Code.ToString());
    }

    // The scopes of the group are open when the interpretation ends; to close the outer one is no reason to report something else.
    [TestMethod]
    [Requirement("FR-IMG-704")]
    public void Interpret_CancelledInsideAGroup_ThrowsTheCancellation()
    {
        SvgDocument document = Load(
            "width=\"80\" height=\"40\"",
            "<g transform=\"rotate(3)\"><rect width=\"1\" height=\"1\" clip-path=\"circle()\"/>" + string.Concat(Enumerable.Repeat("<rect width=\"1\" height=\"1\"/>", 20_000)) + "</g>");
        using var source = new CancellationTokenSource();
        int reports = 0;
        IDiagnosticsSink sink = DiagnosticsSinks.Callback(_ =>
        {
            reports++;
            source.Cancel();
            return DiagnosticAction.Continue;
        });

        Assert.Throws<OperationCanceledException>(() => document.Interpret(new SvgInterpretOptions { Diagnostics = sink }, source.Token));
        Assert.AreEqual(1, reports);
    }

    [TestMethod]
    [Requirement("RR-IMG-001")]
    public void Interpret_ALimitInsideAGroup_ThrowsTheLimit()
    {
        SvgDocument document = Load("width=\"80\" height=\"40\"", "<defs><rect id=\"r\" width=\"1\" height=\"1\"/></defs><g transform=\"rotate(3)\"><use href=\"#r\"/><use href=\"#r\"/></g>");
        var limits = new ImageLimits { MaxSvgUseExpansions = 1, Action = LimitAction.Fail };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => document.Interpret(new SvgInterpretOptions { Limits = limits }));
    }

    private static SvgDocument Load(string attributes, string body)
    {
        return SvgDocument.Load(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" " + attributes + ">" + body + "</svg>"), new SvgLoadOptions());
    }

    // One red pixel as a data URI.
    private static string Pixel()
    {
        using var image = RasterImage.Create(1, 1, PixelFormat.Rgb24);
        image.GetRowSpan(0)[0] = 255;
        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions());
        return "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());
    }

    private sealed class Red : IDisplayListRasterizer
    {
        public RasterImage Rasterize(DisplayList list, PixelSize size, CancellationToken ct)
        {
            var image = RasterImage.Create(size.Width, size.Height, PixelFormat.Rgba32Premultiplied);
            for (int y = 0; y < size.Height; y++)
            {
                Span<byte> row = image.GetRowSpan(y);
                for (int x = 0; x < row.Length; x += 4)
                {
                    row[x] = 255;
                    row[x + 3] = 255;
                }
            }

            return image;
        }
    }
}
