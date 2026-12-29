// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.Scene;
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
    // The fonts are loaded once for the same options.
    private static readonly FontOptions s_fonts = TestFonts.Options;

    [TestMethod]
    [Requirement("NFR-SCN-004")]
    public void DeckOf50SlidesWithOneLayout_BuildsTheSharedContentOnce()
    {
        using Presentation presentation = SceneBenchmarkDecks.SingleLayout.Create();

        // The layouts of the deck have only placeholders, which are not drawn.
        _ = TestSceneEnvironment.AddBox(presentation.Masters[0].Shapes.Shapes, "on the master");
        _ = TestSceneEnvironment.AddBox(presentation.Slides[0].Layout!.Shapes.Shapes, "on the layout");
        using RenderSession session = NewSession(presentation);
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

    private static RenderSession NewSession(Presentation presentation)
    {
        return RenderSession.Create(presentation, new RenderOptions { Fonts = s_fonts });
    }
}
