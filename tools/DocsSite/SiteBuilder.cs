// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using PowerSharp.DocsPlayground;

namespace PowerSharp.DocsSite;

/// <summary>Writes what is on one version of the site into a folder: every page as data for the Angular app of apps/docs, and the slides, files, pictures and schemas that the pages show.</summary>
internal sealed partial class SiteBuilder(string repository, string output, string version)
{
    private static readonly JsonSerializerOptions s_json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private static readonly string[] s_guideFolders = ["guides/", "guide/", "user/", "articles/", "agents/", "ai/"];

    private readonly SiteConfig _config = SiteConfig.Load(Path.Combine(repository, "docs", "site", "site.json"));
    private readonly Dictionary<string, string> _pages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _terms = new(StringComparer.Ordinal);
    private readonly JsonArray _search = [];
    private readonly List<string> _written = [];
    private readonly PlaygroundPages _playground = new(repository, output);

    /// <summary>What is wrong with the sources: links that lead nowhere. The content is written all the same, so the pages can be looked at.</summary>
    public List<string> Problems { get; } = [];

    public void Build()
    {
        _ = Directory.CreateDirectory(output);
        MapGuides();
        Codes();
        Api();
        Guides();
        Schemas();
        Performance();
        var front = new FrontPage(Path.Combine(repository, "docs", "site", "assets"), output, source => _pages[source]);
        WriteJson("front.json", front.Write());
        _written.Add("");
        // After the first page, whose deck the examples open.
        Playground();
        foreach (string name in new[] { "llms.txt", "llms-full.txt" })
        {
            File.WriteAllText(Path.Combine(output, name), RewriteForModels(File.ReadAllText(Path.Combine(repository, "docs", name))));
        }

        WriteJson("site.json", new { _config.Title, _config.Repository, Version = version });
        WriteJson("search.json", _search);
        WriteJson("pages.json", _written.Order(StringComparer.Ordinal));
        File.Copy(Path.Combine(repository, "docs", "site", "assets", "icon.svg"), Path.Combine(output, "icon.svg"), overwrite: true);
    }

    // llms.txt links to files beside it in docs/; on the site they are pages.
    private string RewriteForModels(string text)
    {
        return RelativeLinks().Replace(text, match =>
    {
        string[] parts = match.Groups[1].Value.Split('#', 2);
        string source = "docs/" + parts[0];
        string fragment = parts.Length == 2 ? "#" + parts[1] : "";
        return "](" + (_pages.TryGetValue(source, out string? page) ? page : parts[0].StartsWith("reference/codes", StringComparison.Ordinal) ? "codes/" : _config.Repository + "/blob/main/" + source + fragment) + ")";
    });
    }

    private void MapGuides()
    {
        foreach (string source in _config.Sections.SelectMany(static s => s.Pages))
        {
            string rest = Path.ChangeExtension(source.StartsWith("docs/", StringComparison.Ordinal) ? source["docs/".Length..] : source.ToLowerInvariant(), null);
            string? folder = s_guideFolders.FirstOrDefault(f => rest.StartsWith(f, StringComparison.Ordinal));
            string name = (folder is null ? rest : rest[folder.Length..]).Replace('/', '-');
            string page = $"guides/{name}/";
            if (_pages.ContainsValue(page))
            {
                page = $"guides/{name}-{(folder ?? "more").TrimEnd('/')}/";
            }

            _pages.Add(source, page);
        }
    }

    private void Guides()
    {
        (string Source, string Page, string Section, Article Article)[] all = [.. _config.Sections.SelectMany(section => section.Pages.Select(source =>
            (source, _pages[source], section.Title, MarkdownHtml.Convert(File.ReadAllText(Path.Combine(repository, source)), target => Link(source, target), term => _terms.TryGetValue(term, out string? page) ? page : null))))];
        WriteJson("lists/guides.json", new ListData("Guides", [.. _config.Sections.Select(s => new ListGroup(s.Title, [.. all.Where(a => a.Section == s.Title).Select(static a => new LinkData(a.Page, a.Article.Title))]))]));
        for (int i = 0; i < all.Length; i++)
        {
            (string source, string page, string section, Article article) = all[i];
            string title = all.Count(a => a.Article.Title == article.Title) > 1 ? $"{article.Title} ({section})" : article.Title;
            Write(new PageData(page, title, article.Lead, "guides", article.Title, _playground.LinksOf(source) + article.Html)
            {
                Where = section,
                List = "guides",
                OnPage = OnPage(article.Headings),
                Previous = i > 0 ? new LinkData(all[i - 1].Page, all[i - 1].Article.Title) : null,
                Next = i < all.Length - 1 ? new LinkData(all[i + 1].Page, all[i + 1].Article.Title) : null,
                Edit = $"{_config.Repository}/edit/main/{source}",
            });
            Find(article.Title, page, "Guide", article.Lead, string.Join(' ', article.Headings.Select(static h => h.Text)));
            foreach (Heading heading in article.Headings.Where(static h => h.Level <= 3))
            {
                Find(heading.Text, page + "#" + heading.Id, article.Title, "", "");
            }
        }
    }

