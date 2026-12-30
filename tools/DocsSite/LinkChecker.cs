// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.RegularExpressions;

namespace PowerSharp.DocsSite;

/// <summary>Checks that every link and picture of the written site leads to a file of it, and every fragment to an element of that file (NFR-NFR-263). Links to other hosts are not opened.</summary>
internal static partial class LinkChecker
{
    public static IReadOnlyList<string> Check(string folder)
    {
        var ids = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        string[] pages = [.. Directory.EnumerateFiles(folder, "*.html", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
        foreach (string page in pages)
        {
            ids[page] = [.. Ids().Matches(File.ReadAllText(page)).Select(static m => WebUtility.HtmlDecode(m.Groups[1].Value))];
        }

        var problems = new List<string>();
        foreach (string page in pages)
        {
            // Addresses on a page begin at its <base>, and an address that ends with a slash is the index.html of that folder.
            string html = File.ReadAllText(page);
            string root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(page)!, Base().Match(html).Groups[1].Value));
            foreach (string target in Links().Matches(html).Select(static m => WebUtility.HtmlDecode(m.Groups[1].Value)).Distinct(StringComparer.Ordinal))
            {
                if (target.Contains(':', StringComparison.Ordinal))
                {
                    continue;
                }

                string[] parts = target.Split('#', 2);
                string file = parts[0].Length == 0 ? page : Path.GetFullPath(Path.Combine(root, Uri.UnescapeDataString(parts[0].Split('?')[0])));
                if (parts[0].EndsWith('/'))
                {
                    file = Path.Combine(file, "index.html");
                }

                string name = Path.GetRelativePath(folder, page).Replace('\\', '/');
                if (!File.Exists(file))
                {
                    problems.Add($"{name}: {target} does not exist");
                }
                else if (parts.Length == 2 && parts[1].Length > 0 && ids.TryGetValue(file, out HashSet<string>? known) && !known.Contains(Uri.UnescapeDataString(parts[1])))
                {
                    problems.Add($"{name}: {target} has no such place");
                }
            }
        }

        return problems;
    }

    [GeneratedRegex("<base href=\"([^\"]*)\">")]
    private static partial Regex Base();

    [GeneratedRegex("\\sid=\"([^\"]*)\"")]
    private static partial Regex Ids();

    [GeneratedRegex("<(?:a|img|link|script)\\b[^>]*?\\s(?:href|src)=\"([^\"]*)\"")]
    private static partial Regex Links();
}
