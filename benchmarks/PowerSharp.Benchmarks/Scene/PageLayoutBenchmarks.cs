// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Rendering;

namespace PowerSharp.Benchmarks.Scene;

/// <summary>
/// T24.27.03: a notes page with a page of notes and the picture of its slide, built by a new session, and a handout page with six slides that the session has built before, so that only
/// the page around them is new (NFR-SCN-003).
/// </summary>
internal static class PageLayoutBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return new Case<Presentation>(
            static () => SceneBuildBenchmarks.Describe(SceneBenchmarkDecks.Notes, "scene.notespage", "render", "NFR-SCN-003"),
            static () => SceneBuildBenchmarks.Load(SceneBenchmarkDecks.Notes),
            static presentation =>
            {
                using var session = RenderSession.Create(presentation, new RenderOptions { PageLayout = new NotesPageLayout() });
                _ = session.BuildPage(SceneBuildBenchmarks.Page(presentation, ScenePageKind.NotesPage, 0));
            });
        yield return new Case<Handout>(
            static () => SceneBuildBenchmarks.Describe(SceneBenchmarkDecks.Hundred, "scene.handoutpage.six", "render", "NFR-SCN-003"),
            static () => new Handout(),
            static handout => _ = handout.Session.BuildPage(handout.Page));
    }

    private sealed class Handout : IDisposable
    {
        private readonly Presentation _presentation = SceneBuildBenchmarks.Load(SceneBenchmarkDecks.Hundred);

        public Handout()
        {
            Session = RenderSession.Create(_presentation, new RenderOptions { PageLayout = new HandoutPageLayout { Kind = HandoutKind.SixHorizontal } });
            Page = Session.GetPages(PageSelection.AllSlides)[0];
            _ = Session.BuildPage(Page);
        }

        public RenderSession Session { get; }

        public PageRef Page { get; }

        public void Dispose()
        {
            Session.Dispose();
            _presentation.Dispose();
        }
    }
}
