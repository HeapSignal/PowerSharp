// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.DocsSite;

// powersharp-docs-site content <repository> <output> [version]
//   Writes what is on the site into <output>/v<version>/, or <output>/next/ for the version "next", which is what the main branch has.
// powersharp-docs-site finish <repository> <output> [version]
//   After `npm run build` in apps/docs: puts the pages of the app beside their content, checks them, and writes the list of the versions and the first page.
// Versions that are in the folder already stay. Exit code 1: a link leads nowhere, or a page breaks a rule of accessibility.
if (args.Length is < 3 or > 4 || args[0] is not ("content" or "finish"))
{
    Console.Error.WriteLine("usage: powersharp-docs-site content|finish <repository> <output> [version]");
    return 2;
}

string repository = Path.GetFullPath(args[1]);
string output = Path.GetFullPath(args[2]);
string version = args.Length > 3 ? args[3] : Publication.Next;
string folder = Publication.Folder(output, version);
IReadOnlyList<string> problems;
if (args[0] == "content")
{
    if (Directory.Exists(folder))
    {
        Directory.Delete(folder, recursive: true);
    }

    var site = new SiteBuilder(repository, folder, version);
    site.Build();
    problems = site.Problems;
}
else
{
    problems = Publication.Finish(repository, Path.Combine(repository, "apps", "docs", "dist"), output, version);
}

foreach (string problem in problems)
{
    Console.Error.WriteLine(problem);
}

int pages = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(folder, "content", "pages.json")))!.Length;
Console.WriteLine($"{args[0]}: {pages} pages in {folder}, {problems.Count} problems");
return problems.Count == 0 ? 0 : 1;
