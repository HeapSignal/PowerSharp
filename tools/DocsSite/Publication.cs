// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.DocsSite;

/// <summary>Puts the pages that the Angular app of apps/docs has written beside the content, and the versions beside each other.</summary>
internal static class Publication
{
    public const string Next = "next";

    /// <summary>Where the site is. The addresses of the schemas begin with it.</summary>
    public const string Address = "https://heapsignal.github.io/PowerSharp/";

    public static string Folder(string output, string version)
    {
        return Path.Combine(output, version == Next ? Next : "v" + version);
    }

    /// <summary>Finishes one version of the site.</summary>
    /// <param name="app">The output of the Angular build: the folder "browser" with the pages, and the licenses of what is in the scripts.</param>
    /// <returns>What is wrong with the pages.</returns>
    public static IReadOnlyList<string> Finish(string repository, string app, string output, string version)
    {
        string folder = Folder(output, version);
        string pages = Path.Combine(app, "browser");
        // There are thousands of small files, and a virus scanner looks at each. One after the other takes minutes on Windows.
        _ = Parallel.ForEach(Directory.EnumerateFiles(pages, "*", SearchOption.AllDirectories), file =>
        {
            string path = Path.GetRelativePath(pages, file).Replace('\\', '/');
            if (path == "index.csr.html")
            {
                // An empty page for addresses that were not written. GitHub Pages shows 404.html for them.
                return;
            }

            string target = Path.Combine(folder, path);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (path.EndsWith("index.html", StringComparison.Ordinal))
            {
                File.WriteAllText(target, Relative(File.ReadAllText(file), path));
            }
            else
            {
                File.Copy(file, target, overwrite: true);
            }
        });

        File.WriteAllText(Path.Combine(folder, "licenses.txt"), Licenses(repository, File.ReadAllText(Path.Combine(app, "3rdpartylicenses.txt"))));
        string[] listed = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(folder, "content", "pages.json")))!;
        List<string> problems = [.. listed.Where(page => !File.Exists(Path.Combine(folder, page, "index.html"))).Select(static page => $"{page}: the page was not written")];
        problems.AddRange(LinkChecker.Check(folder));
        problems.AddRange(AccessibilityChecker.Check(folder));
        problems.AddRange(PublishSchemas(repository, output));
        Arrange(repository, output, version);
        return problems;
    }

    /// <summary>Writes each schema to the address in its <c>$id</c>, which has the version of the schema and so lies beside the versions of the site.</summary>
    /// <remarks>The files directly in the folder schemas are about this repository itself and are not published.</remarks>
    /// <returns>The schemas whose address is not on this site, or is the one of another schema.</returns>
    public static IReadOnlyList<string> PublishSchemas(string repository, string output)
    {
        string schemas = Path.Combine(repository, "schemas");
        var problems = new List<string>();
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateDirectories(schemas).SelectMany(static folder => Directory.EnumerateFiles(folder, "*.schema.json", SearchOption.AllDirectories)).Order(StringComparer.Ordinal))
        {
            string name = Path.GetRelativePath(repository, file).Replace('\\', '/');
            string text = File.ReadAllText(file);
            string? id = (string?)JsonNode.Parse(text)?["$id"];
            if (id?.StartsWith(Address + "schemas/", StringComparison.Ordinal) != true || id.Split('/').Contains(".."))
            {
                problems.Add($"{name}: its $id is not on the site: {id}");
                continue;
            }

            if (!written.Add(id))
            {
                problems.Add($"{name}: another schema has the address {id}");
                continue;
            }

            string target = Path.Combine(output, id[Address.Length..]);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, text);
        }

        return problems;
    }

    /// <summary>Writes one text with the licenses of everything that a visitor gets: PowerSharp and what is in it, the fonts, and the packages in the scripts. The file is linked on every page.</summary>
    /// <param name="scripts">The licenses that the Angular build collected.</param>
    public static string Licenses(string repository, string scripts)
    {
        string fonts = Path.Combine(repository, "docs", "site", "assets", "fonts");
        IEnumerable<(string Title, string Text)> parts =
        [
            ("PowerSharp", File.ReadAllText(Path.Combine(repository, "LICENSE"))),
            .. Directory.EnumerateFiles(fonts, "*-OFL.txt").Order(StringComparer.Ordinal).Select(static file => ("The font " + Path.GetFileName(file)[..^"-OFL.txt".Length], File.ReadAllText(file))),
            ("The packages in the scripts of the pages", scripts),
            ("What PowerSharp contains of others", File.ReadAllText(Path.Combine(repository, "THIRD-PARTY-NOTICES.md"))),
        ];
        string rule = new('=', 80);
        return "The licenses of what is on this site. Those of .NET and of the C# compiler, which the playground loads, are also in playground/app/licenses.\n\n"
            + string.Join('\n', parts.Select(part => $"{rule}\n{part.Title}\n{rule}\n\n{part.Text.ReplaceLineEndings("\n").Trim()}\n"));
    }

    /// <summary>Makes the base of a page relative. The site then works in every folder, so a version can be moved or copied without building it again. The script beside the base makes it absolute at once, because the address of the page changes while the app runs.</summary>
    public static string Relative(string html, string path)
    {
        int depth = path.Count(static c => c == '/');
        return html.Replace("<base href=\"/\">", $"<base href=\"{(depth == 0 ? "./" : string.Concat(Enumerable.Repeat("../", depth)))}\">", StringComparison.Ordinal);
    }

    // The newest release is also in "latest", where the first page leads. The version of the main branch is not the latest one, but the first page leads to it as long as there is no other.
    private static void Arrange(string repository, string output, string version)
    {
        string latest = Path.Combine(output, "latest");
        if (version != Next)
        {
            if (Directory.Exists(latest))
            {
                Directory.Delete(latest, recursive: true);
            }

            string folder = Folder(output, version);
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                string copy = Path.Combine(latest, Path.GetRelativePath(folder, file));
                _ = Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
        }

        string[] versions = [.. Directory.EnumerateDirectories(output, "v*").Select(static d => Path.GetFileName(d)[1..]).OrderByDescending(static v => int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out int major) ? major : -1)];
        if (Directory.Exists(Path.Combine(output, Next)))
        {
            versions = [Next, .. versions];
        }

        string first = Directory.Exists(latest) ? "latest" : Next;
        File.WriteAllText(Path.Combine(output, "versions.json"), JsonSerializer.Serialize(versions));
        File.WriteAllText(Path.Combine(output, "index.html"), $"<!DOCTYPE html><html lang=\"en\"><meta charset=\"utf-8\"><title>PowerSharp</title><meta http-equiv=\"refresh\" content=\"0; url={first}/\"><p><a href=\"{first}/\">PowerSharp</a></p></html>\n");
        File.Copy(Path.Combine(repository, "docs", "site", "404.html"), Path.Combine(output, "404.html"), overwrite: true);
        File.WriteAllText(Path.Combine(output, ".nojekyll"), "");
    }
}
