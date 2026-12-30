// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PowerSharp.DocsSite;

/// <summary>Writes one version of the site into a folder.</summary>
internal sealed partial class SiteBuilder(string repository, string output, string version)
{
    private static readonly JsonSerializerOptions s_json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly string[] s_guideFolders = ["guides/", "guide/", "user/", "articles/", "agents/", "ai/"];

    private readonly SiteConfig _config = SiteConfig.Load(Path.Combine(repository, "docs", "site", "site.json"));
    private readonly Dictionary<string, string> _pages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _terms = new(StringComparer.Ordinal);
    private readonly JsonArray _search = [];
    private readonly List<string> _written = [];

    /// <summary>What is wrong with the sources: links that lead nowhere. The site is written all the same, so the pages can be looked at.</summary>
    public List<string> Problems { get; } = [];

    public void Build()
    {
        _ = Directory.CreateDirectory(output);
        CopyAssets();
        MapGuides();
        Codes();
        Api();
        Guides();
        Schemas();
        var front = new FrontPage(Path.Combine(repository, "docs", "site", "assets"), output, source => _pages[source]);
        Write("index.html", _config.Title, "Create, read, edit and draw PowerPoint decks in C#, on every system and without Office.", "", front.Write(), "front");
        Write("404.html", "Page not found", "This page does not exist.", "", "<main id=\"content\" class=\"lost\"><h1>This slide is not in the deck</h1><p>The page has moved or never existed. Search for it, or go back to the <a href=\"index.html\">first page</a>.</p></main>", "plain");
        foreach (string name in new[] { "llms.txt", "llms-full.txt" })
        {
            File.WriteAllText(Path.Combine(output, name), RewriteForModels(File.ReadAllText(Path.Combine(repository, "docs", name))));
        }

        File.WriteAllText(Path.Combine(output, "assets", "search.json"), _search.ToJsonString(s_json));
        File.WriteAllLines(Path.Combine(output, "pages.txt"), _written.Order(StringComparer.Ordinal));
        Problems.AddRange(LinkChecker.Check(output));
        Problems.AddRange(AccessibilityChecker.Check(output));
    }

    // llms.txt links to files beside it in docs/; on the site they are pages.
    private string RewriteForModels(string text)
    {
        return RelativeLinks().Replace(text, match =>
    {
        string[] parts = match.Groups[1].Value.Split('#', 2);
        string source = "docs/" + parts[0];
        string fragment = parts.Length == 2 ? "#" + parts[1] : "";
        return "](" + (_pages.TryGetValue(source, out string? page) ? page : parts[0].StartsWith("reference/codes", StringComparison.Ordinal) ? "codes/index.html" : _config.Repository + "/blob/main/" + source + fragment) + ")";
    });
    }