    // Where a link of a guide leads: to a page of the site, to a copied picture, or to the file in the repository.
    private string Link(string source, string target)
    {
        if (target.StartsWith('#') || target.Contains("://", StringComparison.Ordinal) || target.StartsWith("mailto:", StringComparison.Ordinal))
        {
            return target;
        }

        string[] parts = target.Split('#', 2);
        string fragment = parts.Length == 2 ? "#" + parts[1] : "";
        string full = Path.GetFullPath(Path.Combine(repository, Path.GetDirectoryName(source)!, Uri.UnescapeDataString(parts[0])));
        string file = Path.GetRelativePath(repository, full).Replace('\\', '/');
        if (_pages.TryGetValue(file, out string? page))
        {
            return page + fragment;
        }

        if (file == "docs/reference/codes.md")
        {
            return fragment.Length > 1 && _terms.TryGetValue(fragment[1..].ToUpperInvariant(), out string? code) ? code : "codes/";
        }

        if (!File.Exists(full) && !Directory.Exists(full))
        {
            Problems.Add($"{source}: {target} does not exist");
            return target;
        }

        if (Path.GetExtension(file) is ".png" or ".svg" or ".jpg" or ".gif" or ".webp")
        {
            string copy = Path.Combine(output, "pictures", file["docs/".Length..]);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(full, copy, overwrite: true);
            return "pictures/" + file["docs/".Length..];
        }

        return $"{_config.Repository}/{(Directory.Exists(full) ? "tree" : "blob")}/main/{file}{fragment}";
    }

    private void Codes()
    {
        JsonNode registry = JsonNode.Parse(File.ReadAllText(Path.Combine(repository, "eng", "diagnostics", "registry.json")))!;
        IGrouping<int, JsonNode>[] chapters = [.. registry["codes"]!.AsArray().Select(static c => c!).GroupBy(static c => (int)c["chapter"]!).OrderBy(static g => g.Key)];
        Dictionary<int, string> titles = chapters.ToDictionary(static g => g.Key, g => ChapterTitle(g.Key));
        var index = new StringBuilder("<p class=\"lead\">Every problem has a code that stays the same between versions. <code>PS</code> codes report what happened to a file, <code>PSA</code> codes refuse an operation, and <code>PSL</code> codes are findings about a deck.</p>");
        WriteJson("lists/codes.json", new ListData("Codes", [new ListGroup("Areas", [.. chapters.Select(c => new LinkData(Page(c.Key), titles[c.Key]))])]));
        foreach (IGrouping<int, JsonNode> chapter in chapters)
        {
            string page = Page(chapter.Key);
            JsonNode[] codes = [.. chapter.OrderBy(static c => (string)c["code"]!, StringComparer.Ordinal)];
            _ = index.Append(CultureInfo.InvariantCulture, $"<h2><a href=\"{page}\">{MarkdownHtml.Escape(titles[chapter.Key])}</a></h2><ul class=\"names\">");
            var body = new StringBuilder();
            foreach (JsonNode code in codes)
            {
                string id = (string)code["code"]!;
                string name = (string)code["name"]!;
                string kind = (string)code["kind"]! switch { "operationError" => "Refused operation", "lintRule" => "Finding", _ => "Report" };
                string severity = (string?)code["severity"] is { } s ? $"<span class=\"tag {s}\">{s}</span>" : "";
                _terms[id] = page + "#" + id;
                Find(id + " " + name, page + "#" + id, kind, (string?)code["message"] ?? "", "");
                _ = index.Append(CultureInfo.InvariantCulture, $"<li><a href=\"{page}#{id}\"><code>{id}</code> {Words(name)}</a></li>");
                _ = body.Append(CultureInfo.InvariantCulture, $"<section class=\"code-entry\" id=\"{id}\"><h2><code>{id}</code> {Words(name)}<a class=\"anchor\" href=\"#{id}\" aria-label=\"Link to {id}\"></a></h2><p class=\"facts\"><span>{kind}</span>{severity}</p>");
                _ = body.Append(CultureInfo.InvariantCulture, $"<p class=\"message\">{Inline((string?)code["message"])}</p><p>{Inline((string?)code["remediation"])}</p></section>\n");
            }

            _ = index.Append("</ul>");
            Write(new PageData(page, titles[chapter.Key] + ": codes", $"What the codes about {titles[chapter.Key].ToLowerInvariant()} mean and what to do.", "codes", titles[chapter.Key], body.ToString()) { Where = "Codes", List = "codes" });
        }

        Write(new PageData("codes/", "Codes", "Every diagnostic, operation error and lint rule with its remedy.", "codes", "Codes", index.ToString()));

        string Page(int chapter)
        {
            return $"codes/{MarkdownHtml.Slug(titles[chapter]).Replace("--", "-", StringComparison.Ordinal)}/";
        }
    }

