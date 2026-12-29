// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.DocsSite;

// powersharp-docs-site <repository> <output> [version]
// Writes <output>/v<version>/ and the same as <output>/latest/, the list of the versions, and a first page that leads to latest.
// Versions that are in the folder already stay. Exit code 1: a link leads nowhere.
if (args.Length is < 2 or > 3)
{
    Console.Error.WriteLine("usage: powersharp-docs-site <repository> <output> [version]");
    return 2;
}

string repository = Path.GetFullPath(args[0]);
string output = Path.GetFullPath(args[1]);
string version = args.Length > 2 ? args[2] : "0.1";
string folder = Path.Combine(output, "v" + version);
foreach (string old in new[] { folder, Path.Combine(output, "latest") }.Where(Directory.Exists))
{
    Directory.Delete(old, recursive: true);
}

var site = new SiteBuilder(repository, folder, version);
site.Build();
foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
{
    string copy = Path.Combine(output, "latest", Path.GetRelativePath(folder, file));
    _ = Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
    File.Copy(file, copy);
}

string[] versions = [.. Directory.EnumerateDirectories(output, "v*").Select(static d => Path.GetFileName(d)[1..]).OrderByDescending(static v => Version.TryParse(v, out Version? parsed) ? parsed : new Version())];
File.WriteAllText(Path.Combine(output, "versions.json"), JsonSerializer.Serialize(versions));
File.WriteAllText(Path.Combine(output, "index.html"), "<!DOCTYPE html><html lang=\"en\"><meta charset=\"utf-8\"><title>PowerSharp</title><meta http-equiv=\"refresh\" content=\"0; url=latest/index.html\"><p><a href=\"latest/index.html\">PowerSharp</a></p></html>\n");
File.Copy(Path.Combine(repository, "docs", "site", "404.html"), Path.Combine(output, "404.html"), overwrite: true);
File.WriteAllText(Path.Combine(output, ".nojekyll"), "");
foreach (string problem in site.Problems)
{
    Console.Error.WriteLine(problem);
}

Console.WriteLine($"{File.ReadLines(Path.Combine(folder, "pages.txt")).Count()} pages in {folder}, {site.Problems.Count} problems");
return site.Problems.Count == 0 ? 0 : 1;
