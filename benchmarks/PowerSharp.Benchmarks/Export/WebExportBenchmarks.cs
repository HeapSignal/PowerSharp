// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Export.Web;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Benchmarks.Export;

/// <summary>T35.05.06: HTML5 (the player bundle, and a single page where the deck fits one) and Markdown exports of the M and L decks (NFR-NFR-043).</summary>
internal static class WebExportBenchmarks
{
    private const long MaxVideoBytes = 64 * 1024 * 1024;

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Export(Input.Deck(SizeClass.S), "export.html5.single.S", [], static presentation =>
        {
            using var page = new MemoryStream();
            _ = presentation.SaveAsHtml5(page);
        });

        foreach (SizeClass size in new[] { SizeClass.M, SizeClass.L })
        {
            var deck = Input.Deck(size);
            string[] budgets = size == SizeClass.M ? ["NFR-NFR-043"] : [];
            yield return Export(deck, "export.html5." + size, budgets, static presentation =>
            {
                _ = presentation.SaveAsHtml5(new MemoryExportOutput(), new Html5ExportOptions { Resources = HtmlResourceMode.Link });
            });
            yield return Export(deck, "export.html5.single." + size, budgets, static presentation =>
            {
                // The video of these decks is longer than what a page carries by default, so that the export would be refused (PS3010).
                using var page = new MemoryStream();
                _ = presentation.SaveAsHtml5(page, new Html5ExportOptions { Media = new HtmlMediaOptions { MaxEmbeddedBytes = MaxVideoBytes } });
            });
            yield return Export(deck, "export.markdown." + size, budgets, static presentation => _ = presentation.ToMarkdown());
            yield return Export(deck, "export.markdown.llm." + size, budgets, static presentation =>
                _ = presentation.ToMarkdown(new MarkdownExportOptions { Profile = MarkdownProfile.LlmFriendly }));
        }
    }

    private static Case<Presentation> Export(Input deck, string id, string[] budgets, Action<Presentation> export)
    {
        return new Case<Presentation>(
            () => deck.Describe(id, "export", budgets),
            () => Presentation.Load(deck.Bytes),
            export);
    }
}
