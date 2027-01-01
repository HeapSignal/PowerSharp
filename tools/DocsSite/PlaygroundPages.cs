// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using PowerSharp.DocsPlayground;

namespace PowerSharp.DocsSite;

/// <summary>An example as docs/site/playground/playground.json lists it.</summary>
/// <param name="File">The input: C# code, JSON operations or a Markdown document.</param>
/// <param name="Group">The heading that it is under.</param>
/// <param name="Guide">The guide that explains it. The guide links back.</param>
/// <param name="Picture">What is to be seen on the first slide.</param>
/// <param name="Deck">A file of the site that the input opens.</param>
/// <param name="IsRefused">The example shows an error on purpose.</param>
internal sealed record PlaygroundExample(string File, string Name, string Group, string About, string Guide, string Picture, string? Deck = null, bool IsRefused = false)
{
    /// <summary>Its place on the page.</summary>
    public string Id => MarkdownHtml.Slug(Name);

    /// <summary>What worker.js calls the input.</summary>
    public string Kind => Path.GetExtension(File) switch { ".cs" => "code", ".md" => "markdown", _ => "operations" };
}

/// <summary>
/// The playground (FR-PLT-079, ADR-0014): two pages on which a visitor changes an example and sees the slide change. Each example runs here once, with the code that runs it in the browser, so the page has its
/// slide before anything is downloaded, and an example that no longer works fails the build.
/// </summary>
internal sealed class PlaygroundPages(string repository, string output)
{
    public const string CodePage = "playground/csharp/";
    public const string OperationsPage = "playground/operations/";

    // What the page of the operations does not download.
    private static readonly string[] s_onlyForCode = ["Microsoft.CodeAnalysis.wasm", "Microsoft.CodeAnalysis.CSharp.wasm", "references.zip"];
    private static readonly JsonSerializerOptions s_options = new(JsonSerializerDefaults.Web);

    private readonly string _sources = Path.Combine(repository, "docs", "site", "playground");

    /// <summary>The examples by page.</summary>
    public IReadOnlyList<(string Page, PlaygroundExample Example)> Examples { get; } = Read(Path.Combine(repository, "docs", "site", "playground", "playground.json"));

    /// <summary>Which examples stopped working.</summary>
    public List<string> Problems { get; } = [];

    // The examples in C# that nobody wrote as operations: their batches are written from their decks.
    private readonly List<ExampleData> _twins = [];

    // The names of the files with an example of the other page.
    private readonly ILookup<string, string> _pagesOf = Read(Path.Combine(repository, "docs", "site", "playground", "playground.json")).ToLookup(static e => Path.GetFileNameWithoutExtension(e.Example.File), static e => e.Page, StringComparer.Ordinal);

    /// <summary>The links for the top of a guide, or nothing when no example belongs to it.</summary>
    public string LinksOf(string guide)
    {
        string[] links = [.. Examples.Where(e => e.Example.Guide == guide).DistinctBy(static e => e.Example.Id).Select(static e => $"<a href=\"{e.Page}#{e.Example.Id}\">{MarkdownHtml.Escape(e.Example.Name)}</a>")];
        return links.Length == 0 ? "" : $"<p class=\"try\">Try it in the playground: {string.Join(", ", links)}</p>\n";
    }

