// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Eng.Build;
using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T39.17.05 and T39.18.03: the conformance suite of the MCP server and the red-team suite run on every pull request and every night. The test step runs the
/// whole solution, one part in each leg of its matrix, so this holds as long as the projects are in it, every part has a leg (and every project a part,
/// <c>TestPartsTests</c>), no filter keeps a pull request out, and the step can fail the job.
/// </summary>
[TestClass]
public sealed class SuiteWiringTests
{
    private const string Test = "bash eng/ci/annotate.sh dotnet run tools/Build/Build.cs -- test --ci --rid \"$RID\" --part ";

    [TestMethod]
    [DataRow("PowerSharp.Mcp.Conformance")]
    [DataRow("PowerSharp.Ai.RedTeam")]
    public void Suite_IsInTheSolution_AndIsATestProject(string project)
    {
        string path = "tests/" + project + "/" + project + ".csproj";
        var solution = XDocument.Load(RepoPaths.Combine("PowerSharp.slnx"));
        Assert.ContainsSingle(solution.Descendants("Project").Where(item => (string?)item.Attribute("Path") == path));
        var file = XDocument.Load(RepoPaths.Combine("tests", project, project + ".csproj"));
        Assert.AreEqual("MSTest.Sdk", (string?)file.Root!.Attribute("Sdk"));
        Assert.IsEmpty(file.Descendants("IsTestApplication"));
    }

    [TestMethod]
    public void PullRequests_RunTheWholeSolution_WhateverTheyTouch()
    {
        string workflow = Read("ci.yml");
        string triggers = Section(workflow, "on:");
        Assert.Contains("  pull_request:", triggers);
        Assert.DoesNotMatchRegex(new Regex("^ +(paths|paths-ignore):", RegexOptions.Multiline, TimeSpan.FromSeconds(1)), triggers);
        AssertRuns(workflow);
        string matrix = MatrixOf(workflow, TestStep(workflow));
        (string[] rids, MatrixLeg[] legs) = MatrixFor(matrix, isCode: true);
        CollectionAssert.AreEqual((string[])["win-x64", "linux-x64", "linux-arm64"], rids);
        CollectionAssert.AreEquivalent(rids, legs.Where(static leg => leg.Part is null).Select(static leg => leg.Rid).ToArray());

        // The arm64 Macs are few: they run every part too, several on one runner.
        string[] macs = [.. legs.Where(static leg => leg.Part is not null).Select(static leg => leg.Part!)];
        Assert.IsTrue(Array.TrueForAll(legs, static leg => leg.Part is null || (leg.Rid == "osx-arm64" && leg.Os == "macos-latest")));
        Assert.HasCount(2, macs);
        CollectionAssert.AreEquivalent(BuildPlan.TestParts.ToArray(), macs.SelectMany(static parts => parts.Split('+')).ToArray());
        Assert.IsFalse(Array.Exists(macs, static parts => parts.Contains("conformance", StringComparison.Ordinal) && parts.Contains("export", StringComparison.Ordinal)), "Tests of both write to the file of POWERSHARP_DETERMINISM_HASHES.");
        Assert.IsEmpty(WorkflowLint.CheckText(".github/workflows/ci.yml", workflow).Select(static finding => finding.ToString()).ToArray());
    }