    // "05. Diagnostics, limits, cancellation and resource loading"
    private string ChapterTitle(int chapter)
    {
        string file = Directory.EnumerateFiles(Path.Combine(repository, "docs", "spec"), string.Create(CultureInfo.InvariantCulture, $"{chapter:00}-*.md")).Single();
        string title = File.ReadLines(file).First(static line => line.StartsWith("# ", StringComparison.Ordinal))[2..];
        int point = title.IndexOf(". ", StringComparison.Ordinal);
        return point < 0 ? title : title[(point + 2)..];
    }

    private static string Inline(string? markdown)
    {
        return Inline(markdown, static target => target);
    }

    private static string Inline(string? markdown, Func<string, string> link)
    {
        if (string.IsNullOrEmpty(markdown))
        {
            return "";
        }

        string html = MarkdownHtml.Convert(markdown, link).Html.Trim();
        return html.StartsWith("<p>", StringComparison.Ordinal) && html.IndexOf("</p>", StringComparison.Ordinal) == html.Length - 4 ? html[3..^4] : html;
    }

    // ContentNotConvertible -> Content not convertible
    private static string Words(string name)
    {
        string words = Capitals().Replace(name, static m => " " + m.Value);
        return words[..1] + words[1..].ToLowerInvariant();
    }

