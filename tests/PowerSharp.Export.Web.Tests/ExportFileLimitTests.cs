// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Web.Html5;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests;

/// <summary><c>ResourceLimits.MaxExportBytes</c> bounds each file of the HTML and Markdown exports (spec 30 section 8).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ExportFileLimitTests
{
    private static readonly ExportRuntimeOptions s_small = new() { Limits = ResourceLimits.Server with { MaxExportBytes = 20 } };

    [TestMethod]
    public void AFile_IsNoLargerThanTheLimit()
    {
        // The largest file of each export is one byte too long. The picture of the slide in the page is shorter and has a limit of its own.
        using Presentation deck = HtmlDeck.Create(["A"]);
        var html = new HtmlExportOptions { Rendering = HtmlDeck.Hermetic() };
        var html5 = new Html5ExportOptions { Rendering = HtmlDeck.Hermetic() };
        using var page = new MemoryStream();
        using var page5 = new MemoryStream();
        using var none = new MemoryStream();
        var files = new MemoryExportOutput();
        var files5 = new MemoryExportOutput();
        _ = deck.SaveAsHtml(page, html);
        _ = deck.SaveAsHtml5(page5, html5);
        _ = deck.SaveAsHtml(files, html);
        _ = deck.SaveAsHtml5(files5, html5);

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => deck.SaveAsHtml(none, html with { Runtime = Below(page.Length) }));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => deck.SaveAsHtml5(none, html5 with { Runtime = Below(page5.Length) }));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => deck.SaveAsHtml(new MemoryExportOutput(), html with { Runtime = Below(Longest(files)) }));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => deck.SaveAsHtml5(new MemoryExportOutput(), html5 with { Runtime = Below(Longest(files5)) }));
        Assert.AreEqual(0, none.Length);

        static long Longest(MemoryExportOutput output)
        {
            return output.Files.Max(static file => file.Value.Length);
        }

        static ExportRuntimeOptions Below(long length)
        {
            return new ExportRuntimeOptions { Limits = ResourceLimits.Server with { MaxExportBytes = length - 1 } };
        }
    }

    [TestMethod]
    public void AMarkdownFile_IsNoLargerThanTheLimit()
    {
        using Presentation deck = HtmlDeck.Create(["A text that is longer than the limit"]);
        var output = new MemoryExportOutput();

        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(() => deck.SaveAsMarkdown(output, new MarkdownExportOptions { Runtime = s_small }));

        Assert.AreEqual(LimitIds.MaxExportBytes, error.LimitId);
    }

    [TestMethod]
    public void WithoutLimitsOfTheExport_ThoseOfThePresentationCount()
    {
        using Presentation deck = HtmlDeck.Create(["A text that is longer than the limit"]);
        using var file = new MemoryStream();
        deck.Save(file, DocumentFormat.Pptx);
        file.Position = 0;
        using var loaded = Presentation.Load(file, new LoadOptions { Limits = s_small.Limits! });

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => loaded.SaveAsMarkdown(new MemoryExportOutput()));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => loaded.SaveAsHtml(new MemoryExportOutput(), new HtmlExportOptions { Rendering = HtmlDeck.Hermetic() }));
    }
}
