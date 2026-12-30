// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.DocsSite;

/// <summary>
/// Checks every written page for what its markup can show of WCAG 2.2 (NFR-NFR-216): language, title, the order of the headings, alternative texts, names of links and controls, headers of tables, boxes that
/// scroll without the keyboard, and identifiers that are not unique. The rest of the audit is in docs/accessibility/site-audit.md.
/// </summary>
internal static partial class AccessibilityChecker
{
    private static readonly HashSet<string> s_empty = new(StringComparer.Ordinal) { "meta", "link", "img", "br", "hr", "input", "path", "rect", "circle" };

    public static IReadOnlyList<string> Check(string folder)
    {
        var problems = new List<string>();
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);

        // The folder "files" has the slide of the first page as a file of the export, which has checks of its own (T35.13.02).
        foreach (string page in Directory.EnumerateFiles(folder, "*.html", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string name = Path.GetRelativePath(folder, page).Replace('\\', '/');
            if (!name.StartsWith("files/", StringComparison.Ordinal))
            {
                string html = File.ReadAllText(page);
                problems.AddRange(CheckPage(html).Select(problem => $"{name}: {problem}"));
                string title = Title().Match(html).Groups[1].Value;
                if (!titles.TryAdd(title, name))
                {
                    problems.Add($"{name}: 2.4.2 the page has the title of {titles[title]}: {WebUtility.HtmlDecode(title)}");
                }
            }
        }

        return problems;
    }

    /// <summary>Checks one page.</summary>
    /// <returns>The success criterion and what is wrong, for each fault.</returns>
    public static IReadOnlyList<string> CheckPage(string html)
    {
        var problems = new List<string>();
        var open = new Stack<Element>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        int before = 0;
        int mains = 0;
        int at = 0;
        bool hasTitle = false;
        html = Unread().Replace(html, "");
        foreach (Match tag in Tags().Matches(html))
        {
            AddText(open, WebUtility.HtmlDecode(html[at..tag.Index]));
            at = tag.Index + tag.Length;
            string name = tag.Groups["name"].Value;
            if (tag.Groups["end"].Length > 0)
            {
                if (s_empty.Contains(name))
                {
                    continue;
                }

                while (open.TryPop(out Element? element))
                {
                    string text = (element["aria-label"] ?? element.Text.ToString()).Trim();
                    Leave(element, text);
                    if (element.Name == name)
                    {
                        break;
                    }
                }

                continue;
            }

            var entered = new Element(name, tag.Groups["attributes"].Value);
            Enter(entered);
            if (!s_empty.Contains(name) && !tag.Value.EndsWith("/>", StringComparison.Ordinal))
            {
                open.Push(entered);
            }
        }

        Expect(hasTitle, "2.4.2 the page has no title");
        Expect(before > 0, "1.3.1 the page has no heading");
        Expect(mains == 1, "1.3.1 the page has not exactly one main part");
        return problems;

        void Expect(bool holds, string problem)
        {
            if (!holds)
            {
                problems.Add(problem);
            }
        }

        void Enter(Element element)
        {
            if (element["id"] is { } id)
            {
                Expect(ids.Add(id), $"4.1.2 the identifier {id} is there twice");
            }

            Expect(element["tabindex"] is null or "0" or "-1", $"2.4.3 {element.Name} changes the order of the focus");
            switch (element.Name)
            {
                case "html":
                    Expect(element["lang"] is { Length: > 0 }, "3.1.1 the page has no language");
                    break;
                case "main":
                    mains++;
                    break;
                case "img":
                    Expect(element["alt"] is { Length: > 0 }, $"1.1.1 the picture {element["src"]} has no alternative text");
                    AddText(open, element["alt"] ?? "");
                    break;
                case "input":
                    Expect(element["aria-label"] is { Length: > 0 }, "4.1.2 a field has no name");
                    break;
                case "table":
                    Expect(open.TryPeek(out Element? box) && box["tabindex"] == "0" && box["aria-label"] is { Length: > 0 }, "2.1.1 a table is not in a box that the keyboard can scroll");
                    break;
            }
        }

        void Leave(Element element, string text)
        {
            if (element.Name is ['h', >= '1' and <= '6'])
            {
                int level = element.Name[1] - '0';
                Expect(text.Length > 0, $"2.4.6 a heading of level {level} is empty");
                Expect(before == 0 ? level == 1 : level != 1 && level <= before + 1, before == 0 ? $"1.3.1 the first heading, {text}, has level {level}" : $"1.3.1 the heading {text} of level {level} comes after one of level {before}");
                before = level;
            }

            hasTitle |= element.Name == "title" && text.Length > 0;
            Expect(text.Length > 0 || !(element.Name is "button" or "select" or "summary" || (element.Name == "a" && element["href"] is not null)), $"4.1.2 {element.Name} has no name");
            Expect(text.Length > 0 || element.Name != "th", "1.3.1 a header of a table is empty");
            Expect(element.Name != "th" || element["scope"] is not null, $"1.3.1 the header {text} does not say of what");
            AddText(open, text);
        }
    }

    // The words of an element go to the one around it when it ends. Symbols that are hidden from a screen reader have none.
    private static void AddText(Stack<Element> open, string text)
    {
        if (text.Length > 0 && open.TryPeek(out Element? element) && element["aria-hidden"] != "true")
        {
            _ = element.Text.Append(text);
        }
    }

    private sealed class Element(string name, string attributes)
    {
        public string Name { get; } = name;

        public StringBuilder Text { get; } = new();

        public string? this[string attribute] => Attributes().Matches(attributes).FirstOrDefault(match => match.Groups[1].Value == attribute) is { } found ? WebUtility.HtmlDecode(found.Groups[2].Value) : null;
    }

    [GeneratedRegex("<!--.*?-->|<script\\b.*?</script>|<style\\b.*?</style>", RegexOptions.Singleline)]
    private static partial Regex Unread();

    [GeneratedRegex("<title>(.*?)</title>", RegexOptions.Singleline)]
    private static partial Regex Title();

    [GeneratedRegex("<(?<end>/?)(?<name>[a-z][a-z0-9]*)(?<attributes>(?:[^>\"]|\"[^\"]*\")*)>")]
    private static partial Regex Tags();

    [GeneratedRegex("([a-z-]+)=\"([^\"]*)\"")]
    private static partial Regex Attributes();
}