    private void CopyAssets()
    {
        string source = Path.Combine(repository, "docs", "site", "assets");
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).Where(static f => !f.EndsWith(".ttf", StringComparison.Ordinal)))
        {
            string target = Path.Combine(output, "assets", Path.GetRelativePath(source, file));
            _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private void MapGuides()
    {
        foreach (string source in _config.Sections.SelectMany(static s => s.Pages))
        {
            string rest = Path.ChangeExtension(source.StartsWith("docs/", StringComparison.Ordinal) ? source["docs/".Length..] : source.ToLowerInvariant(), null);
            string? folder = s_guideFolders.FirstOrDefault(f => rest.StartsWith(f, StringComparison.Ordinal));
            string name = (folder is null ? rest : rest[folder.Length..]).Replace('/', '-');
            string page = $"guides/{name}.html";
            if (_pages.ContainsValue(page))
            {
                page = $"guides/{name}-{(folder ?? "more").TrimEnd('/')}.html";
            }

            _pages.Add(source, page);
        }
    }

    private void Guides()
    {
        (string Source, string Page, string Section, Article Article)[] all = [.. _config.Sections.SelectMany(section => section.Pages.Select(source =>
            (source, _pages[source], section.Title, MarkdownHtml.Convert(File.ReadAllText(Path.Combine(repository, source)), target => Link(source, target), term => _terms.TryGetValue(term, out string? page) ? "../" + page : null))))];
        for (int i = 0; i < all.Length; i++)
        {
            (string source, string page, string section, Article article) = all[i];
            string contents = Html.Contents("Guides", _config.Sections.Select(s => (s.Title, all.Where(a => a.Section == s.Title).Select(a => (a.Page["guides/".Length..], a.Article.Title, a.Page == page)))));
            StringBuilder body = new StringBuilder("<div class=\"frame\">").Append(contents);
            _ = body.Append(CultureInfo.InvariantCulture, $"<main id=\"content\"><p class=\"where\">{MarkdownHtml.Escape(section)}</p><h1>{MarkdownHtml.Escape(article.Title)}</h1>\n{article.Html}");
            _ = body.Append("<nav class=\"next\" aria-label=\"Next and previous page\">");
            _ = i > 0 ? body.Append(CultureInfo.InvariantCulture, $"<a rel=\"prev\" href=\"{all[i - 1].Page["guides/".Length..]}\"><small>Previous</small>{MarkdownHtml.Escape(all[i - 1].Article.Title)}</a>") : body;
            _ = i < all.Length - 1 ? body.Append(CultureInfo.InvariantCulture, $"<a rel=\"next\" href=\"{all[i + 1].Page["guides/".Length..]}\"><small>Next</small>{MarkdownHtml.Escape(all[i + 1].Article.Title)}</a>") : body;
            _ = body.Append(CultureInfo.InvariantCulture, $"</nav><p class=\"edit\"><a href=\"{_config.Repository}/edit/main/{source}\">Improve this page</a></p></main>").Append(Html.OnPage(article.Headings)).Append("</div>");
            string title = all.Count(a => a.Article.Title == article.Title) > 1 ? $"{article.Title} ({section})" : article.Title;
            Write(page, title, article.Lead, "guides", body.ToString(), "reading");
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
            return page["guides/".Length..] + fragment;
        }

        if (file == "docs/reference/codes.md")
        {
            return fragment.Length > 1 && _terms.TryGetValue(fragment[1..].ToUpperInvariant(), out string? code) ? "../" + code : "../codes/index.html";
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
            return "../pictures/" + file["docs/".Length..];
        }

        return $"{_config.Repository}/{(Directory.Exists(full) ? "tree" : "blob")}/main/{file}{fragment}";
    }

    private void Codes()
    {
        JsonNode registry = JsonNode.Parse(File.ReadAllText(Path.Combine(repository, "eng", "diagnostics", "registry.json")))!;
        IGrouping<int, JsonNode>[] chapters = [.. registry["codes"]!.AsArray().Select(static c => c!).GroupBy(static c => (int)c["chapter"]!).OrderBy(static g => g.Key)];
        Dictionary<int, string> titles = chapters.ToDictionary(static g => g.Key, g => ChapterTitle(g.Key));
        var index = new StringBuilder("<main id=\"content\" class=\"wide\"><h1>Codes</h1><p class=\"lead\">Every problem has a code that stays the same between versions. <code>PS</code> codes report what happened to a file, <code>PSA</code> codes refuse an operation, and <code>PSL</code> codes are findings about a deck.</p>");
        foreach (IGrouping<int, JsonNode> chapter in chapters)
        {
            string page = $"codes/{MarkdownHtml.Slug(titles[chapter.Key]).Replace("--", "-", StringComparison.Ordinal)}.html";
            JsonNode[] codes = [.. chapter.OrderBy(static c => (string)c["code"]!, StringComparer.Ordinal)];
            _ = index.Append(CultureInfo.InvariantCulture, $"<h2><a href=\"{page["codes/".Length..]}\">{MarkdownHtml.Escape(titles[chapter.Key])}</a></h2><ul class=\"names\">");
            StringBuilder body = new StringBuilder("<div class=\"frame\">").Append(Html.Contents("Codes", [("Areas", chapters.Select(c => ($"{MarkdownHtml.Slug(titles[c.Key]).Replace("--", "-", StringComparison.Ordinal)}.html", titles[c.Key], c.Key == chapter.Key)))]));
            _ = body.Append(CultureInfo.InvariantCulture, $"<main id=\"content\"><p class=\"where\">Codes</p><h1>{MarkdownHtml.Escape(titles[chapter.Key])}</h1>\n");
            foreach (JsonNode code in codes)
            {
                string id = (string)code["code"]!;
                string name = (string)code["name"]!;
                string kind = (string)code["kind"]! switch { "operationError" => "Refused operation", "lintRule" => "Finding", _ => "Report" };
                string severity = (string?)code["severity"] is { } s ? $"<span class=\"tag {s}\">{s}</span>" : "";
                _terms[id] = page + "#" + id;
                Find(id + " " + name, page + "#" + id, kind, (string?)code["message"] ?? "", "");
                _ = index.Append(CultureInfo.InvariantCulture, $"<li><a href=\"{page["codes/".Length..]}#{id}\"><code>{id}</code> {Words(name)}</a></li>");
                _ = body.Append(CultureInfo.InvariantCulture, $"<section class=\"code-entry\" id=\"{id}\"><h2><code>{id}</code> {Words(name)}<a class=\"anchor\" href=\"#{id}\" aria-label=\"Link to {id}\"></a></h2><p class=\"facts\"><span>{kind}</span>{severity}</p>");
                _ = body.Append(CultureInfo.InvariantCulture, $"<p class=\"message\">{Inline((string?)code["message"])}</p><p>{Inline((string?)code["remediation"])}</p></section>\n");
            }

            _ = index.Append("</ul>");
            Write(page, titles[chapter.Key] + ": codes", $"What the codes about {titles[chapter.Key].ToLowerInvariant()} mean and what to do.", "codes", body.Append("</main></div>").ToString(), "reading");
        }

        Write("codes/index.html", "Codes", "Every diagnostic, operation error and lint rule with its remedy.", "codes", index.Append("</main>").ToString(), "listing");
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
        if (string.IsNullOrEmpty(markdown))
        {
            return "";
        }

        string html = MarkdownHtml.Convert(markdown, static target => target).Html.Trim();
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
        var api = new ApiReference(Directory.EnumerateFiles(folder, "PowerSharp*.dll").Order(StringComparer.Ordinal).Select(Assembly.LoadFrom));
        ApiPage[] pages = [.. api.Pages()];
        foreach (IGrouping<string, ApiPage> same in pages.GroupBy(static p => p.Name).Where(static g => g.Count() == 1 && g.Key.Length > 3))
        {
            _terms.TryAdd(same.Key, same.Single().Path);
        }

        IGrouping<string, ApiPage>[] namespaces = [.. pages.GroupBy(static p => p.Namespace)];
        var index = new StringBuilder("<main id=\"content\" class=\"wide\"><h1>API reference</h1>");
        _ = index.Append(CultureInfo.InvariantCulture, $"<p class=\"lead\">{pages.Length.ToString("N0", CultureInfo.InvariantCulture)} public types in {namespaces.Length} namespaces. A deck starts at <a href=\"PowerSharp/Presentation.html\"><code>Presentation</code></a>.</p>");
        foreach (IGrouping<string, ApiPage> space in namespaces)
        {
            _ = index.Append(CultureInfo.InvariantCulture, $"<h2 id=\"{space.Key}\">{space.Key}</h2><ul class=\"names\">");
            foreach (ApiPage page in space)
            {
                _ = index.Append(CultureInfo.InvariantCulture, $"<li><a href=\"{MarkdownHtml.Escape(page.Path["api/".Length..])}\"><code>{MarkdownHtml.Escape(page.Name)}</code></a></li>");
            }

            _ = index.Append("</ul>");
        }

        foreach (ApiPage page in pages)
        {
            string contents = Html.Contents("Types", [(page.Namespace, namespaces.Single(n => n.Key == page.Namespace).Select(p => (p.Path[(p.Path.LastIndexOf('/') + 1)..], p.Name, p == page)))]);
            string body = $"<div class=\"frame\">{contents}<main id=\"content\" class=\"type\"><p class=\"where\">{page.Kind}</p><h1>{Breaks(page.Name)}</h1>\n{page.Html}</main>{Html.OnPage(page.Headings)}</div>";
            string title = pages.Count(p => p.Name == page.Name) > 1 ? $"{page.Name} ({page.Namespace})" : page.Name;
            Write(page.Path, title, page.Summary, "api", body, "reading");
            Find(page.Name, page.Path, page.Namespace, page.Summary, string.Join(' ', page.Members.Distinct(StringComparer.Ordinal)));
        }

        Write("api/index.html", "API reference", "Every public type of PowerSharp.", "api", index.Append("</main>").ToString(), "listing");
    }

    // A long name may break before a capital letter.
    private static string Breaks(string name)
    {
        return MarkdownHtml.Escape(Capitals().Replace(name, static m => "\u200b" + m.Value));
    }

    private void Schemas()
    {
        var html = new StringBuilder("<main id=\"content\" class=\"wide\"><h1>Schemas</h1><p class=\"lead\">The JSON Schema of everything that a program or model exchanges with PowerSharp.</p>" + MarkdownHtml.TableStart("Schema", "What it describes") + "<thead><tr><th scope=\"col\">Schema</th><th scope=\"col\">What it describes</th></tr></thead><tbody>");
        string source = Path.Combine(repository, "schemas", "agent");
        foreach (string file in Directory.EnumerateFiles(source, "*.schema.json").Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(file);
            JsonNode schema = JsonNode.Parse(File.ReadAllText(file))!;
            _ = Directory.CreateDirectory(Path.Combine(output, "schemas"));
            File.Copy(file, Path.Combine(output, "schemas", name), overwrite: true);
            string about = Specification().Replace((string?)schema["description"] ?? "", "");
            _ = html.Append(CultureInfo.InvariantCulture, $"<tr><td><a href=\"{name}\"><code>{name[..^".schema.json".Length]}</code></a></td><td>{Inline(about)}</td></tr>\n");
            Find(name[..^".schema.json".Length], "schemas/" + name, "Schema", about, "");
        }

        Write("schemas/index.html", "Schemas", "The JSON schemas of PowerSharp.", "", html.Append("</tbody></table></div></main>").ToString(), "listing");
    }

    // An entry of the search: title, address, what it is, a sentence, further words.
    private void Find(string title, string page, string kind, string about, string words)
    {
        _search.Add(new JsonArray(title, page, kind, Html.Shorten(about, 120), words));
    }

    private void Write(string path, string title, string description, string area, string body, string bodyClass)
    {
        string file = Path.Combine(output, path);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, Html.Page(_config, version, path, title, description, area, body, bodyClass));
        _written.Add(path);
    }

    [GeneratedRegex(@"\]\((?!https?:)([^)\s]+)\)")]
    private static partial Regex RelativeLinks();

    [GeneratedRegex("(?<=[a-z0-9])[A-Z]")]
    private static partial Regex Capitals();

    [GeneratedRegex(@"\s*\((?:spec|FR-|NFR-)[^)]*\)")]
    private static partial Regex Specification();
}
