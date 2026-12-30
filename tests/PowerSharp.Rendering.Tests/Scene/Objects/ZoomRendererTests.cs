// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Objects;

/// <summary>Zoom images and links (T15.15.04, RR-MED-007, 008, 017).</summary>
[TestClass]
public sealed class ZoomRendererTests
{
    [TestMethod]
    public void SlideZoom_DrawsItsImage_WithALinkToTheTarget()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        SlideZoomShape zoom = scene.Presentation.Slides[0].Shapes.Shapes.AddSlideZoom(scene.Presentation.Slides[1], TestSceneEnvironment.Box(10, 20, 160, 90));
        zoom.Image = ObjectTestScene.ZoomPicture(scene);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.DrawImage));
        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.Link));
    }

    // As PowerPoint does it: the line of a zoom lies around its image, like that of a picture.
    [TestMethod]
    public void TheLineOfAZoom_LiesOutsideOfTheImage()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        SlideZoomShape zoom = scene.Presentation.Slides[0].Shapes.Shapes.AddSlideZoom(scene.Presentation.Slides[1], TestSceneEnvironment.Box(10, 20, 160, 90));
        zoom.Image = ObjectTestScene.ZoomPicture(scene);
        zoom.FrameFormat.Line = new LineProperties { Width = Length.FromPoints(4), Fill = Fill.Solid(ColorSpec.FromHex("303038")) };

        ScenePage page = scene.BuildSlide(0);

        // The middle of the line, 2 points away from the image on each side.
        RectangleF bounds = page.DisplayList.Resources.Paths[page.Commands(Opcode.StrokePath).Single().AsStrokePath().Path].Bounds;
        Assert.AreEqual((164f, 94f), (bounds.Width, bounds.Height));
    }

    // As PowerPoint does it: the picture of a zoom is a fill like any other.
    [TestMethod]
    [Requirement("SR-FMT-037")]
    public void ZoomImage_WithoutAMode_IsTiled()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        SlideZoomShape zoom = scene.Presentation.Slides[0].Shapes.Shapes.AddSlideZoom(scene.Presentation.Slides[1], TestSceneEnvironment.Box(10, 20, 160, 90));
        zoom.Image = ObjectTestScene.Picture(scene);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(0, ObjectTestScene.Count(page, Opcode.DrawImage));
        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.Link));
    }

    [TestMethod]
    public void SummaryZoom_DrawsEveryItemAndLinksItToTheFirstSlideOfItsSection()
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        Presentation presentation = scene.Presentation;
        Section first = presentation.Sections.Add("First", presentation.Slides[1]);
        Section second = presentation.Sections.Add("Second", presentation.Slides[2]);
        SummaryZoomShape zoom = presentation.Slides[0].Shapes.Shapes.AddSummaryZoom([first, second], TestSceneEnvironment.Box(0, 0, 400, 200));
        foreach (SummaryZoomItem item in zoom.Items)
        {
            item.Image = ObjectTestScene.ZoomPicture(scene);
        }

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(2, ObjectTestScene.Count(page, Opcode.DrawImage));
        Assert.AreEqual(2, ObjectTestScene.Count(page, Opcode.Link));
    }
}
