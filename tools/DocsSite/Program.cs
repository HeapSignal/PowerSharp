// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.DocsSite;

// powersharp-docs-site <repository> <output> [version]
// Writes <output>/v<version>/ and the same as <output>/latest/, the list of the versions, and a first page that leads to latest.
// The version "next" is what the main branch has: it is written to <output>/next/ and is not the latest one, but the first page leads to it as long as there is no other.
// Versions that are in the folder already stay. Exit code 1: a link leads nowhere.
if (args.Length is < 2 or > 3)
{
    Console.Error.WriteLine("usage: powersharp-docs-site <repository> <output> [version]");
    return 2;
}

string repository = Path.GetFullPath(args[0]);
string output = Path.GetFullPath(args[1]);
string version = args.Length > 2 ? args[2] : "0.1";
const string Next = "next";
bool isNext = version == Next;
string folder = Path.Combine(output, isNext ? Next : "v" + version);
string latest = Path.Combine(output, "latest");
foreach (string old in (isNext ? [folder] : new[] { folder, latest }).Where(Directory.Exists))
{
    Directory.Delete(old, recursive: true);
}

var site = new SiteBuilder(repository, folder, version);
site.Build();
foreach (string file in isNext ? [] : Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
{
    string copy = Path.Combine(latest, Path.GetRelativePath(folder, file));
    _ = Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
    File.Copy(file, copy);
}

string[] versions = [.. Directory.EnumerateDirectories(output, "v*").Select(static d => Path.GetFileName(d)[1..]).OrderByDescending(static v => Version.TryParse(v, out Version? parsed) ? parsed : new Version())];
if (Directory.Exists(Path.Combine(output, Next)))
{
    versions = [Next, .. versions];
}

string first = Directory.Exists(latest) ? "latest" : Next;
File.WriteAllText(Path.Combine(output, "versions.json"), JsonSerializer.Serialize(versions));
File.WriteAllText(Path.Combine(output, "index.html"), $"<!DOCTYPE html><html lang=\"en\"><meta charset=\"utf-8\"><title>PowerSharp</title><meta http-equiv=\"refresh\" content=\"0; url={first}/index.html\"><p><a href=\"{first}/index.html\">PowerSharp</a></p></html>\n");
File.Copy(Path.Combine(repository, "docs", "site", "404.html"), Path.Combine(output, "404.html"), overwrite: true);
File.WriteAllText(Path.Combine(output, ".nojekyll"), "");
foreach (string problem in site.Problems)
{
    Console.Error.WriteLine(problem);
}

Console.WriteLine($"{File.ReadLines(Path.Combine(folder, "pages.txt")).Count()} pages in {folder}, {site.Problems.Count} problems");
return site.Problems.Count == 0 ? 0 : 1;