    private void Api()
    {
        string folder = AppContext.BaseDirectory;
        var api = new ApiReference(Directory.EnumerateFiles(folder, "PowerSharp*.dll")
            .Where(static file => Path.GetFileName(file).StartsWith("PowerSharp", StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(Assembly.LoadFrom));
        ApiPage[] pages = [.. api.Pages()];
        foreach (IGrouping<string, ApiPage> same in pages.GroupBy(static p => p.Name).Where(static g => g.Count() == 1 && g.Key.Length > 3))
        {
            _terms.TryAdd(same.Key, same.Single().Path);
        }

        IGrouping<string, ApiPage>[] namespaces = [.. pages.GroupBy(static p => p.Namespace)];
        var index = new StringBuilder();
        _ = index.Append(CultureInfo.InvariantCulture, $"<p class=\"lead\">{pages.Length.ToString("N0", CultureInfo.InvariantCulture)} public types in {namespaces.Length} namespaces. A deck starts at <a href=\"api/PowerSharp/Presentation/\"><code>Presentation</code></a>.</p>");
        foreach (IGrouping<string, ApiPage> space in namespaces)
        {
            _ = index.Append(CultureInfo.InvariantCulture, $"<h2 id=\"{space.Key}\">{space.Key}</h2><ul class=\"names\">");
            foreach (ApiPage page in space)
            {
                _ = index.Append(CultureInfo.InvariantCulture, $"<li><a href=\"{MarkdownHtml.Escape(page.Path)}\"><code>{MarkdownHtml.Escape(page.Name)}</code></a></li>");
            }

            _ = index.Append("</ul>");
            WriteJson($"lists/{space.Key}.json", new ListData("Types", [new ListGroup(space.Key, [.. space.Select(static p => new LinkData(p.Path, p.Name))])]));
        }

        foreach (ApiPage page in pages)
        {
            string title = pages.Count(p => p.Name == page.Name) > 1 ? $"{page.Name} ({page.Namespace})" : page.Name;
            Write(new PageData(page.Path, title, page.Summary, "api", Breaks(page.Name), page.Html) { Where = page.Kind, List = page.Namespace, OnPage = OnPage(page.Headings) });
            Find(page.Name, page.Path, page.Namespace, page.Summary, string.Join(' ', page.Members.Distinct(StringComparer.Ordinal)));
        }

        Write(new PageData("api/", "API reference", "Every public type of PowerSharp.", "api", "API reference", index.ToString()));
    }

    // A long name may break before a capital letter.
    private static string Breaks(string name)
    {
        return Capitals().Replace(name, static m => "\u200b" + m.Value);
    }

    private void Schemas()
    {
        var html = new StringBuilder("<p class=\"lead\">The JSON Schema of everything that a program or model exchanges with PowerSharp.</p>" + MarkdownHtml.TableStart("Schema", "What it describes") + "<thead><tr><th scope=\"col\">Schema</th><th scope=\"col\">What it describes</th></tr></thead><tbody>");
        string source = Path.Combine(repository, "schemas", "agent");
        foreach (string file in Directory.EnumerateFiles(source, "*.schema.json").Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(file);
            JsonNode schema = JsonNode.Parse(File.ReadAllText(file))!;
            _ = Directory.CreateDirectory(Path.Combine(output, "schemas"));
            File.Copy(file, Path.Combine(output, "schemas", name), overwrite: true);
            string about = Specification().Replace((string?)schema["description"] ?? "", "");
            _ = html.Append(CultureInfo.InvariantCulture, $"<tr><td><a href=\"schemas/{name}\"><code>{name[..^".schema.json".Length]}</code></a></td><td>{Inline(about)}</td></tr>\n");
            Find(name[..^".schema.json".Length], "schemas/" + name, "Schema", about, "");
        }

        Write(new PageData("schemas/", "Schemas", "The JSON schemas of PowerSharp.", "", "Schemas", html.Append("</tbody></table></div>").ToString()));
    }

    private void Performance()
    {
        var pages = new PerformancePages(repository, output, text => Inline(text, target => Link(PerformancePages.BudgetSource, target)));
        foreach (PageData page in pages.Write())
        {
            Write(page);
            Find(page.Heading, page.Path, "Page", page.Description, "speed budget benchmark memory");
        }
    }

    private void Playground()
    {
        (int code, int operations) = _playground.CopyProgram();
        var titles = _playground.Examples.Select(static e => e.Example.Guide).Distinct(StringComparer.Ordinal)
            .ToDictionary(static guide => guide, guide => MarkdownHtml.Convert(File.ReadAllText(Path.Combine(repository, guide)), static target => target).Title, StringComparer.Ordinal);
        Compiler compiler = PlaygroundPages.NewCompiler(repository);
        PlayData[] pages =
        [
            new(PlaygroundPages.CodePage, "C# playground", "Change C# code and see the slide that it makes, in your browser.", "C# playground", "code", code, Run(PlaygroundPages.CodePage), new LinkData(PlaygroundPages.OperationsPage, "Operations playground")),
            new(PlaygroundPages.OperationsPage, "Operations playground", "Edit a deck with JSON operations or make one from Markdown, in your browser.", "Operations playground", "operations", operations, Run(PlaygroundPages.OperationsPage), new LinkData(PlaygroundPages.CodePage, "C# playground")),
        ];
        foreach (PlayData page in pages)
        {
            WriteJson(page.Path.TrimEnd('/') + ".json", page with { Title = page.Title + " | " + _config.Title });
            _written.Add(page.Path);
            Find(page.Heading, page.Path, "Playground", page.Description, "try wasm webassembly browser");
            foreach (ExampleData example in page.Examples)
            {
                Find(example.Name, page.Path + "#" + example.Id, page.Heading, example.About, "example try");
            }
        }

        string html = new PlaygroundStart(repository, output).WriteAsync(pages, _playground.Examples.Select(static e => e.Example), code, operations, compiler).GetAwaiter().GetResult();
        Write(new PageData("playground/", "Playground", "Try PowerSharp in the browser, in C# or with JSON operations.", "playground", "Playground", html));
        Problems.AddRange(_playground.Problems);

        ExampleData[] Run(string page)
        {
            return [.. _playground.RunAsync(page, compiler, guide => new LinkData(_pages[guide], titles[guide])).GetAwaiter().GetResult()];
        }
    }

    // An entry of the search: title, address, what it is, a sentence, further words.
    private void Find(string title, string page, string kind, string about, string words)
    {
        _search.Add(new JsonArray(title, page, kind, Html.Shorten(about, 120), words));
    }

    private static LinkData[] OnPage(IReadOnlyList<Heading> headings)
    {
        LinkData[] shown = [.. headings.Where(static h => h.Level is 2).Select(static h => new LinkData(h.Id, h.Text))];
        return shown.Length < 2 ? [] : shown;
    }

    // The base of every page is the root of the site, so a link to a place on the same page needs the address of the page too.
    private void Write(PageData page)
    {
        WriteJson(page.Path.TrimEnd('/') + ".json", page with
        {
            Title = page.Title + " | " + _config.Title,
            Description = Html.Shorten(page.Description, 180),
            Html = page.Html.Replace("href=\"#", $"href=\"{MarkdownHtml.Escape(page.Path)}#", StringComparison.Ordinal),
        });
        _written.Add(page.Path);
    }

    private void WriteJson<T>(string path, T value)
    {
        string file = Path.Combine(output, "content", path);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, JsonSerializer.Serialize(value, s_json));
    }

    [GeneratedRegex(@"\]\((?!https?:)([^)\s]+)\)")]
    private static partial Regex RelativeLinks();

    [GeneratedRegex("(?<=[a-z0-9])[A-Z]")]
    private static partial Regex Capitals();

    [GeneratedRegex(@"\s*\((?:spec|FR-|NFR-)[^)]*\)")]
    private static partial Regex Specification();
}
