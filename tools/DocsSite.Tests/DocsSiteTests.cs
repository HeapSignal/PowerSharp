// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Bench;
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

    [TestMethod]
    [TestCategory("FR-NFR-073")]
    [TestCategory("NFR-NFR-266")]
    public void ThePagesAboutSpeed_ShowEachBudgetBesideItsValue_AndDrawTheTrend()
    {
        using TempRepository repository = SmallRepository();
        DateTimeOffset day = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        string runs = Path.Combine(repository.Root, PublishedRuns.DefaultFolder);
        _ = PublishedRuns.Add(runs, Run("R3", "aaaaaaaaaaaa", day, ("load.S", 12), ("save.S", 30)), "main");
        _ = PublishedRuns.Add(runs, Run("R3", "bbbbbbbbbbbb", day.AddDays(1), ("load.S", 10)), "main");

        PageData[] pages = [.. new PerformancePages(repository.Root, repository.Root, static text => text ?? "").Write()];

        const string Rows = """
            <tr id="NFR-NFR-001"><td>Loading an S deck must take at most 15 ms.</td><td>load.S at most 15 ms</td><td>10 ms, 95th percentile 10 ms</td><td>within the limit</td></tr>
            <tr id="NFR-NFR-002"><td>Saving must take at most 20 ms.</td><td>save.S at most 20 ms</td><td>30 ms, 95th percentile 30 ms</td><td><span class="tag error">over the limit</span></td></tr>
            <tr id="NFR-NFR-003"><td>Rendering is fast.</td><td>render.S at most 5 ms</td><td>render.S was not measured</td><td>not measured completely</td></tr>
            <tr id="NFR-NFR-004"><td>A package is small.</td><td>see the specification</td><td>held by the size check</td><td>checked by another test</td></tr>

            """;
        Assert.AreEqual("performance/", pages[0].Path);
        Assert.Contains(Rows.ReplaceLineEndings("\n"), pages[0].Html);
        Assert.Contains("These are not numbers of the reference computer.", pages[0].Html);
        Assert.Contains("a &lt;cpu&gt;, 8 logical cores, 32 GB of memory, an OS, .NET 10.0.0, in 2 runs from 2026-06-01 to 2026-06-02, the last of commit <code>bbbbbbbbb</code>", pages[0].Html);
        Assert.AreEqual("performance/benchmarks/", pages[1].Path);
        Assert.Contains("alt=\"Median time of load.S in 2 runs: 12.0 ms on 2026-06-01, 10.0 ms on 2026-06-02\"", pages[1].Html);
        Assert.DoesNotContain("save.S.svg", pages[1].Html, "one run is no trend");
        string chart = Assert.ContainsSingle(Directory.GetFiles(Path.Combine(repository.Root, "performance", "charts")));
        Assert.Contains("2 runs from 2026-06-01 to 2026-06-02", File.ReadAllText(chart));
    }

    [TestMethod]
    [TestCategory("NFR-NFR-266")]
    public void ThePagesAboutSpeed_PreferTheReferenceComputer_AndSayWhenThereIsNoRun()
    {
        using TempRepository repository = SmallRepository();
        DateTimeOffset day = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        string runs = Path.Combine(repository.Root, PublishedRuns.DefaultFolder);

        Assert.Contains("Nothing was measured yet.", First());
        _ = PublishedRuns.Add(runs, Run("R1", "aaaaaaaaaaaa", day, ("load.S", 14)), "main");
        _ = PublishedRuns.Add(runs, Run("unregistered", "bbbbbbbbbbbb", day.AddDays(1), ("load.S", 10)), "main");

        string page = First();

        Assert.Contains("The numbers are of the reference computer", page);
        Assert.Contains("14 ms, 95th percentile 14 ms", page);
        Assert.DoesNotContain("not numbers of the reference computer", page);

        string First()
        {
            return new PerformancePages(repository.Root, repository.Root, static text => text ?? "").Write()[0].Html;
        }
    }

    [TestMethod]
    [TestCategory("FR-AIX-200")]
    public void EverySchema_IsPublishedAtTheAddressInItsId()
    {
        string output = Directory.CreateTempSubdirectory("docs-site").FullName;
        try
        {
            Assert.IsEmpty(Publication.PublishSchemas(Repository.Root, output));

            string[] schemas = [.. Directory.EnumerateDirectories(Path.Combine(Repository.Root, "schemas")).SelectMany(static folder => Directory.EnumerateFiles(folder, "*.schema.json", SearchOption.AllDirectories))];
            Assert.HasCount(schemas.Length, Directory.GetFiles(output, "*.schema.json", SearchOption.AllDirectories));
            Assert.AreEqual(
                Repository.Read("schemas/cli/findings.schema.json"),
                File.ReadAllText(Path.Combine(output, "schemas", "cli", "findings", "1.0", "findings.schema.json")));
            foreach (Match link in SchemaLinks().Matches(Repository.Read("docs/llms.txt")))
            {
                Assert.IsTrue(File.Exists(Path.Combine(output, link.Groups[1].Value)), link.Value + " in llms.txt leads nowhere");
            }

            Assert.IsNotEmpty(SchemaLinks().Matches(Repository.Read("docs/llms.txt")));
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    [TestMethod]
    [TestCategory("FR-AIX-200")]
    public void ASchemaWithAnAddressElsewhere_OrOfAnotherSchema_IsReported()
    {
        string repository = Directory.CreateTempSubdirectory("docs-site").FullName;
        try
        {
            string schemas = Path.Combine(repository, "schemas", "agent");
            _ = Directory.CreateDirectory(schemas);
            File.WriteAllText(Path.Combine(schemas, "a.schema.json"), "{\"$id\":\"https://schemas.example.com/a/1.0/a.schema.json\"}");
            File.WriteAllText(Path.Combine(schemas, "b.schema.json"), "{\"$id\":\"" + Publication.Address + "schemas/b/1.0/b.schema.json\"}");
            File.WriteAllText(Path.Combine(schemas, "c.schema.json"), "{\"$id\":\"" + Publication.Address + "schemas/b/1.0/b.schema.json\"}");
            File.WriteAllText(Path.Combine(schemas, "d.schema.json"), "{\"$id\":\"" + Publication.Address + "schemas/../../d.schema.json\"}");
            File.WriteAllText(Path.Combine(schemas, "e.schema.json"), "{}");

            IReadOnlyList<string> problems = Publication.PublishSchemas(repository, Path.Combine(repository, "site"));

            Assert.AreEqual("a.schema.json c.schema.json d.schema.json e.schema.json", string.Join(' ', problems.Select(static problem => problem["schemas/agent/".Length..problem.IndexOf(':', StringComparison.Ordinal)])));
            Assert.HasCount(1, Directory.GetFiles(Path.Combine(repository, "site"), "*.json", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(repository, recursive: true);
        }
    }

    [TestMethod]
    public void TheLicensesOfTheSite_NameEveryFontAndEverythingInPowerSharp()
    {
        string licenses = Publication.Licenses(Repository.Root, "Package: a-package");

        Assert.Contains("Permission is hereby granted", licenses);
        Assert.Contains("Package: a-package", licenses);
        Assert.Contains("## Data generated from third-party sources", licenses);
        string[] fonts = [.. Directory.EnumerateFiles(Path.Combine(Repository.Root, "docs", "site", "assets", "fonts"), "*.ttf").Select(static file => Path.GetFileNameWithoutExtension(file)!)];
        Assert.IsNotEmpty(fonts);
        foreach (string font in fonts)
        {
            Assert.Contains($"\nThe font {font}\n", licenses);
        }

        Assert.Contains("Copyright 2020 The Archivo Project Authors", licenses);
        Assert.Contains("<a href=\"licenses.txt\">", Repository.Read("apps/docs/src/app/app.ts"), "every page leads to the licenses");
    }

    // The runs that are in the repository, as the site shows them.
    [TestMethod]
    [TestCategory("NFR-NFR-266")]
    public void ThePublishedRuns_GiveTheNumbersOfThePages()
    {
        IReadOnlyList<TrendRecord> runs = PublishedRuns.Read(Path.Combine(Repository.Root, PublishedRuns.DefaultFolder));

        Assert.IsNotEmpty(runs);
        Assert.IsGreaterThan(200, PublishedRuns.Newest(runs).Count);
        Assert.IsTrue(runs.SelectMany(static run => run.Run.Results).All(static result => result.SampleMs.Count == 0), "published runs have no samples");
        string output = Directory.CreateTempSubdirectory("docs-site").FullName;
        try
        {
            string page = new PerformancePages(Repository.Root, output, static text => text ?? "").Write()[0].Html;
            Assert.AreEqual(PublishedRuns.IsReference(runs[^1]), !page.Contains("These are not numbers of the reference computer.", StringComparison.Ordinal));
            Assert.AreEqual(PerfBudgets.Parse(Repository.Read(PerfBudgets.DefaultPath)).Budgets.Count, page.Split("<tr id=").Length - 1);
            Assert.DoesNotContain("(NFR-", page);
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    private static TempRepository SmallRepository()
    {
        return new TempRepository()
            .Write("docs/spec/35-nfr-performance.md", """
                | NFR-NFR-001 | Loading an S deck MUST take at most 15 ms (NFR-ARC-002). | P1 | M7 | B |
                | NFR-NFR-002 | Saving MUST take at most 20 ms. | P1 | M7 | B |
                | NFR-NFR-003 | Rendering is fast. | P1 | M7 | B |
                | NFR-NFR-004 | A package is small. | P1 | M7 | B |
                """)
            .Write(PerfBudgets.DefaultPath, """
                { "version": 1, "budgets": [
                  { "id": "NFR-NFR-001", "checks": [{ "benchmark": "load.S", "maxMs": 15 }] },
                  { "id": "NFR-NFR-002", "checks": [{ "benchmark": "save.S", "maxMs": 20 }] },
                  { "id": "NFR-NFR-003", "checks": [{ "benchmark": "render.S", "maxMs": 5 }] },
                  { "id": "NFR-NFR-004", "heldBy": "the size check" }] }
                """);
    }

    private static BenchmarkRun Run(string machine, string commit, DateTimeOffset time, params (string Id, double Milliseconds)[] results)
    {
        EnvironmentInfo computer = new(machine, "a <cpu>", 8, 8, 32L << 30, "an OS", "linux-x64", "10.0.0", "concurrent", false, true, false, true);
        return new BenchmarkRun(BenchmarkRun.CurrentSchemaVersion, [.. results.Select(result => new BenchmarkResult(
            result.Id, [], "load", "S", "input", "hash", computer, result.Milliseconds, result.Milliseconds, result.Milliseconds, 15, 2048, 1, 1, 0, 0, 0, "managed", commit, time) { SampleMs = [result.Milliseconds] })]);
    }

    [GeneratedRegex("//@(\\w+)")]
    private static partial Regex Marks();

    [GeneratedRegex(@"https://[^)\s]+?/(schemas/[^)\s]+\.schema\.json)")]
    private static partial Regex SchemaLinks();

    [GeneratedRegex(@"\((?:FR|NFR)-")]
    private static partial Regex Requirement();
}
