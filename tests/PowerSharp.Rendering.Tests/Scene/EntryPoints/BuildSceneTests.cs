// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Formats;
using PowerSharp.Graphics.Debug;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.EntryPoints;

/// <summary>The page of one slide without a session (T24.20.01, FR-SCN-490).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BuildSceneTests
{
    [TestMethod]
    [Requirement("FR-SCN-490")]
    [DataRow(false)]
    [DataRow(true)]
    public void ASlide_IsBuiltAsInASession(bool hidden)
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        Slide slide = scene.Presentation.Slides[1];
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "box");
        slide.Hidden = hidden;
        using var session = RenderSession.Create(scene.Presentation);
        ScenePage expected = session.BuildPage(new PageRef(ScenePageKind.Slide, 1, ElementRef.Of(slide)));

        ScenePage page = slide.BuildScene();

        Assert.AreEqual(expected.Page, page.Page);
        Assert.HasCount(1, page.Metrics.Elements);
        Assert.AreEqual(TestSceneEnvironment.Text(expected), TestSceneEnvironment.Text(page));
        Assert.AreEqual(TestSceneEnvironment.Text(expected), DisplayListTextWriter.ToText(slide.BuildDisplayList()));
    }

    /// <summary>The summary of the diagnostics comes when a session ends.</summary>
    [TestMethod]
    [Requirement("FR-SCN-490")]
    public void Options_AreUsed()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "one");
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "two");

        ScenePage page = scene.Presentation.Slides[0].BuildScene(new RenderOptions { Limits = new SceneLimits { MaxShapesPerPage = 1 }, Diagnostics = scene.Sink });

        Assert.HasCount(1, page.Metrics.Elements);
        scene.Sink.AssertCount("PS2409", 1);
    }

    [TestMethod]
    [Requirement("FR-SCN-490")]
    public void ASlideOfNoPresentation_IsRefused()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        Slide slide = scene.Presentation.Slides[1];
        scene.Presentation.Slides.Remove(slide);

        _ = Assert.ThrowsExactly<ArgumentException>(() => slide.BuildScene());
        _ = Assert.ThrowsExactly<ArgumentException>(() => slide.RenderToImage());
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => ((Slide)null!).BuildDisplayList());
    }

    /// <summary>Limits that the presentation was loaded with bound its pages; those of the options come first.</summary>
    [TestMethod]
    [Requirement("FR-SCN-510")]
    public void TheLimitsOfThePresentation_BoundThePage()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "one");
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "two");
        using var stream = new MemoryStream();
        scene.Presentation.Save(stream, DocumentFormat.Pptx);
        stream.Position = 0;
        using var loaded = Presentation.Load(stream, new LoadOptions { Limits = ResourceLimits.Server with { MaxSceneCommandsPerPage = 1 } });

        _ = loaded.Slides[0].BuildScene(new RenderOptions { Diagnostics = scene.Sink });
        scene.Sink.AssertCount("PS2409", 1);

        _ = loaded.Slides[0].BuildScene(new RenderOptions { Diagnostics = scene.Sink, Limits = SceneLimits.Default with { MaxCommandsPerPage = 1000 } });
        scene.Sink.AssertCount("PS2409", 1);
    }
}