    /// <summary>Copies the program that the pages start.</summary>
    /// <returns>How much a page downloads, in megabytes: with the compiler, and without it.</returns>
    public (int Code, int Operations) CopyProgram()
    {
        string source = Path.Combine(repository, "artifacts", "docs-playground", "wwwroot");
        if (!File.Exists(Path.Combine(source, "worker.js")))
        {
            Problems.Add("artifacts/docs-playground is missing: run dotnet publish tools/DocsPlayground -c Release -o artifacts/docs-playground");
            return (0, 0);
        }

        string target = Path.Combine(output, "playground", "app");
        (string Name, long Size)[] files = [.. Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).AsParallel().Select(file =>
        {
            string copy = Path.Combine(target, Path.GetRelativePath(source, file));
            _ = Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy, overwrite: true);
            return (Path.GetFileName(file), Path.GetDirectoryName(file)!.EndsWith("licenses", StringComparison.Ordinal) ? 0 : Compressed(file));
        })];
        return (Megabytes(files), Megabytes(files.Where(static f => !s_onlyForCode.Contains(f.Name))));

        static int Megabytes(IEnumerable<(string Name, long Size)> files)
        {
            return (int)Math.Ceiling(files.Sum(static f => f.Size) / 1e6);
        }
    }

    /// <summary>
    /// Runs the examples of a page and draws the first slide of each. The files of the site that they open have to be written before. The code runs one after the other, because it saves its files in the
    /// current folder; the drawing and the comparison with the operations run side by side.
    /// </summary>
    /// <param name="only">The name of the file of one example, to run no other.</param>
    public async Task<IReadOnlyList<ExampleData>> RunAsync(string page, Compiler compiler, Func<string, LinkData> guide, string? only = null)
    {
        var drawn = new List<Task<(ExampleData Data, ExampleData? Twin, List<string> Problems)>>();
        _ = Directory.CreateDirectory(Path.Combine(output, "playground", "pictures"));
        _ = Directory.CreateDirectory(Path.Combine(output, "playground", "operations"));
        _ = Directory.CreateDirectory(Path.Combine(output, "files", "shows"));
        foreach (PlaygroundExample example in Examples.Where(e => e.Page == page && (only is null || Path.GetFileNameWithoutExtension(e.Example.File) == only)).Select(static e => e.Example))
        {
            string text = (await File.ReadAllTextAsync(Path.Combine(_sources, example.File))).ReplaceLineEndings("\n");
            Workbench bench = NewWorkbench(repository), other = NewWorkbench(repository);
            Outcome outcome = await RunAsync(example, text, example.Deck is null ? null : Path.Combine(output, example.Deck), bench, compiler);
            List<string> problems = [.. Check(example, outcome)];
            Func<PlaygroundTwin>? compare = null;
            if (page == CodePage && outcome.Slides.Count > 0 && PlaygroundTwins.IsNeeded(repository, example))
            {
                compare = PlaygroundTwins.Start(bench, other);
            }
            else if (_pagesOf[Path.GetFileNameWithoutExtension(example.File)].Distinct().Count() < 2)
            {
                problems.Add($"docs/site/playground/{example.File}: the other page has no example of this name");
            }

            LinkData link = guide(example.Guide);
            drawn.Add(Task.Run(() =>
            {
                using (bench)
                using (other)
                {
                    (ExampleData data, ExampleData? twin) = Draw(example, text, outcome, bench, compare, link, problems);
                    return (data, twin, problems);
                }
            }));
        }

        var examples = new List<ExampleData>();
        foreach ((ExampleData data, ExampleData? twin, List<string> problems) in await Task.WhenAll(drawn))
        {
            examples.Add(data);
            Problems.AddRange(problems);
            if (twin is not null)
            {
                _twins.Add(twin);
            }
        }

        return page == OperationsPage ? InOrder(examples) : examples;
    }

    // Draws an example, and writes its deck as operations when they are to be made.
    private (ExampleData Data, ExampleData? Twin) Draw(PlaygroundExample example, string text, Outcome outcome, Workbench bench, Func<PlaygroundTwin>? compare, LinkData guide, List<string> problems)
    {
        string name = $"{(example.Kind == "code" ? "csharp" : "operations")}-{example.Id}";
        string picture = $"playground/pictures/{name}.svg";
        if (outcome.Slides.Count > 0)
        {
            File.WriteAllText(Path.Combine(output, picture), bench.Draw(0));
        }

        // A page of the export and none of the site, so it is in "files", like the slide of the first page.
        string? show = outcome.IsShow ? $"files/shows/{name}.html" : null;
        if (show is not null)
        {
            using FileStream page = File.Create(Path.Combine(output, show));
            bench.Play(page);
        }

        var data = new ExampleData(example.Id, example.Name, example.About, example.Kind, text, null, picture, example.Picture, example.Group, show, guide, example.Deck, HasTwin: true);
        if (compare is null)
        {
            return (data, null);
        }

        // The batch is a file of its own, because some are long and the page has all examples.
        PlaygroundTwin twin = compare();
        string reason = twin.Problems.Count == 0 ? "" : " (" + string.Join("; ", twin.Problems) + ")";
        problems.AddRange(twin.Differences.Select(problem => $"docs/site/playground/{example.File}: as operations: {problem}{reason}"));
        string address = $"playground/operations/{example.Id}.json";
        File.WriteAllText(Path.Combine(output, address), twin.Operations);
        return (data, data with { Kind = "operations", Text = "", Source = address, About = FirstSentence(example.About) + " These operations make the same deck as the C# code.", Deck = null });
    }

    // The sentences after the first one say what to change in the code.
    private static string FirstSentence(string text)
    {
        int end = Enumerable.Range(0, text.Length - 1).FirstOrDefault(i => text[i] is '.' or '!' or '?' && text[i + 1] == ' ', text.Length - 1);
        return text[..(end + 1)];
    }

    // The examples of both pages have the same order.
    private List<ExampleData> InOrder(List<ExampleData> written)
    {
        var byId = written.Concat(_twins).ToDictionary(static e => e.Id, StringComparer.Ordinal);
        string[] order = [.. Examples.Where(static e => e.Page == CodePage).Select(static e => e.Example.Id).Where(byId.ContainsKey)];
        return [.. order.Select(id => byId[id]), .. written.Where(e => !order.Contains(e.Id))];
    }

    /// <summary>Runs examples without the rest of the site, for whoever writes them.</summary>
    /// <returns>The exit code.</returns>
    public static async Task<int> TryAsync(string repository, string output, string[] names)
    {
        var pages = new PlaygroundPages(repository, output);
        Compiler compiler = NewCompiler(repository);
        foreach (string? name in names.Length == 0 ? (string?[])[null] : names)
        {
            foreach (string page in (string[])[CodePage, OperationsPage])
            {
                foreach (ExampleData example in await pages.RunAsync(page, compiler, static guide => new LinkData(guide, guide), name))
                {
                    Console.WriteLine($"{page}#{example.Id} {example.Show}");
                }
            }
        }

        pages.Problems.ForEach(Console.Error.WriteLine);
        return pages.Problems.Count == 0 ? 0 : 1;
    }

    /// <summary>Runs an example in a folder of its own, because code saves its files in the current folder.</summary>
    public static async Task<Outcome> RunAsync(PlaygroundExample example, string text, string? deck, Workbench bench, Compiler compiler)
    {
        string before = Environment.CurrentDirectory;
        string folder = Directory.CreateTempSubdirectory("playground").FullName;
        try
        {
            Environment.CurrentDirectory = folder;
            string? given = deck is null ? null : Path.GetFileName(deck);
            if (given is not null)
            {
                File.Copy(deck!, given);
            }

            return example.Kind switch
            {
                "code" => await bench.RunCodeAsync(text, compiler),
                "markdown" => bench.Import(text),
                _ => bench.Apply(text, given),
            };
        }
        finally
        {
            Environment.CurrentDirectory = before;
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>What is wrong with the outcome of an example.</summary>
    public static IEnumerable<string> Check(PlaygroundExample example, Outcome outcome)
    {
        if (example.IsRefused)
        {
            return outcome.Problems.Count > 0 ? [] : [$"docs/site/playground/{example.File}: nothing was refused"];
        }

        string[] problems = [.. outcome.Problems.Select(p => string.Create(CultureInfo.InvariantCulture, $"docs/site/playground/{example.File}({p.Line}): {p.Code} {p.Message}"))];
        return outcome.Slides.Count > 0 ? problems : [.. problems, $"docs/site/playground/{example.File}: no slide came of it"];
    }

    /// <summary>A compiler that knows the libraries that the one in the browser knows.</summary>
    public static Compiler NewCompiler(string repository)
    {
        HashSet<string> libraries = [.. File.ReadAllLines(Path.Combine(repository, "tools", "DocsPlayground", "libraries.txt"))];
        // The types of System.Runtime are in System.Private.CoreLib when a program runs. The compiler in the browser gets reference assemblies and does not need it.
        string[] known = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        return new Compiler(known.Where(file => Path.GetFileNameWithoutExtension(file) is "System.Private.CoreLib" || libraries.Contains(Path.GetFileNameWithoutExtension(file))).Select(File.ReadAllBytes));
    }

    public static Workbench NewWorkbench(string repository)
    {
        return new Workbench([.. Directory.EnumerateFiles(Path.Combine(repository, "docs", "site", "assets", "fonts"), "*.ttf").Order(StringComparer.Ordinal).Select(static f => (ReadOnlyMemory<byte>)File.ReadAllBytes(f))]);
    }

    private static (string Page, PlaygroundExample Example)[] Read(string file)
    {
        Dictionary<string, PlaygroundExample[]> pages = JsonSerializer.Deserialize<Dictionary<string, PlaygroundExample[]>>(File.ReadAllText(file), s_options)!;
        return [.. pages["code"].Select(static e => (CodePage, e)), .. pages["operations"].Select(static e => (OperationsPage, e))];
    }

    // GitHub Pages compresses the files on their way.
    private static long Compressed(string file)
    {
        using var counted = new MemoryStream();
        using (var gzip = new GZipStream(counted, CompressionLevel.Optimal, leaveOpen: true))
        {
            using FileStream content = File.OpenRead(file);
            content.CopyTo(gzip);
        }

        return counted.Length;
    }
}
