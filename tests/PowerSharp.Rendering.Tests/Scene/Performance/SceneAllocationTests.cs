// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Benchmarks.Scene;
using PowerSharp.CorpusGen;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Performance;

/// <summary>What the scenes of the benchmark decks share (T24.27.04). Unlike times, it is the same on every computer.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SceneAllocationTests
{
    // As the benchmark scene.build.typical, but with the fonts of the tests, whose letters are wide: more texts break their lines, which costs more.
    [TestMethod]
    [Requirement("NFR-SCN-001")]
    [DoNotParallelize]
    public void ThirdBuildOfTheTypicalSlide_AllocatesLessThan512KB()
    {
        using Presentation created = SceneBenchmarkDecks.Typical.Create();
        using var presentation = Presentation.Load(CorpusGenerator.Save(created, DocumentFormat.Pptx), new LoadOptions { Fonts = TestFonts.Options });

        Build();
        Build();
        long before = GC.GetAllocatedBytesForCurrentThread();
        Build();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsLessThan(512 * 1024, bytes);

        // Each build has a session of its own, as a render of one slide.
        void Build()
        {
            using var session = RenderSession.Create(presentation);
            _ = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
        }
    }

    [TestMethod]
    [Requirement("NFR-SCN-004")]
    public void DeckOf50SlidesWithOneLayout_BuildsTheSharedContentOnce()
    {
        using Presentation presentation = SceneBenchmarkDecks.SingleLayout.Create();

        // The layouts of the deck have only placeholders, which are not drawn.
        _ = TestSceneEnvironment.AddBox(presentation.Masters[0].Shapes.Shapes, "on the master");
        _ = TestSceneEnvironment.AddBox(presentation.Slides[0].Layout!.Shapes.Shapes, "on the layout");
        using RenderSession session = NewSession(presentation, TestFonts.Options);
        PageRef[] pages = [.. session.GetPages(PageSelection.AllSlides)];

        _ = session.BuildPage(pages[0]);
        long lists = session.Caches.SharedSubLists.Builds;
        foreach (PageRef page in pages.Skip(1))
        {
            _ = session.BuildPage(page);
        }

        Assert.HasCount(50, pages);
        Assert.AreEqual(2, lists);
        Assert.AreEqual(lists, session.Caches.SharedSubLists.Builds);
        Assert.AreEqual(49 * lists, session.Caches.SharedSubLists.Hits);
    }

    private static RenderSession NewSession(Presentation presentation, FontOptions fonts)
    {
        return RenderSession.Create(presentation, new RenderOptions { Fonts = fonts });
    }
}
