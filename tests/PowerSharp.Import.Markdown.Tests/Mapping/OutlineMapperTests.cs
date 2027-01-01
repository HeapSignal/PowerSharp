// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Enhancements;
using PowerSharp.Import.Markdown.Mapping;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Mapping;

/// <summary>Tests of the mapping to the deck outline (T40.11.03, FR-ENH-063, FR-ENH-401).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-063")]
[Requirement("FR-ENH-401")]
public sealed class OutlineMapperTests
{
    [TestMethod]
    public async Task Map_HeadingsBecomeTitles()
    {
        DeckOutline outline = (await OutlineMapper.MapAsync("# Deck\n\nby me\n\n# Part\n\n## One *two*\n")).Outline;

        Assert.AreEqual("Deck", outline.Title);
        Assert.AreEqual(3, outline.Slides.Count);
        Assert.AreEqual(SlideKind.Title, outline.Slides[0].Kind);
        Assert.AreEqual("by me", outline.Slides[0].Subtitle);
        Assert.AreEqual(SlideKind.Section, outline.Slides[1].Kind);
        Assert.AreEqual("One two", outline.Slides[2].Title);
        Assert.IsNull(outline.Slides[2].Kind);
    }

    [TestMethod]
    public async Task Map_NestedListsBecomeBulletsWithLevels()
    {
        OutlineSlide slide = await SlideAsync("## T\n\n- a\n  - b\n    1. c\n- d\n");

        Assert.AreEqual("a", slide.Bullets[0].Text);
        Assert.AreEqual("b", slide.Bullets[0].Items.Single().Text);
        Assert.AreEqual("c", slide.Bullets[0].Items.Single().Items.Single().Text);
        Assert.AreEqual("d", slide.Bullets[1].Text);
    }

    /// <summary>A slide has nine levels. What a document nests deeper stands on the last one, in the order of the document, and each item keeps its place in the source.</summary>
    [TestMethod]
    [DataRow(9)]
    [DataRow(12)]
    [DataRow(31)]
    public async Task Map_ListsDeeperThanASlide_EndOnItsLastLevel(int levels)
    {
        string text = "## T\n\n" + string.Concat(Enumerable.Range(0, levels).Select(static level => new string(' ', 2 * level) + "- " + level.ToString(CultureInfo.InvariantCulture) + "\n"));
        OutlineResult mapping = await OutlineMapper.MapAsync(text);

        IReadOnlyList<OutlineBullet> bullets = mapping.Outline.Slides[0].Bullets;
        string pointer = "/slides/0/bullets";
        for (int level = 0; level < 8; level++)
        {
            Assert.AreEqual(level.ToString(CultureInfo.InvariantCulture), bullets.Single().Text);
            bullets = bullets.Single().Items;
            pointer += "/0/items";
        }

        Assert.AreSequenceEqual([.. Enumerable.Range(8, levels - 8).Select(static level => level.ToString(CultureInfo.InvariantCulture))], [.. bullets.Select(static bullet => bullet.Text)]);
        Assert.IsTrue(bullets.All(static bullet => bullet.Items.Count == 0));
        Assert.AreEqual(2 + levels, mapping.Sources.Single(source => source.Item == pointer + "/" + (levels - 9).ToString(CultureInfo.InvariantCulture)).StartLine);

        using Presentation? deck = (await MarkdownImporter.ImportAsync(text)).Presentation;
        Assert.IsNotNull(deck);
    }

    [TestMethod]
    public async Task Map_TablesQuotesAndCode()
    {
        OutlineSlide table = await SlideAsync("## T\n\n| a | b |\n|---|---|\n| **1** | 2 |\n");
        OutlineSlide quote = await SlideAsync("## T\n\n> Said so.\n");
        OutlineSlide code = await SlideAsync("## T\n\n```cs\nvar x = 1;\n  y();\n```\n");

        Assert.IsTrue(table.Table!.HeaderRow);
        Assert.AreEqual("a,b;1,2", string.Join(';', table.Table.Rows.Select(static row => string.Join(',', row))));
        Assert.AreEqual(SlideKind.Quote, quote.Kind);
        Assert.AreEqual("Said so.", quote.Body);
        Assert.AreEqual("`var x = 1;`\n\n`  y();`", code.Body);
    }

    [TestMethod]
    public async Task Map_InlineMarksOfTheOutlineSubset()
    {
        OutlineSlide slide = await SlideAsync("## T\n\n*a* **b** `c` ~~d~~ [e](https://example.org/x) [f](other.md)\n");

        Assert.AreEqual("*a* **b** `c` d [e](https://example.org/x) f", slide.Body);
    }

    [TestMethod]
    public async Task Map_RemoteImageWithoutResolverIsReportedAndNotFetched()
    {
        OutlineResult result = await OutlineMapper.MapAsync("---\ntitle: D\n---\n## T\n\n![A cat](https://example.org/cat.png)\n");

        Assert.IsNull(result.Outline.Slides.Single().Image);
        Assert.IsEmpty(result.Images);
        Assert.AreEqual(6, result.Notes.Single().Line);
        Assert.Contains("https://example.org/cat.png", result.Notes.Single().Message);
    }

    [TestMethod]
    public async Task Map_ResolvedAndDataImagesBecomePictures()
    {
        var content = new ResourceContent(static _ => ValueTask.FromResult<Stream>(new MemoryStream()), 0, "image/png");
        var options = new MarkdownImportOptions { ResourceResolver = new Resolver(content) };

        OutlineResult result = await OutlineMapper.MapAsync("## T\n\n![A cat](cat.png)\n", options);
        OutlineSlide data = await SlideAsync("## T\n\n![](data:image/png;base64,AAAA)\n");

        Assert.AreEqual("cat.png", result.Outline.Slides.Single().Image!.Source);
        Assert.AreEqual("A cat", result.Outline.Slides.Single().Image!.AltText);
        Assert.AreSame(content, result.Images["cat.png"]);
        Assert.AreEqual("data:image/png;base64,AAAA", data.Image!.Source);
    }

    private static async Task<OutlineSlide> SlideAsync(string markdown)
    {
        return (await OutlineMapper.MapAsync(markdown)).Outline.Slides.Single();
    }

    private sealed class Resolver(ResourceContent content) : IResourceResolver
    {
        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult<ResourceResolution>(new ResourceResolution.Provided(content));
        }
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public async Task SlidesOverTheLimit_AreLeftOutWithANote()
    {
        var options = new MarkdownImportOptions { Limits = new EnhancementLimits { MaxMarkdownSlides = 2 } };

        OutlineResult result = await OutlineMapper.MapAsync("## A\n\na\n\n## B\n\nb\n\n## C\n\nc\n", options);

        Assert.HasCount(2, result.Outline.Slides);
        Assert.IsNotEmpty(result.Notes.Where(static note => note.Message.Contains("more than 2 slides", StringComparison.Ordinal)));
    }
}
