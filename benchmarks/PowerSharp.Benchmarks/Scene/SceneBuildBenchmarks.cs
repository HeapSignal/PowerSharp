// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Rendering;

namespace PowerSharp.Benchmarks.Scene;

/// <summary>
/// T24.27.02: the scene of the typical slide (NFR-SCN-001) and of 100 glyphs on an arch (NFR-SCN-007), each with a session of its own, as a render of one slide has it. The time of
/// the arch is that of the whole slide, which holds nothing else, so the warp alone takes less.
/// </summary>
internal static class SceneBuildBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return Build(SceneBenchmarkDecks.Typical, "scene.build.typical", "NFR-SCN-001");
        yield return Build(SceneBenchmarkDecks.Warped, "scene.build.warp100", "NFR-SCN-007");
    }

    /// <summary>Loads a deck from the bytes that it is saved as, as a program does.</summary>
    public static Presentation Load(SceneBenchmarkDeck deck)
    {
        using Presentation created = deck.Create();
        return Presentation.Load(CorpusGenerator.Save(created, DocumentFormat.Pptx));
    }

    public static BenchmarkDescriptor Describe(SceneBenchmarkDeck deck, string id, string category, params string[] budgets)
    {
        return new BenchmarkDescriptor(id, category, "none", deck.Id, deck.ContentHash, budgets);
    }

    public static PageRef Page(Presentation presentation, ScenePageKind kind, int slide)
    {
        return new PageRef(kind, slide, ElementRef.Of(presentation.Slides[slide]));
    }

    private static Case<Presentation> Build(SceneBenchmarkDeck deck, string id, string budget)
    {
        return new Case<Presentation>(
            () => Describe(deck, id, "render", budget),
            () => Load(deck),
            static presentation =>
            {
                using var session = RenderSession.Create(presentation);
                _ = session.BuildPage(Page(presentation, ScenePageKind.Slide, 0));
            });
    }
}