    /// <summary>A change that has no code still has every test on linux-x64, and what it leaves out is what depends on the job that decides. <c>ChangedScopeTests</c> holds the decision.</summary>
    [TestMethod]
    public void ChangesWithoutCode_LeaveOutOtherSystemsOnly()
    {
        string workflow = Read("ci.yml");

        (string[] rids, MatrixLeg[] legs) = MatrixFor(MatrixOf(workflow, TestStep(workflow)), isCode: false);
        CollectionAssert.AreEqual((string[])["linux-x64"], rids);
        Assert.AreEqual(new MatrixLeg("linux-x64", "ubuntu-latest", null), Assert.ContainsSingle(legs));

        var jobs = new Regex(@"(?ms)^  ([a-z-]+):\n(.*?)(?=^  \S|\z)", RegexOptions.None, TimeSpan.FromSeconds(5)).Matches(workflow[workflow.IndexOf("\njobs:\n", StringComparison.Ordinal)..])
            .ToDictionary(static match => match.Groups[1].Value, static match => match.Groups[2].Value);
        CollectionAssert.AreEquivalent((string[])["test", "aot-smoke", "determinism"], jobs.Where(static job => job.Value.Contains("needs.changes.outputs", StringComparison.Ordinal)).Select(static job => job.Key).ToArray());

        // A comparison that lacks a RID runs and fails: no result of the job `test` keeps it from running.
        Assert.Contains("\n    if: ${{ !cancelled() && needs.changes.outputs.code == 'true' }}\n", jobs["determinism"]);

        // The aggregate check needs every job, so it is red when the decision fails.
        string[] needed = [.. new Regex(@"^      - ([a-z-]+)$", RegexOptions.Multiline, TimeSpan.FromSeconds(1)).Matches(jobs["ci-success"][..jobs["ci-success"].IndexOf("    runs-on:", StringComparison.Ordinal)]).Select(static match => match.Groups[1].Value)];
        CollectionAssert.AreEquivalent(jobs.Keys.Where(static name => name != "ci-success").ToArray(), needed);
        Assert.Contains("if: contains(needs.*.result, 'failure') || contains(needs.*.result, 'cancelled')", jobs["ci-success"]);
    }

    /// <summary>One runner builds the solution and does everything that needs all of it; a failed step does not hide the later ones.</summary>
    [TestMethod]
    public void TheBuild_IsUsedForTheLayeringTestsAndThePackages()
    {
        string workflow = Read("ci.yml");

        foreach (string command in (string[])["build", "layering", "package"])
        {
            Assert.AreEqual(2, workflow.Split("dotnet run tools/Build/Build.cs -- " + command + " --ci\n").Length, command);
        }

        string build = workflow[workflow.IndexOf("\n  build:\n", StringComparison.Ordinal)..workflow.IndexOf("\n  test:\n", StringComparison.Ordinal)];
        string[] steps = [.. build.Split("\n      - name: ").Skip(1)];
        foreach (string name in (string[])["Run the samples and check their output", "Layering tests", "Pack, compare, verify and install the tools"])
        {
            Assert.Contains("\n        if: ${{ !cancelled() && steps.build.outcome == 'success' }}\n", Assert.ContainsSingle(steps.Where(step => step.StartsWith(name + "\n", StringComparison.Ordinal))));
        }
    }

    [TestMethod]
    public void AotSmoke_PublishesEveryPartOnEveryRid()
    {
        string workflow = Read("ci.yml");
        string matrix = MatrixOf(workflow, workflow.Split("\n      - ").First(static step => step.StartsWith("name: Publish and run the AOT smoke app\n", StringComparison.Ordinal)));
        Assert.Contains("\n        rid: [win-x64, linux-x64, linux-arm64]\n        part: [library, servers, pdf-size]\n", matrix);
        Assert.AreEqual("library+servers+pdf-size", Assert.ContainsSingle(PartsOfMacs(matrix)));

        // A condition on a part that does not exist would skip its step without a word.
        string[] named = [.. new Regex(@"(?:matrix\.part [!=]= |contains\(matrix\.part, )'([^']*)'", RegexOptions.None, TimeSpan.FromSeconds(1)).Matches(workflow).Select(static match => match.Groups[1].Value).Distinct()];
        CollectionAssert.IsSubsetOf(named, (string[])[.. BuildPlan.TestParts, "library", "servers", "pdf-size"]);
        CollectionAssert.IsSubsetOf((string[])["conformance", "rendering", "library", "servers", "pdf-size"], named);
    }

