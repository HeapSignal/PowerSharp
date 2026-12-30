// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T26.15.06: the workflow that proposes the decision of the native gate, and its script, which runs against a <c>gh</c> that writes its calls down and a repository in a folder.
/// </summary>
[TestClass]
public sealed class ProposeNativeGateTests
{
    private const string Gh = """
        #!/usr/bin/env bash
        if [ "$1 $2" = "pr list" ]; then cat "$FAKE/request.txt"; exit; fi
        printf 'gh %s %s %s\n' "$1" "$2" "$3" >> "$FAKE/calls.txt"
        if [ "$1 $2" = "pr create" ] && [ -s "$FAKE/refusal.txt" ]; then cat "$FAKE/refusal.txt" >&2; exit 1; fi
        """;

    private const string Report = "docs/perf/native-gate.md";
    private const string Table = "src/PowerSharp.Rendering.Native/NativeDefaults.g.cs";

    [TestMethod]
    public void Workflow_WritesOnlyInTheJobThatBuildsNothing()
    {
        string workflow = Read("propose-native-gate.yml");
        string[] jobs = workflow.Split("\n  propose:\n");

        Assert.IsEmpty(WorkflowLint.CheckText(".github/workflows/propose-native-gate.yml", workflow));
        Assert.Contains("uses: ./.github/workflows/native-gate.yml\n", jobs[0]);
        Assert.DoesNotContain(": write", jobs[0].Split("\njobs:\n")[1]);
        Assert.Contains("contents: write\n", jobs[1]);
        Assert.DoesNotContain("dotnet", jobs[1]);

        // release.yml calls the measuring workflow with read access, and GitHub refuses a called workflow that asks for more.
        Assert.DoesNotContain(": write", Read("native-gate.yml"));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_OpensARequestWithBothFiles_AndSaysThatTheDefaultChanges()
    {
        using TempFolder folder = new();

        Assert.AreEqual("gh pr create --head\n", Run(folder, "new report", "new table"));

        Assert.AreEqual("new report\n", Git(folder, "origin.git", "show", "native-gate/update:" + Report));
        Assert.AreEqual("new table\n", Git(folder, "origin.git", "show", "native-gate/update:" + Table));
        Assert.AreEqual("report\n", Git(folder, "origin.git", "show", "main:" + Report));
        Assert.Contains("**The default changes**", File.ReadAllText(folder.Combine("out/pull-request.md")));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_UpdatesTheOpenRequest()
    {
        using TempFolder folder = new();

        Assert.AreEqual("gh pr edit 12\n", Run(folder, "new report", "table", request: "12"));

        Assert.Contains("stays on or off by default", File.ReadAllText(folder.Combine("out/pull-request.md")));
        Assert.AreEqual("1\n", Git(folder, "origin.git", "rev-list", "--count", "main..native-gate/update"));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [DataRow("", "")]
    [DataRow("12", "gh pr close 12\n")]
    public void Script_WithTheFilesOfTheMainBranch_OpensNothing(string request, string calls)
    {
        using TempFolder folder = new();

        Assert.AreEqual(calls, Run(folder, "report", "table", request));

        Assert.AreEqual("main\n", Git(folder, "origin.git", "branch", "--format=%(refname:short)"));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_WhereWorkflowsMayOpenNoRequest_SaysWhereToOpenIt()
    {
        using TempFolder folder = new();

        _ = Run(folder, "new report", "table", refusal: "GitHub Actions is not permitted to create or approve pull requests");

        Assert.Contains("(https://github.com/o/r/compare/main...native-gate/update?expand=1)", File.ReadAllText(folder.Combine("summary.md")));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_FailsWhenTheRequestFailsForAnotherReason()
    {
        using TempFolder folder = new();

        _ = Run(folder, "new report", "table", refusal: "HTTP 502", exitCode: 1);

        Assert.IsFalse(File.Exists(folder.Combine("summary.md")));
    }

    private static string Run(TempFolder folder, string report, string table, string request = "", string refusal = "", int exitCode = 0)
    {
        string gh = folder.Write("bin/gh", Gh.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(gh, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        string script = folder.Write("propose.sh", File.ReadAllText(RepoPaths.Combine("eng", "ci", "propose-native-gate.sh")).Replace("\r\n", "\n", StringComparison.Ordinal));
        string calls = folder.Write("calls.txt", string.Empty);
        _ = folder.Write("request.txt", request);
        _ = folder.Write("refusal.txt", refusal);
        _ = folder.Write("out/native-gate.md", report + "\n");
        _ = folder.Write("out/NativeDefaults.g.cs", table + "\n");
        _ = folder.Write("seed/" + Report, "report\n");
        _ = folder.Write("seed/" + Table, "table\n");
        _ = Git(folder, "seed", "init", "--quiet", "--initial-branch=main");
        _ = Git(folder, "seed", "add", ".");
        _ = Git(folder, "seed", "-c", "commit.gpgsign=false", "-c", "user.name=t", "-c", "user.email=t@example.com", "commit", "--quiet", "-m", "seed");
        _ = Git(folder, ".", "clone", "--quiet", "--bare", "seed", "origin.git");
        _ = Git(folder, ".", "clone", "--quiet", "origin.git", "work");

        Dictionary<string, string?> environment = new()
        {
            ["PATH"] = folder.Combine("bin") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
            ["FAKE"] = folder.Path,
            ["BASE_BRANCH"] = "main",
            ["GH_REPO"] = "o/r",
            ["GITHUB_SERVER_URL"] = "https://github.com",
            ["GITHUB_STEP_SUMMARY"] = folder.Combine("summary.md"),
            ["GIT_CONFIG_GLOBAL"] = folder.Combine("no-config"),
        };
        ProcessResult result = ProcessRunner.Run("bash", [script, folder.Combine("out")], folder.Combine("work"), environment, timeoutSeconds: 60);
        Assert.AreEqual(exitCode, result.ExitCode, result.AllOutput);
        return File.ReadAllText(calls);
    }

    private static string Git(TempFolder folder, string directory, params string[] arguments)
    {
        ProcessResult result = ProcessRunner.Run("git", arguments, folder.Combine(directory), timeoutSeconds: 60);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        return result.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static string Read(string file)
    {
        return File.ReadAllText(RepoPaths.Combine(".github", "workflows", file)).Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
