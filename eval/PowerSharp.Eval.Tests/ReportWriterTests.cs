// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Eval.Tests;

/// <summary>The report that compares a release with the release before (T39.19.04). The numbers here are made up for the tests; those of releases are in eval/results.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AIS-004")]
[Requirement("TR-AIS-008")]
public sealed class ReportWriterTests
{
    private static readonly EvalTaskResult s_deck = new("deck", "hosted/one", false, null, new EvalMetrics(1, 1, 0, null, 0.9, 1));
    private static readonly EvalTaskResult s_translation = new("translation", "hosted/one", false, null, new EvalMetrics(1, 1, 0.5, 0.75, 0.8, 1));

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void TwoReleases_AreCompared_MetricByMetricAndTaskByTask()
    {
        EvalReport before = new("hosted", false, new EvalMetrics(0.95, 0.8, 0.1, 0.75, 0.85, 1), [], [s_deck, s_translation]);
        EvalReport now = new(
            "hosted", false, new EvalMetrics(0.95, 0.9, 0.2, 0.7, 0.9, null), ["overflowRate is 0.2, the threshold is 0.1."],
            [s_deck, s_translation with { Error = "no answer fits", Metrics = s_translation.Metrics with { RunIdIntegrity = 0.7 } }]);

        string page = ReportWriter.Write([new EvalRelease("1.0.0", [before]), new EvalRelease("1.1.0", [now])]);

        const string Expected = """
            ## Release 1.1.0, compared with 1.0.0

            ### Profile hosted

            Models: hosted/one. Tasks: 2.

            | Metric | 1.0.0 | 1.1.0 | Change |
            |---|---|---|---|
            | `schemaValidity`: Answers that follow their schema | 95 % | 95 % | same |
            | `lintCleanRate`: Presentations without a warning or an error | 80 % | 90 % | +10 points, better |
            | `overflowRate`: Presentations with text that does not fit (less is better) | 10 % | 20 % | +10 points, worse |
            | `runIdIntegrity`: Translated segments with their formatting marks | 75 % | 70 % | -5 points, worse |
            | `rubricScore`: Points of the rubrics | 85 % | 90 % | +5 points, better |
            | `completed`: Tasks with a complete result | 100 % | not counted | not comparable |

            Thresholds that are missed:

            - overflowRate is 0.2, the threshold is 0.1.

            Tasks with other numbers than before:

            - translation with hosted/one: runIdIntegrity 75 % to 70 %, gives no result any more

            """;
        Assert.AreEqual(Expected.ReplaceLineEndings("\n"), page[page.IndexOf("## Release", StringComparison.Ordinal)..]);
        Assert.StartsWith("# Quality of the AI features\n", page);
    }

    [TestMethod]
    public void OtherRecordings_AreSaid_AndScriptedAnswersAreNotComparedWithThoseOfAModel()
    {
        EvalReport model = new("hosted", false, new EvalMetrics(1, 1, 0, null, 0.9, 1), [], [s_deck]);
        EvalReport newer = model with { Tasks = [s_deck with { Model = "hosted/two" }] };
        EvalReport scripted = model with { IsScripted = true };
        EvalReport local = model with { Profile = "local-small" };

        string recordings = ReportWriter.Write([new EvalRelease("1.0.0", [model, local]), new EvalRelease("1.1.0", [newer])]);
        string first = ReportWriter.Write([new EvalRelease("1.0.0", [scripted]), new EvalRelease("1.1.0", [model, local])]);

        Assert.Contains("The recordings are not the same in both releases", recordings);
        Assert.Contains("- deck with hosted/two: new\n- deck with hosted/one: left out\n", recordings);
        Assert.Contains("It was measured for 1.0.0 and is not measured any more.", recordings);
        Assert.Contains("The numbers of 1.0.0 are not compared", first);
        Assert.Contains("This profile was not measured for 1.0.0.", first);
        Assert.DoesNotContain("| Change |", first);
        Assert.Contains("say nothing about a model", ReportWriter.Write([new EvalRelease("1.0.0", [scripted])]));
        Assert.Contains("first release that was measured", ReportWriter.Write([new EvalRelease("1.0.0", [scripted])]));
    }

