// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Builds pages concurrently and yields them in page order (FR-SCN-470, FR-SCN-471): no more than the degree of parallelism are built at a time, and no more than
/// <see cref="PagesAheadOfAThread"/> times as many are built or wait to be taken, so a slow consumer holds the builds back. With a degree of 1, which is the only one on browser-wasm
/// (<see cref="PowerSharp.Primitives.Threading.ParallelismPolicy"/>), every page is built on the calling thread when it is asked for.
/// </summary>
/// <remarks>
/// Pages differ much: one with a diagram takes 1 ms and one with a title 0.01 ms (NFR-SCN-002). With no more pages ahead than threads, all threads waited for the slowest page most of the time.
/// </remarks>
internal static class ParallelPageBuilder
{
    /// <summary>The pages that are built or wait for each thread.</summary>
    internal const int PagesAheadOfAThread = 8;

    /// <summary>Builds the pages of a list.</summary>
    /// <param name="pages">The pages.</param>
    /// <param name="degree">The largest number of builds at a time; at least 1.</param>
    /// <param name="build">Builds one page.</param>
    /// <param name="progress">
    /// Is told of each page when it is done and all pages before it are, on the thread that takes the pages (FR-SCN-474); <see langword="null"/> for nobody.
    /// </param>
    /// <param name="ct">A token that cancels the builds. After it nothing is reported.</param>
    /// <returns>The pages in the order of the list.</returns>
    internal static IEnumerable<ScenePage> Build(IReadOnlyList<PageRef> pages, int degree, Func<PageRef, ScenePage> build, IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        int done = 0;
        if (degree <= 1 || pages.Count <= 1)
        {
            foreach (PageRef page in pages)
            {
                ct.ThrowIfCancellationRequested();
                yield return Complete(build(page));
            }

            yield break;
        }

        // The builds that still run end before the session is disposed; nobody wants their pages and failures.
        using var ahead = new PagesAhead<ScenePage>(pages.Count, degree, (int)Math.Min((long)degree * PagesAheadOfAThread, int.MaxValue), index => build(pages[index]), null, ct);
        for (int i = 0; i < pages.Count; i++)
        {
            yield return Complete(ahead.Take(i));
        }

        ScenePage Complete(ScenePage page)
        {
            ct.ThrowIfCancellationRequested();
            done++;
            progress?.Report(new ProgressInfo(
                ProgressPhase.Rendering,
                (double)done / pages.Count,
                done,
                pages.Count,
                ProgressUnit.Pages,
                SlideIndex: page.Page.Kind is ScenePageKind.Slide or ScenePageKind.NotesPage ? page.Page.Index : null));
            return page;
        }
    }
}
