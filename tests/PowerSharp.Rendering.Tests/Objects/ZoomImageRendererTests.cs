// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Objects;

/// <summary>Zoom images from their targets (T15.16.01, FR-MED-166).</summary>
[TestClass]
public sealed class ZoomImageRendererTests
{
    [TestMethod]
    public void RefreshImage_StoresARenderAtTheAspectOfTheFrame()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        Presentation presentation = scene.Presentation;
        presentation.ZoomImageRenderer = ZoomImageRenderer.Instance;
        SlideZoomShape zoom = presentation.Slides[0].Shapes.Shapes.AddSlideZoom(presentation.Slides[1], TestSceneEnvironment.Box(10, 20, 160, 90));

        zoom.RefreshImage();

        ReadOnlySpan<byte> png = Read(presentation, zoom);
        // 160 by 90 points at two pixels a point; the size stands after the signature and the chunk header.
        Assert.AreEqual((320, 180), (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png[16..]), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png[20..])));
    }

    [TestMethod]
    public void RefreshImage_NeedsARenderer()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        SlideZoomShape zoom = scene.Presentation.Slides[0].Shapes.Shapes.AddSlideZoom(scene.Presentation.Slides[1], TestSceneEnvironment.Box(0, 0, 160, 90));

        _ = Assert.ThrowsExactly<InvalidOperationException>(zoom.RefreshImage);
    }

    [TestMethod]
    public void ASave_DrawsThePreviewsWithoutAnImage_AndKeepsTheOthers()
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        Presentation presentation = scene.Presentation;
        Section section = presentation.Sections.Add("One", presentation.Slides[1]);
        ShapeList shapes = presentation.Slides[0].Shapes.Shapes;
        SlideZoomShape zoom = shapes.AddSlideZoom(presentation.Slides[1], TestSceneEnvironment.Box(0, 0, 160, 90));
        SlideZoomShape cover = shapes.AddSlideZoom(presentation.Slides[2], TestSceneEnvironment.Box(0, 100, 160, 90));
        cover.ImageKind = ZoomImageKind.Cover;
        SummaryZoomShape summary = shapes.AddSummaryZoom([section], TestSceneEnvironment.Box(0, 200, 320, 90));

        presentation.Save(Stream.Null, DocumentFormat.Pptx);
        Assert.IsNull(zoom.Image?.Blip.Image, "nothing is drawn without a renderer");

        presentation.ZoomImageRenderer = ZoomImageRenderer.Instance;
        presentation.Save(Stream.Null, DocumentFormat.Pptx);

        PictureFill? drawn = zoom.Image;
        Assert.IsNotNull(drawn?.Blip.Image);
        Assert.IsNotNull(summary.Items[0].Image?.Blip.Image);
        Assert.IsNull(cover.Image?.Blip.Image);
        presentation.Save(Stream.Null, DocumentFormat.Pptx);
        Assert.AreEqual(drawn, zoom.Image);
    }

    private static byte[] Read(Presentation presentation, ZoomShape zoom)
    {
        using Stream data = presentation.Blobs.Get(zoom.Image!.Blip.Image!.Value.Id).OpenRead();
        using var bytes = new MemoryStream();
        data.CopyTo(bytes);
        return bytes.ToArray();
    }
}
