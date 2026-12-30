// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.DocsSite;

/// <summary>What surrounds a page.</summary>
internal static class Html
{
    // Two guides across, two down, and the shape that they hold.
    public const string Mark = "<svg class=\"mark\" viewBox=\"0 0 32 32\" aria-hidden=\"true\"><rect x=\"10\" y=\"10\" width=\"12\" height=\"12\"/><path d=\"M10 1v30M22 1v30M1 10h30M1 22h30\"/></svg>";

    /// <summary>Writes a complete page.</summary>
    /// <param name="config">The site.</param>
    /// <param name="path">The file of the page; every address on it is relative to that.</param>
    /// <param name="area">Which entry of the header is current: guides, api or codes.</param>
    public static string Page(SiteConfig config, string version, string path, string title, string description, string area, string body, string bodyClass)
    {
        string root = Root(path);
        string Current(string name)
        {
            return name == area ? " aria-current=\"true\"" : "";
        }
        return $"""
            <!DOCTYPE html>
            <html lang="en" data-root="{root}">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{MarkdownHtml.Escape(title == config.Title ? title + ": slides, written in C#" : title + " | " + config.Title)}</title>
            <meta name="description" content="{MarkdownHtml.Escape(Shorten(description, 180))}">
            <meta name="color-scheme" content="light dark">
            <link rel="icon" href="{root}assets/icon.svg" type="image/svg+xml">
            <link rel="preload" href="{root}assets/fonts/archivo.woff2" as="font" type="font/woff2" crossorigin>
            <link rel="stylesheet" href="{root}assets/site.css">
            <script src="{root}assets/theme.js"></script>
            <script src="{root}assets/site.js" defer></script>
            </head>
            <body class="{bodyClass}">
            <a class="skip" href="#content">Skip to the content</a>
            <header class="top">
            <a class="brand" href="{root}index.html" aria-label="{config.Title}">{Mark}<span>{config.Title}</span></a>
            <nav aria-label="Site"><a href="{root}guides/getting-started.html"{Current("guides")}>Guides</a><a href="{root}api/index.html"{Current("api")}>API</a><a href="{root}codes/index.html"{Current("codes")}>Codes</a></nav>
            <button type="button" class="find" aria-haspopup="dialog" aria-label="Search" aria-keyshortcuts="Control+K Meta+K"><svg viewBox="0 0 20 20" aria-hidden="true"><circle cx="8.5" cy="8.5" r="5.5"/><path d="m13 13 5 5"/></svg><span>Search</span><kbd aria-hidden="true">Ctrl K</kbd></button>
            <span class="version">{MarkdownHtml.Escape(version)}</span>
            <a class="source" href="{config.Repository}">GitHub</a>
            <button type="button" class="theme" aria-label="Switch between light and dark colors"><svg viewBox="0 0 20 20" aria-hidden="true"><circle cx="10" cy="10" r="7.5"/><path d="M10 2.5a7.5 7.5 0 0 1 0 15z"/></svg></button>
            </header>
            {(version == "next" ? "<p class=\"unreleased\">This is the next version, as it stands on the main branch. It can change before it is released.</p>" : "")}
            {body}
            <footer class="bottom"><p>{config.Title} is free software under the MIT license. It is a pre-release: its API can still change before 1.0.</p><nav class="versions" aria-label="Versions"></nav><nav aria-label="More"><a href="{config.Repository}">Source</a><a href="{root}llms.txt">llms.txt</a><a href="{root}schemas/index.html">Schemas</a><a href="{config.Repository}/issues">Report a problem</a></nav></footer>
            <dialog class="search" aria-label="Search"><form method="dialog"><input type="search" placeholder="Search guides, types and codes" aria-label="Search guides, types and codes" autocomplete="off" spellcheck="false"><button type="button">Close</button></form><p class="hint" role="status"></p><ul></ul></dialog>
            <p class="said" role="status"></p>
            </body>
            </html>

            """.ReplaceLineEndings("\n");
    }

    public static string Root(string path)
    {
        return string.Concat(Enumerable.Repeat("../", path.Count(static c => c == '/')));
    }

    public static string Shorten(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        int space = text.LastIndexOf(' ', length - 1);
        return text[..(space > 0 ? space : length)].TrimEnd(' ', ',', '.', ';', ':') + "...";
    }

    /// <summary>The list "On this page".</summary>
    public static string OnPage(IReadOnlyList<Heading> headings)
    {
        Heading[] shown = [.. headings.Where(static h => h.Level is 2)];
        return shown.Length < 2 ? "" : "<nav class=\"on-page\" aria-label=\"On this page\"><h2>On this page</h2><ul>" + string.Concat(shown.Select(static h => $"<li><a href=\"#{MarkdownHtml.Escape(h.Id)}\">{MarkdownHtml.Escape(h.Text)}</a></li>")) + "</ul></nav>";
    }

    /// <summary>A list of links beside a page; the part with the current page is open.</summary>
    public static string Contents(string label, IEnumerable<(string Title, IEnumerable<(string Href, string Text, bool Current)> Links)> groups)
    {
        var html = new StringBuilder();
        _ = html.Append(CultureInfo.InvariantCulture, $"<nav class=\"contents\" aria-label=\"{label}\"><button type=\"button\" class=\"open-contents\" aria-expanded=\"false\">All pages</button><div>");
        foreach ((string title, IEnumerable<(string Href, string Text, bool Current)> links) in groups)
        {
            (string Href, string Text, bool Current)[] all = [.. links];
            _ = html.Append(CultureInfo.InvariantCulture, $"<details{(all.Any(static l => l.Current) ? " open" : "")}><summary>{MarkdownHtml.Escape(title)}</summary><ul>");
            foreach ((string href, string text, bool current) in all)
            {
                _ = html.Append(CultureInfo.InvariantCulture, $"<li><a href=\"{MarkdownHtml.Escape(href)}\"{(current ? " aria-current=\"page\"" : "")}>{MarkdownHtml.Escape(text)}</a></li>");
            }

            _ = html.Append("</ul></details>");
        }

        return html.Append("</div></nav>").ToString();
    }
}