    [TestMethod]
    public void Nights_RunTheWholeSolution()
    {
        string workflow = Read("nightly.yml");
        Assert.Contains("  schedule:", Section(workflow, "on:"));
        AssertRuns(workflow);

        // The legs of Alpine have a job of their own with the same parts, and a condition on a part that does not exist would skip its step without a word.
        string parts = "        part: [" + string.Join(", ", BuildPlan.TestParts) + "]";
        Assert.HasCount(2, workflow.Split('\n').Where(line => line == parts).ToArray());
        string[] named = [.. new Regex(@"matrix\.part [!=]= '([^']*)'", RegexOptions.None, TimeSpan.FromSeconds(1)).Matches(workflow).Select(static match => match.Groups[1].Value).Distinct()];
        CollectionAssert.IsSubsetOf(named, BuildPlan.TestParts.ToArray());
    }

    // The step is there, has no condition and does not hide a failure.
    private static void AssertRuns(string workflow)
    {
        string step = TestStep(workflow);
        Assert.StartsWith("name: Test\n", step);
        Assert.DoesNotContain("\n        if:", step);
        Assert.DoesNotContain("continue-on-error", step);
        Assert.DoesNotContain("--filter", step);
        Assert.Contains("PART: ${{ matrix.part }}", step);
        Assert.IsTrue(step.Contains("run: " + Test + "\"$PART\"", StringComparison.Ordinal) || (step.Contains("for part in ${PART//+/ }; do\n            " + Test + "\"$part\" $COVERAGE || status=1\n", StringComparison.Ordinal) && step.Contains("          exit \"$status\"\n", StringComparison.Ordinal)), step);
        string matrix = MatrixOf(workflow, step);
        Assert.Contains("\n        part: [" + string.Join(", ", BuildPlan.TestParts) + "]\n", matrix);
        Assert.DoesNotContain("exclude:", matrix);
    }

    private static string TestStep(string workflow)
    {
        return workflow.Split("\n      - ").First(static part => part.Contains(Test, StringComparison.Ordinal)) + "\n";
    }

    // The matrix of the job that has the step.
    private static string MatrixOf(string workflow, string step)
    {
        string job = workflow[..workflow.IndexOf(step.TrimEnd('\n'), StringComparison.Ordinal)];
        job = job[job.LastIndexOf("      matrix:\n", StringComparison.Ordinal)..];
        return job[..job.IndexOf("\n    steps:", StringComparison.Ordinal)];
    }

    private static string[] PartsOfMacs(string matrix)
    {
        Assert.DoesNotContain("osx-arm64", matrix[..matrix.IndexOf("        include:\n", StringComparison.Ordinal)]);
        return [.. new Regex(@"- rid: osx-arm64\n +os: macos-latest\n +part: (\S+)", RegexOptions.None, TimeSpan.FromSeconds(1)).Matches(matrix).Select(static match => match.Groups[1].Value)];
    }

    /// <summary>What the expressions of the matrix give for a change with code, and for one without.</summary>
    private static (string[] Rids, MatrixLeg[] Legs) MatrixFor(string matrix, bool isCode)
    {
        MatchCollection choices = new Regex(@"^ +(?:include: >-\n +|rid: )\$\{\{ fromJSON\(needs\.changes\.outputs\.code == 'false' && '([^']*)' \|\| '([^']*)'\) \}\}$", RegexOptions.Multiline, TimeSpan.FromSeconds(1)).Matches(matrix);
        Assert.HasCount(2, choices);
        string[] values = [.. choices.Select(match => match.Groups[isCode ? 2 : 1].Value)];
        return (JsonSerializer.Deserialize<string[]>(values[0])!, JsonSerializer.Deserialize<MatrixLeg[]>(values[1], JsonSerializerOptions.Web)!);
    }

    private static string Read(string name)
    {
        return File.ReadAllText(RepoPaths.Combine(".github", "workflows", name)).ReplaceLineEndings("\n");
    }

    // From the key to the next line without indentation.
    private static string Section(string workflow, string key)
    {
        string[] lines = workflow.Split('\n');
        int start = Array.IndexOf(lines, key);
        Assert.IsGreaterThanOrEqualTo(0, start, key);
        int end = Array.FindIndex(lines, start + 1, static line => line.Length > 0 && !char.IsWhiteSpace(line[0]) && line[0] != '#');
        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
    }

    private sealed record MatrixLeg(string Rid, string Os, string? Part);
}
