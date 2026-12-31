// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.DocsSite;

// powersharp-docs-site content <repository> <output> [version]
//   Writes what is on the site into <output>/v<version>/, or <output>/next/ for the version "next", which is what the main branch has.
// powersharp-docs-site finish <repository> <output> [version]
//   After `npm run build` in apps/docs: puts the pages of the app beside their content, checks them, and writes the list of the versions and the first page.
// powersharp-docs-site examples <repository> <output> [name ...]
//   Only runs the examples of the playground, or those whose files have these names, and writes their pictures and shows. The decks that they open have to be in <output> already.
// powersharp-docs-site twins <repository> <output> [name ...]
//   Writes the C# examples of the playground, or those whose files have these names, as JSON operations into <output>/twins/, and says for each whether the operations make the same slides and the same show.
// Versions that are in the folder already stay. Exit code 1: a link leads nowhere, or a page breaks a rule of accessibility.
if (args is ["examples", string root, string examples, .. string[] names])
{
    return await PlaygroundPages.TryAsync(Path.GetFullPath(root), Path.GetFullPath(examples), names);
}

if (args is ["twins", string home, string twins, .. string[] chosen])
{
    return await PlaygroundTwins.TryAsync(Path.GetFullPath(home), Path.GetFullPath(twins), chosen);
}

if (args.Length is < 3 or > 4 || args[0] is not ("content" or "finish"))
{
    Console.Error.WriteLine("usage: powersharp-docs-site content|finish <repository> <output> [version], or examples|twins <repository> <output> [name ...]");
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
