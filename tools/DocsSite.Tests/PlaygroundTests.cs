// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.DocsPlayground;

namespace PowerSharp.DocsSite.Tests;

/// <summary>The playground (T35.16.08). The examples save their files in the current folder, which belongs to the whole process, so nothing runs beside them.</summary>
[TestClass]
[DoNotParallelize]
[TestCategory("FR-PLT-079")]
public sealed class PlaygroundTests
{
    private static readonly PlaygroundExample s_code = new("test.cs", "Test", "", "", "", "");

    [TestMethod]
    public void EveryExample_IsListed_WithAGuideOfTheSite()
    {
        string folder = Path.Combine(Repository.Root, "docs", "site", "playground");
        var pages = new PlaygroundPages(Repository.Root, "");
        string[] listed = [.. pages.Examples.Select(static e => e.Example.File).Order(StringComparer.Ordinal)];
        string[] there = [.. new[] { "csharp", "operations" }.SelectMany(part => Directory.EnumerateFiles(Path.Combine(folder, part)).Select(file => part + "/" + Path.GetFileName(file))).Order(StringComparer.Ordinal)];

        CollectionAssert.AreEqual(there, listed);
        string[] guides = [.. SiteConfig.Load(Path.Combine(Repository.Root, "docs", "site", "site.json")).Sections.SelectMany(static s => s.Pages)];
        CollectionAssert.IsSubsetOf(pages.Examples.Select(static e => e.Example.Guide).Distinct().ToArray(), guides);
        CollectionAssert.AllItemsAreUnique(pages.Examples.Select(static e => e.Page + e.Example.Id).ToArray());
    }

    [TestMethod]
    public async Task CodeWithAnError_IsNotRun_AndTheLineIsNamed()
    {
        Outcome outcome = await RunAsync(s_code, "Console.WriteLine(\"no\");\nint x = \"text\";\n");

        Problem problem = Assert.ContainsSingle(outcome.Problems);
        Assert.AreEqual(("error", "CS0029", 2), (problem.Severity, problem.Code, problem.Line));
        Assert.AreEqual("", outcome.Output);
        Assert.IsNull(outcome.Deck);
    }

    [TestMethod]
    public async Task CodeThatThrows_IsAProblem_AndWhatItWroteBeforeStays()
    {
        Outcome outcome = await RunAsync(s_code, "Console.Write(\"before\");\nthrow new InvalidOperationException(\"stop here\");\n");

        Assert.AreEqual(new Problem("error", "InvalidOperationException", "stop here", 2), Assert.ContainsSingle(outcome.Problems));
        Assert.AreEqual("before", outcome.Output);
    }

    [TestMethod]
    public async Task AsynchronousCode_IsAwaited_AndLongOutputIsCut()
    {
        Outcome outcome = await RunAsync(s_code, "await Task.Yield();\nfor (int i = 0; i < 100_000; i++) { Console.WriteLine(i); }\n");

        Assert.IsEmpty(outcome.Problems);
        Assert.StartsWith("0", outcome.Output);
        Assert.EndsWith("…", outcome.Output);
        Assert.IsLessThan(21_000, outcome.Output.Length);
    }

    [TestMethod]
    public async Task ARefusedBatch_NamesTheOperation()
    {
        var example = new PlaygroundExample("test.json", "Test", "", "", "", "", IsRefused: true);
        Outcome outcome = await RunAsync(example, """{ "ops": [{ "op": "addSlide", "layout": { "type": "blank" } }, { "op": "setBackground", "target": "slide:999", "fill": "#FF0000" }] }""");

        Assert.AreEqual(2, Assert.ContainsSingle(outcome.Problems).Operation);
        Assert.IsEmpty(outcome.Slides);
        Assert.IsEmpty(PlaygroundPages.Check(example, outcome));
        Assert.IsNotEmpty(PlaygroundPages.Check(example with { IsRefused = false }, outcome));
    }

    private static async Task<Outcome> RunAsync(PlaygroundExample example, string text)
    {
        using Workbench bench = PlaygroundPages.NewWorkbench(Repository.Root);
        return await PlaygroundPages.RunAsync(example, text, null, bench, PlaygroundPages.NewCompiler(Repository.Root));
    }
}
