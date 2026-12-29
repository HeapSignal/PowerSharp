// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Objects;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-093")]
[Requirement("FR-MED-099")]
public sealed class OleDisplayTests
{
    private static readonly PictureFill s_content = new(new Blip(), dpi: 96);
    private static readonly PictureFill s_icon = new(new Blip(), dpi: 72);

    private static EmbeddedObjectShape Frame(out Presentation presentation, IOleIconRenderer? renderer = null)
    {
        presentation = Presentation.Create();
        presentation.OleIconRenderer = renderer;
        var frame = new EmbeddedObjectShape(new EmbeddedOle(new OleEmbeddedData(default(BlobId), OleDataKind.OoxmlPackage))) { ProgId = "Excel.Sheet.12", Preview = s_content };
        presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes.AttachLast(frame);
        return frame;
    }

    [TestMethod]
    public void WithoutARenderer_ThePreviewStays_AndIsStale()
    {
        EmbeddedObjectShape frame = Frame(out _);

        frame.DisplayAsIcon = true;

        Assert.IsTrue(frame.DisplayAsIcon);
        Assert.AreEqual(s_content, frame.Preview);
        Assert.IsTrue(frame.IsPreviewStale);
        frame.DisplayAsIcon = false;
        Assert.AreEqual(s_content, frame.Preview);
        Assert.IsFalse(frame.IsPreviewStale, "The preview shows the content again.");
    }

    // PowerPoint tiles a picture that says neither how to stretch nor how to tile (seen in PowerPoint for macOS 16.118.1).
    [TestMethod]
    public void AddOleObject_StretchesAPreviewWithoutAMode()
    {
        var presentation = Presentation.Create();
        ShapeList shapes = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes;
        PictureFill plain = Fill.Picture(presentation.Images.Add(ObjectDecks.Png).Reference);
        PictureFill tiled = plain with { Mode = new TileMode(default, default, Ratio.FromPercent(100), Ratio.FromPercent(100), TileMirroring.None, RectAlignment.TopLeft) };

        Assert.IsInstanceOfType<StretchMode>(shapes.AddOleObject(new OleEmbeddingRequest("text"u8.ToArray(), "notes.txt"), PictureDeck.Box(0, 0, 914_400, 914_400), plain).Preview!.Mode);
        Assert.AreEqual(tiled, shapes.AddOleObject(new OleEmbeddingRequest("text"u8.ToArray(), "notes.txt"), PictureDeck.Box(0, 0, 914_400, 914_400), tiled).Preview);
    }

    [TestMethod]
    public void ASuppliedPreview_IsUsed_AndNotStale()
    {
        EmbeddedObjectShape frame = Frame(out _, new Renderer(ObjectDecks.Png));

        frame.SetDisplayAsIcon(true, s_icon);

        Assert.AreEqual(s_icon, frame.Preview);
        Assert.IsFalse(frame.IsPreviewStale);
        frame.DisplayAsIcon = false;
        Assert.AreEqual(s_icon, frame.Preview);
        Assert.IsTrue(frame.IsPreviewStale);
        frame.Preview = s_content;
        Assert.IsFalse(frame.IsPreviewStale);
    }

    [TestMethod]
    public void ARegisteredRenderer_DrawsTheIconWithTheLabel()
    {
        var renderer = new Renderer(ObjectDecks.Png);
        EmbeddedObjectShape frame = Frame(out Presentation presentation, renderer);
        frame.ObjectName = "Budget";

        frame.DisplayAsIcon = true;
        frame.DisplayAsIcon = true;

        OleIconRequest request = Assert.ContainsSingle(renderer.Requests);
        Assert.AreEqual("Budget", request.Label);
        Assert.AreEqual("Excel.Sheet.12", request.ProgId);
        Assert.IsFalse(frame.IsPreviewStale);
        Assert.AreEqual(presentation.Images[0].Reference, frame.Preview!.Blip.Image);
    }

    [TestMethod]
    public void ARendererThatDrawsNothing_LeavesThePreviewStale()
    {
        EmbeddedObjectShape frame = Frame(out _, new Renderer([]));

        frame.DisplayAsIcon = true;

        Assert.AreEqual(s_content, frame.Preview);
        Assert.IsTrue(frame.IsPreviewStale);
    }

    [TestMethod]
    public void TheTitleOfThePreview_StaysWhenTheFormChanges()
    {
        EmbeddedObjectShape frame = Frame(out _);
        frame.PreviewTitle = "Table";

        frame.SetDisplayAsIcon(true, s_icon);

        Assert.AreEqual("Table", frame.PreviewTitle);
    }

    private sealed class Renderer(byte[] image) : IOleIconRenderer
    {
        public List<OleIconRequest> Requests { get; } = [];

        public ReadOnlyMemory<byte> RenderIcon(OleIconRequest request)
        {
            Requests.Add(request);
            return image;
        }
    }
}
