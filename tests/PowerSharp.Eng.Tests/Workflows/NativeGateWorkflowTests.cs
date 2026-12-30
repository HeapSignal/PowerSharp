// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T26.14.07 and NFR-NFR-178: the reusable <c>_native-gate</c> workflow passes the workflow lint, and the jobs that it asks for are jobs of
/// the workflow that it names, so that renaming one of them does not go unnoticed until a release.
/// </summary>
[TestClass]
public sealed class NativeGateWorkflowTests
{
    private static string Read(string file)
    {
        return File.ReadAllText(RepoPaths.Combine(".github", "workflows", file)).Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("_native-gate.yml")]
    [DataRow("native.yml")]
    public void Workflow_PassesTheWorkflowLint(string file)
    {
        string[] findings = [.. WorkflowLint.CheckText(".github/workflows/" + file, Read(file)).Select(static finding => finding.ToString())];

        CollectionAssert.AreEqual(Array.Empty<string>(), findings);
    }

    [TestMethod]
    public void RequiredJobs_AreJobsOfTheirWorkflow()
    {
        string[] lines = [.. Read("_native-gate.yml").Split("REQUIRED: |\n")[1].Split('\n').TakeWhile(static line => line.StartsWith("        ", StringComparison.Ordinal)).Select(static line => line.Trim())];

        string[] fuzz = [.. lines.Where(static line => line.StartsWith("native.yml fuzz (", StringComparison.Ordinal))];
        string[] miri = [.. lines.Where(static line => line.StartsWith("native.yml miri (", StringComparison.Ordinal))];
        Assert.HasCount(14, lines);
        Assert.HasCount(5, fuzz);
        Assert.HasCount(8, miri);
        foreach (string line in lines.Except(fuzz).Except(miri))
        {
            string[] parts = line.Split(' ', 2);
            StringAssert.Contains(Read(parts[0]), $"\n    name: {parts[1]}\n", StringComparison.Ordinal);
        }

        // A job of a matrix has the name of its target, and one that ran for less than an hour has more behind it.
        string workflow = Read("native.yml");
        StringAssert.Contains(workflow, "\n    name: fuzz (${{ matrix.target }})${{ github.event_name == 'workflow_dispatch' && inputs.fuzz_seconds < 3600 && ', short' || '' }}\n", StringComparison.Ordinal);
        StringAssert.Contains(workflow, "\n    name: miri (${{ matrix.part }})\n", StringComparison.Ordinal);
        foreach (string line in fuzz.Concat(miri))
        {
            StringAssert.Contains(workflow, $"\n          - {line.Split('(', ')')[1]}\n", StringComparison.Ordinal);
        }
    }

    /// <summary>T26.15.04, FR-NAT-194: the age of a result is read from the history, and nothing is published without the decision.</summary>
    [TestMethod]
    public void ReleaseGate_KnowsTheHistoryAndIsNeededForPublishing()
    {
        string decide = Read("native-gate.yml").Split("\n  gate:\n")[1];
        StringAssert.Contains(decide, "\n          fetch-depth: 0\n", StringComparison.Ordinal);
        StringAssert.Contains(decide, "-- native-gate artifacts/native-gate/results ", StringComparison.Ordinal);
        StringAssert.Contains(decide, "--commit \"$GITHUB_SHA\"", StringComparison.Ordinal);

        string release = Read("release.yml");
        StringAssert.Contains(release, "\n  native-default:\n    needs: version\n    uses: ./.github/workflows/native-gate.yml\n", StringComparison.Ordinal);
        string publish = release.Split("\n  publish-nuget:\n")[1].Split('\n')[0];
        StringAssert.Contains(publish, " native-default,", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("test --sanitize address")]
    [DataRow("test --miri --part \"$PART\"")]
    public void NativeWorkflow_RunsTheCheck(string command)
    {
        StringAssert.Contains(Read("native.yml"), "cargo xtask " + command + "\n", StringComparison.Ordinal);
    }
}
