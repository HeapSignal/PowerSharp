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
            foreach (string target in Links().Matches(File.ReadAllText(page)).Select(static m => WebUtility.HtmlDecode(m.Groups[1].Value)).Distinct(StringComparer.Ordinal))
            {
                if (target.Contains(':', StringComparison.Ordinal))
                {
                    continue;
                }

                string[] parts = target.Split('#', 2);
                string file = parts[0].Length == 0 ? page : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(page)!, Uri.UnescapeDataString(parts[0].Split('?')[0])));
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

    [GeneratedRegex("\\sid=\"([^\"]*)\"")]
    private static partial Regex Ids();

    [GeneratedRegex("<(?:a|img|link|script)\\b[^>]*?\\s(?:href|src)=\"([^\"]*)\"")]
    private static partial Regex Links();
}
