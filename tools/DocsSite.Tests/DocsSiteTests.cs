// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.DocsSite.Slides;

namespace PowerSharp.DocsSite.Tests;

[TestClass]
public sealed partial class DocsSiteTests
{
    private static readonly string[] s_deadLinks = ["index.html: guides/b.html does not exist", "guides/a.html: ../index.html#nowhere has no such place", "guides/a.html: none.png does not exist"];
    private static readonly string[] s_ids = ["a-part", "a-part-1"];
    private static readonly string[] s_lengthMembers = ["FromInches", "Emu", "ToInches"];

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [TestCategory("NFR-NFR-263")]
    public void ALinkThatLeadsNowhere_IsFound()
    {
        string folder = Directory.CreateTempSubdirectory("docs-site").FullName;
        try
        {
            _ = Directory.CreateDirectory(Path.Combine(folder, "guides"));
            File.WriteAllText(Path.Combine(folder, "index.html"), "<a href=\"guides/a.html#there\">good</a><a href=\"guides/b.html\">bad</a><a href=\"https://example.com/\">not opened</a>");
            File.WriteAllText(Path.Combine(folder, "guides", "a.html"), "<h2 id=\"there\">There</h2><a href=\"../index.html#nowhere\">bad</a><img src=\"none.png\" alt=\"\">");

            CollectionAssert.AreEquivalent(
                s_deadLinks,
                LinkChecker.Check(folder).ToArray());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void APageWithABase_LeadsToFoldersFromThere()
    {
        string folder = Directory.CreateTempSubdirectory("docs-site").FullName;
        try
        {
            _ = Directory.CreateDirectory(Path.Combine(folder, "guides", "a"));
            File.WriteAllText(Path.Combine(folder, "index.html"), Publication.Relative("<base href=\"/\"><a href=\"guides/a/#there\">good</a>", "index.html"));
            File.WriteAllText(Path.Combine(folder, "guides", "a", "index.html"), Publication.Relative("<base href=\"/\"><h2 id=\"there\">There</h2><a href=\"./\">good</a><a href=\"guides/a/#there\">good</a><a href=\"guides/b/\">bad</a>", "guides/a/index.html"));

            Assert.AreEqual("guides/a/index.html: guides/b/ does not exist", Assert.ContainsSingle(LinkChecker.Check(folder)));
            Assert.Contains("<base href=\"../../\">", File.ReadAllText(Path.Combine(folder, "guides", "a", "index.html")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void Markdown_IsWrittenAsHtml_WithoutItsComments()
    {
        const string Source = """
            # The title

            <!-- snippet-context
            using System;
            -->

            First words (FR-TXT-001) with `Known` and `unknown`.

            ## A part

            ```csharp
            var x = "<b>"; // why
            ```

            ## A part

            | A | B |
            |---|--:|
            | 1 | [two](other.md) |
            """;

        Article article = MarkdownHtml.Convert(Source, static target => target + "!", static term => term == "Known" ? "known.html" : null);

        Assert.AreEqual("The title", article.Title);
        Assert.AreEqual("First words with Known and unknown.", article.Lead);
        CollectionAssert.AreEqual(s_ids, article.Headings.Select(static h => h.Id).ToArray());
        Assert.Contains("<a class=\"term\" href=\"known.html\"><code>Known</code></a>", article.Html);
        Assert.Contains("<code>unknown</code>", article.Html);
        Assert.Contains("<span class=\"k\">var</span> x = <span class=\"s\">&quot;&lt;b&gt;&quot;</span>; <span class=\"c\">// why</span>", article.Html);
        Assert.Contains("<td class=\"right\"><a href=\"other.md!\">two</a></td>", article.Html);
        Assert.DoesNotContain("snippet-context", article.Html);
    }

    [TestMethod]
    [TestCategory("FR-PLT-044")]
    public void EveryGuide_HasAPlace_AndNoPlaceIsEmpty()
    {
        var config = SiteConfig.Load(Path.Combine(Repository.Root, "docs", "site", "site.json"));
        string[] listed = [.. config.Sections.SelectMany(static s => s.Pages)];

        CollectionAssert.AllItemsAreUnique(listed);
        CollectionAssert.AreEqual(Array.Empty<string>(), listed.Where(static page => !File.Exists(Path.Combine(Repository.Root, page))).ToArray(), "listed in docs/site/site.json but not there");
        string[] guides = [.. Directory.EnumerateFiles(Path.Combine(Repository.Root, "docs", "guides"), "*.md").Select(static f => "docs/guides/" + Path.GetFileName(f)).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(Array.Empty<string>(), guides.Except(listed).ToArray(), "guides that docs/site/site.json does not list");
    }

    [TestMethod]
    public void TheReference_HasAPageForEachPublicType_WithItsMembers()
    {
        ApiPage[] pages = [.. new ApiReference([typeof(PowerSharp.Primitives.Length).Assembly]).Pages()];

        ApiPage length = pages.Single(static p => p.Name == "Length");
        Assert.AreEqual("api/PowerSharp.Primitives/Length/", length.Path);
        Assert.Contains("struct", length.Kind);
        CollectionAssert.IsSubsetOf(s_lengthMembers, length.Members.ToArray());
        Assert.IsGreaterThan(20, length.Summary.Length);
        Assert.AreEqual(typeof(PowerSharp.Primitives.Length).Assembly.GetExportedTypes().Count(static t => !t.Name.Contains('<', StringComparison.Ordinal)), pages.Length);
        Assert.IsFalse(pages.Any(static p => Requirement().IsMatch(p.Summary)), "a summary names a requirement");
    }

    [TestMethod]
    public void TheCodeOfTheFirstPage_NamesTheShapesOfItsSlide()
    {
        using Presentation deck = HeroSlide.Build();
        string[] named = [.. Marks().Matches(FrontPage.Region("HeroSlide.cs", "hero")).Select(static m => m.Groups[1].Value)];

        CollectionAssert.AreEquivalent(named, deck.Slides[0].Shapes.Shapes.Select(static s => s.Name).ToArray());
        string svg = SlideGallery.Draw(deck.Slides[0], SlideGallery.Fonts(Path.Combine(Repository.Root, "docs", "site", "assets")));
        foreach (string name in named)
        {
            Assert.Contains($"data-shape=\"{name}\"", svg);
        }
    }

    [GeneratedRegex("//@(\\w+)")]
    private static partial Regex Marks();

    [GeneratedRegex(@"\((?:FR|NFR)-")]
    private static partial Regex Requirement();
}
