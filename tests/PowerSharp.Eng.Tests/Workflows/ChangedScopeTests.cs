// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// <c>eng/ci/changed-scope.sh</c> lets a run of <c>ci</c> leave out the other systems only when nothing but documentation and npm projects differs from the last push whose
/// run passed. It runs in a small repository against a <c>gh</c> with a prepared answer.
/// </summary>
[TestClass]
[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
public sealed class ChangedScopeTests
{
    // Answers only the question that the script has to ask: a run of a pull request, of another branch or one that failed says nothing.
    private const string Gh = """
        #!/usr/bin/env bash
        [ "$*" = "run list --workflow ${WORKFLOW:-ci.yml} --branch main --event push --status success --limit 1 --json headSha --jq .[0].headSha // empty" ] || exit 9
        cat "$FAKE/passed.txt"
        """;

    [TestMethod]
    [DataRow("docs/guides/charts.md", "false")]
    [DataRow("apps/web/package-lock.json", "false")]
    [DataRow("apps/docs/src/main.ts", "false")]
    [DataRow("README.md", "false")]
    [DataRow("src/PowerSharp/Presentation.cs", "true")]
    [DataRow("src/PowerSharp/README.md", "true")]
    [DataRow("apps/agent-server/Program.cs", "true")]
    [DataRow("apps/web.cs", "true")]
    [DataRow("schemas/docs/a.json", "true")]
    [DataRow(".github/workflows/ci.yml", "true")]
    [DataRow("Directory.Packages.props", "true")]
    [DataRow("THIRD-PARTY-NOTICES.md", "true")]
    [DataRow("eng/data/ä b.md", "true")]
    public void OneFile_DecidesByItsPath(string file, string code)
    {
        using TempFolder folder = Repository();
        string passed = Commit(folder, "docs/a.md", "a");
        _ = Commit(folder, "docs/b.md", "b");
        _ = Commit(folder, file, "c");

        Assert.AreEqual(code, Decide(folder, passed));
    }

    /// <summary>The run of the commit before failed, so its code is not known to pass.</summary>
    [TestMethod]
    public void CodeSinceTheLastRunThatPassed_StaysCode_WhenTheLastPushIsDocumentation()
    {
        using TempFolder folder = Repository();
        string passed = Commit(folder, "docs/a.md", "a");
        string failed = Commit(folder, "src/a.cs", "a");
        _ = Commit(folder, "docs/a.md", "b");

        Assert.AreEqual("true", Decide(folder, passed));
        Assert.AreEqual("false", Decide(folder, failed));
    }

    [TestMethod]
    public void AFileThatLeavesTheCode_IsAChangeOfTheCode()
    {
        using TempFolder folder = Repository();
        string passed = Commit(folder, "src/a.md", "the same text in both places");
        _ = Directory.CreateDirectory(folder.Combine("work", "docs"));
        Git(folder, "mv", "src/a.md", "docs/a.md");
        Git(folder, "commit", "-q", "-m", "move");

        Assert.AreEqual("true", Decide(folder, passed));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("0123456789012345678901234567890123456789")]
    [DataRow("HEAD~1")]
    public void NoCommitToCompareWith_IsCode(string passed)
    {
        using TempFolder folder = Repository();
        _ = Commit(folder, "docs/a.md", "a");
        _ = Commit(folder, "docs/a.md", "b");

        Assert.AreEqual("true", Decide(folder, passed));
    }

    [TestMethod]
    public void TheCommitItself_IsCode()
    {
        using TempFolder folder = Repository();

        Assert.AreEqual("true", Decide(folder, Commit(folder, "docs/a.md", "a")));
    }

    [TestMethod]
    [DataRow("pull_request", "refs/pull/5/merge", "false")]
    [DataRow("push", "refs/heads/main", "false")]
    [DataRow("push", "refs/tags/v1.0.0", "true")]
    [DataRow("schedule", "refs/heads/main", "true")]
    [DataRow("workflow_dispatch", "refs/heads/main", "true")]
    public void AReleaseAndAScheduledRun_HaveEverything(string trigger, string reference, string code)
    {
        using TempFolder folder = Repository();
        string passed = Commit(folder, "docs/a.md", "a");
        _ = Commit(folder, "docs/a.md", "b");

        Assert.AreEqual(code, Decide(folder, passed, trigger, reference));
    }

    /// <summary>web.yml: a push that has nothing for its jobs leaves them out only when the web app of its commit is known to pass, so it is not green after a red run.</summary>
    [TestMethod]
    public void Web_AfterARunThatFailed_HasItsJobs()
    {
        string workflow = File.ReadAllText(RepoPaths.Combine(".github", "workflows", "web.yml")).ReplaceLineEndings("\n");
        Assert.Contains("\n          WORKFLOW: web.yml\n", workflow);
        Assert.Contains("\n        run: bash eng/ci/changed-scope.sh\n", workflow);
        Assert.Contains("\n      web: ${{ steps.paths.outputs.code }}\n", workflow);
        string needed = Regex.Match(workflow, "^          NEEDED: '([^']+)'$", RegexOptions.Multiline, TimeSpan.FromSeconds(1)).Groups[1].Value;
        Assert.AreNotEqual(string.Empty, needed);

        using TempFolder folder = Repository();
        string passed = Commit(folder, "apps/web/a.ts", "a");
        string failed = Commit(folder, "apps/web/a.ts", "b");
        _ = Commit(folder, "docs/a.md", "a");
        _ = Commit(folder, "src/PowerSharp/a.cs", "a");

        Assert.AreEqual("true", Decide(folder, passed, needed: needed));
        Assert.AreEqual("false", Decide(folder, failed, needed: needed));
        Assert.AreEqual("true", Decide(folder, failed, "schedule", needed: needed));
        _ = Commit(folder, "src/PowerSharp.Mcp/a.cs", "a");
        Assert.AreEqual("true", Decide(folder, failed, needed: needed));
    }

    private static TempFolder Repository()
    {
        TempFolder folder = new();
        Git(folder, "init", "-q");
        return folder;
    }

    private static string Commit(TempFolder folder, string file, string text)
    {
        _ = folder.Write("work/" + file, text);
        Git(folder, "add", "--", file);
        Git(folder, "commit", "-q", "-m", file);
        return Git(folder, "rev-parse", "HEAD");
    }

    private static string Git(TempFolder folder, params string[] arguments)
    {
        string work = Directory.CreateDirectory(folder.Combine("work")).FullName;
        ProcessResult result = ProcessRunner.Run("git", ["-c", "user.name=test", "-c", "user.email=test@example.com", "-c", "commit.gpgsign=false", .. arguments], work, null, timeoutSeconds: 60);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        return result.AllOutput.Trim();
    }

    private static string Decide(TempFolder folder, string passed, string trigger = "push", string reference = "refs/heads/main", string? needed = null)
    {
        string gh = folder.Write("bin/gh", Gh.Replace("\r\n", "\n", StringComparison.Ordinal));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(gh, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        _ = folder.Write("passed.txt", passed + "\n");
        string output = folder.Write("output.txt", string.Empty);
        Dictionary<string, string?> environment = new()
        {
            ["PATH"] = folder.Combine("bin") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
            ["FAKE"] = folder.Path,
            ["GITHUB_OUTPUT"] = output,
            ["DEFAULT_BRANCH"] = "main",
            ["EVENT"] = trigger,
            ["REF"] = reference,
        };
        if (needed is not null)
        {
            environment["WORKFLOW"] = "web.yml";
            environment["NEEDED"] = needed;
        }

        ProcessResult result = ProcessRunner.Run("bash", [RepoPaths.Combine("eng", "ci", "changed-scope.sh")], folder.Combine("work"), environment, timeoutSeconds: 60);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        string[] lines = File.ReadAllLines(output);
        Assert.HasCount(1, lines, result.AllOutput);
        Assert.StartsWith("code=", lines[0]);
        return lines[0]["code=".Length..];
    }
}