    [TestMethod]
    public void Releases_AreInTheOrderOfTheirVersions()
    {
        using TestTempDirectory folder = new();
        string[] versions = ["0.9.0", "0.10.0-preview.2", "0.10.0-preview.10", "0.10.0-rc.1", "0.10.0", "1.0.0"];
        foreach (string version in versions.Reverse())
        {
            File.WriteAllText(Path.Combine(folder.Path, version + ".json"), new EvalRelease(version, []).ToJson());
        }

        CollectionAssert.AreEqual(versions, EvalRelease.LoadAll(folder.Path).Select(static release => release.Version).ToArray());
        Assert.IsEmpty(EvalRelease.LoadAll(Path.Combine(folder.Path, "none")));
        File.WriteAllText(Path.Combine(folder.Path, "2.0.0.json"), new EvalRelease("1.0.0", []).ToJson());
        Assert.ThrowsExactly<JsonException>(() => EvalRelease.LoadAll(folder.Path));
    }

    // From the recordings to the page, with the files of the repository in another folder. The recordings are scripted, and the page says so.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public async Task Measure_WritesTheResultsAndThePage_AndTheSecondReleaseIsCompared()
    {
        using TestTempDirectory folder = new();
        string source = Path.GetDirectoryName(RepositoryFiles.Path("eval/README.md"))!;
        foreach (string part in new[] { "datasets", "recordings", "profiles" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(source, part), "*.json", SearchOption.AllDirectories))
            {
                string copy = Path.Combine(folder.Path, "eval", Path.GetRelativePath(source, file));
                _ = Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
        }

        using StringWriter output = new();
        Assert.AreEqual(0, await EvalCli.RunAsync(["measure", "0.1.0", "--root", folder.Path], output, output, TestContext.CancellationToken), output.ToString());
        string results = File.ReadAllText(Path.Combine(folder.Path, "eval", "results", "0.1.0.json"));
        Assert.AreEqual(0, await EvalCli.RunAsync(["measure", "0.2.0", "--root", folder.Path], output, output, TestContext.CancellationToken), output.ToString());

        string page = File.ReadAllText(Path.Combine(folder.Path, "docs", "ai", "quality.md"));
        Assert.AreEqual(results.Replace("0.1.0", "0.2.0", StringComparison.Ordinal), File.ReadAllText(Path.Combine(folder.Path, "eval", "results", "0.2.0.json")), "the same recordings give the same numbers");
        Assert.Contains("## Release 0.2.0, compared with 0.1.0", page);
        Assert.Contains("### Profile hosted", page);
        Assert.Contains("### Profile local-small", page);
        Assert.Contains("No task has other numbers than before.", page);
        Assert.Contains("say nothing about a model", page);
        Assert.AreEqual(2, await EvalCli.RunAsync(["measure", "../x"], output, output, TestContext.CancellationToken));
        Assert.AreEqual(2, await EvalCli.RunAsync(["measure"], output, output, TestContext.CancellationToken));
        Assert.AreEqual(2, await EvalCli.RunAsync(["measure", "0.3.0", "--root", Path.Combine(folder.Path, "none")], output, output, TestContext.CancellationToken));
    }

    [TestMethod]
    public void ThePageOfTheRepository_IsTheOneOfItsResults()
    {
        string page = RepositoryFiles.Path("docs/ai/quality.md");
        string results = Path.Combine(Path.GetDirectoryName(RepositoryFiles.Path("eval/README.md"))!, "results");

        Assert.AreEqual(ReportWriter.Write(EvalRelease.LoadAll(results)), File.ReadAllText(page).ReplaceLineEndings("\n"), "write it again: dotnet run --project eval/PowerSharp.Eval -c Release -- page");
    }
}
