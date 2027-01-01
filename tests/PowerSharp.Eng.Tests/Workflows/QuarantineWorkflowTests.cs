// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T36.12.02, FR-TST-461: the jobs of the nightly workflow that run the quarantined tests and propose changes of <c>tests/quarantine.json</c>, and the script
/// <c>eng/ci/propose-quarantine.sh</c>. The rules are tested in PowerSharp.Tools.Tests (QuarantineTests). The script runs against a <c>gh</c> that writes down
/// what it was told to do, and against a Git repository in a folder.
/// </summary>
[TestClass]
public sealed class QuarantineWorkflowTests
{
    private const string Gh = """
        #!/usr/bin/env bash
        case "$1 $2" in
          "issue list") cat "$FAKE/issues.json"; exit ;;
          "pr list") cat "$FAKE/request.txt"; exit ;;
        esac
        call="gh $1 $2"
        shift 2
        while [ $# -gt 0 ]; do
          case "$1" in
            --body-file) call="$call {$(cat "$2")}"; shift ;;
            *) call="$call $1" ;;
          esac
          shift
        done
        printf '%s\n' "$call" >> "$FAKE/calls.txt"
        case "$call" in
          "gh pr create "*) if [ -s "$FAKE/refusal.txt" ]; then cat "$FAKE/refusal.txt" >&2; exit 1; fi ;;
        esac
        """;

    private const string Proposed = "{\n  \"schema\": \"powersharp-quarantine/1\",\n  \"tests\": [ \"new\" ]\n}\n";

    [TestMethod]
    public void QuarantinedTests_RunOnThreeSystems_WithReadAccessOnly()
    {
        string job = Job("quarantined-tests");

        Assert.Contains("os: [ubuntu-latest, windows-latest, macos-latest]\n", job);
        Assert.Contains("fail-fast: false\n", job);
        Assert.Contains("-- run-quarantined --quarantine tests/quarantine.json ", job);
        Assert.DoesNotContain("permissions:", job);
        Assert.DoesNotContain("continue-on-error", job);
    }

    /// <summary>The job that decides reads only, and hands its history on also when it fails; the one that writes builds nothing and runs for the schedule only.</summary>
    [TestMethod]
    public void OnlyTheProposal_CanWrite()
    {
        string decide = Job("quarantine");
        string propose = Job("quarantine-proposal");

        Assert.DoesNotContain(": write\n", decide);
        Assert.Contains("needs: [test, test-musl, quarantined-tests]\n", decide);
        Assert.Contains("exit \"$status\"\n      - name: Upload the history\n        if: ${{ !cancelled() }}\n", decide);
        Assert.Contains("needs: [quarantine]\n    if: ${{ !cancelled() && github.event_name == 'schedule' && github.ref == format('refs/heads/{0}', github.event.repository.default_branch) }}\n", propose);
        Assert.DoesNotContain("dotnet", propose);
        Assert.Contains("bash eng/ci/propose-quarantine.sh artifacts/quarantine", propose);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_OpensIssuesAndThePullRequest()
    {
        using TempFolder folder = new();

        string[] calls = Run(folder, """[{"number":3,"title":"Flaky test: A.B.Old","state":"CLOSED"},{"number":7,"title":"Flaky test: A.B.Old","state":"OPEN"}]""", request: "", pullRequest: "text $(id) `x`");

        Assert.HasCount(4, calls);
        Assert.StartsWith("gh label create flaky-test ", calls[0]);
        Assert.AreEqual("gh issue edit 7 {old}", calls[1]);
        Assert.AreEqual("gh issue create --title Flaky test: A.B.New --label flaky-test {new $(id)}", calls[2]);
        Assert.AreEqual("gh pr create --head quarantine/update --base main --title E36: Quarantine of flaky tests {text $(id) `x`}", calls[3]);
        Assert.AreEqual(Proposed, Git(folder, "origin.git", "show", "quarantine/update:tests/quarantine.json"));
        Assert.AreEqual("tests/quarantine.json\n", Git(folder, "origin.git", "diff", "--name-only", "main", "quarantine/update"));
        Assert.AreEqual("1\n", Git(folder, "origin.git", "rev-list", "--count", "main..quarantine/update"));
    }

    /// <summary>A person closed the issue, but the test is still flaky: it stays one issue, whatever night it is.</summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_OpensAClosedIssueAgain()
    {
        using TempFolder folder = new();

        string[] calls = Run(folder, """[{"number":7,"title":"Flaky test: A.B.Old","state":"CLOSED"}]""", request: "12", pullRequest: "text");

        Assert.AreEqual("gh issue reopen 7", calls[1]);
        Assert.AreEqual("gh issue edit 7 {old}", calls[2]);
        Assert.IsFalse(calls.Any(static call => call.StartsWith("gh issue create --title Flaky test: A.B.Old ", StringComparison.Ordinal)));
    }

    /// <summary>The owner of a repository can forbid workflows to open pull requests. The night then says what is left to do and passes.</summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_SaysWhereToOpenThePullRequest_WhenTheRepositoryForbidsIt()
    {
        using TempFolder folder = new();

        _ = Run(folder, "[]", request: "", pullRequest: "the text", refusal: "pull request create failed: GraphQL: GitHub Actions is not permitted to create or approve pull requests (createPullRequest)");

        string summary = File.ReadAllText(folder.Combine("summary.md"));
        Assert.Contains("(https://github.com/o/r/compare/main...quarantine/update?expand=1)", summary);
        Assert.Contains("the text", summary);
        Assert.AreEqual(Proposed, Git(folder, "origin.git", "show", "quarantine/update:tests/quarantine.json"));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_Fails_WhenThePullRequestFailsForAnotherReason()
    {
        using TempFolder folder = new();

        _ = Run(folder, "[]", request: "", pullRequest: "the text", refusal: "HTTP 502", exitCode: 1);

        Assert.IsFalse(File.Exists(folder.Combine("summary.md")));
    }

    /// <summary>The next night replaces the commit of the branch, so the request always holds one commit on the newest main.</summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_UpdatesThePullRequestOfTheNightBefore()
    {
        using TempFolder folder = new();
        _ = Run(folder, "[]", request: "", pullRequest: "first");

        string[] calls = Run(folder, "[]", request: "12", pullRequest: "second");

        Assert.AreEqual("gh pr edit 12 {second}", calls[^1]);
        Assert.AreEqual("1\n", Git(folder, "origin.git", "rev-list", "--count", "main..quarantine/update"));
    }

    /// <summary>
    /// GitHub refuses to move a branch with the token of a workflow when a file in <c>.github/workflows</c> changes with it; the hook does the same. Main got such a change since the night
    /// before.
    /// </summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_MakesTheBranchAnew_WhenMainHasOtherWorkflows()
    {
        using TempFolder folder = new();
        _ = Run(folder, "[]", request: "", pullRequest: "first");
        string hook = folder.Write(
            "origin.git/hooks/update",
            "#!/bin/sh\n[ \"$1\" = refs/heads/main ] && exit 0\ncase \"$2$3\" in *0000000000*) exit 0 ;; esac\ngit diff --quiet \"$2\" \"$3\" -- .github/workflows\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        _ = folder.Write("seed/.github/workflows/ci.yml", "name: ci\n");
        _ = Git(folder, "seed", "add", ".");
        _ = Git(folder, "seed", "-c", "commit.gpgsign=false", "-c", "user.name=t", "-c", "user.email=t@example.com", "commit", "--quiet", "-m", "workflow");
        _ = Git(folder, "seed", "push", "--quiet", folder.Combine("origin.git"), "main");

        string[] calls = Run(folder, "[]", request: "12", pullRequest: "second");

        Assert.AreEqual("gh pr create --head quarantine/update --base main --title E36: Quarantine of flaky tests {second}", calls[^1]);
        Assert.AreEqual("tests/quarantine.json\n", Git(folder, "origin.git", "diff", "--name-only", "main", "quarantine/update"));
        Assert.AreEqual("1\n", Git(folder, "origin.git", "rev-list", "--count", "main..quarantine/update"));
    }

    /// <summary>A night takes hours. Main got another workflow in between, and GitHub refuses a branch that has the old one.</summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_StartsAtTheNewestMain_WhenMainMovedDuringTheNight()
    {
        using TempFolder folder = new();

        string[] calls = Run(folder, "[]", request: "", pullRequest: "text", duringTheNight: ".github/workflows/ci.yml");

        Assert.StartsWith("gh pr create --head quarantine/update ", calls[^1]);
        Assert.AreEqual("tests/quarantine.json\n", Git(folder, "origin.git", "diff", "--name-only", "main", "quarantine/update"));
        Assert.AreEqual("1\n", Git(folder, "origin.git", "rev-list", "--count", "main..quarantine/update"));
    }

    /// <summary>A person changed the list during the night: the proposal was made for the old one and would undo the change.</summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_LeavesTheListAlone_WhenItChangedDuringTheNight()
    {
        using TempFolder folder = new();

        string[] calls = Run(folder, "[]", request: "", pullRequest: "text", duringTheNight: "tests/quarantine.json");

        Assert.IsFalse(calls.Any(static call => call.StartsWith("gh pr ", StringComparison.Ordinal)));
        Assert.AreEqual("main\n", Git(folder, "origin.git", "branch", "--format=%(refname:short)"));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_ClosesThePullRequest_WhenNothingChangesAnyMore()
    {
        using TempFolder folder = new();

        string[] calls = Run(folder, "[]", request: "12", pullRequest: "", issues: false);

        Assert.HasCount(1, calls);
        Assert.StartsWith("gh pr close 12 ", calls[0]);
        Assert.AreEqual("main\n", Git(folder, "origin.git", "branch", "--format=%(refname:short)"));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_DoesNothing_OnAnOrdinaryNight()
    {
        using TempFolder folder = new();

        Assert.IsEmpty(Run(folder, "[]", request: "", pullRequest: "", issues: false));
    }

    private static string[] Run(TempFolder folder, string openIssues, string request, string pullRequest, bool issues = true, string refusal = "", int exitCode = 0, string duringTheNight = "")
    {
        ProcessRunner.Require("jq");
        string gh = folder.Write("bin/gh", Gh.Replace("\r\n", "\n", StringComparison.Ordinal));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(gh, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        string script = folder.Write("propose.sh", File.ReadAllText(RepoPaths.Combine("eng", "ci", "propose-quarantine.sh")).Replace("\r\n", "\n", StringComparison.Ordinal));
        _ = folder.Write("issues.json", openIssues);
        _ = folder.Write("request.txt", request);
        _ = folder.Write("refusal.txt", refusal);
        string calls = folder.Write("calls.txt", string.Empty);
        _ = folder.Write("out/issues/1.md", "old");
        _ = folder.Write("out/issues/2.md", "new $(id)");
        _ = folder.Write("out/issues.json", """{"label":"flaky-test","issues":[""" + (issues ? """{"title":"Flaky test: A.B.Old","bodyFile":"issues/1.md"},{"title":"Flaky test: A.B.New","bodyFile":"issues/2.md"}""" : string.Empty) + "]}");
        _ = folder.Write("out/pull-request.md", pullRequest);
        _ = folder.Write("out/quarantine.json", Proposed);

        // Each night has a fresh checkout of main.
        if (!Directory.Exists(folder.Combine("origin.git")))
        {
            _ = folder.Write("seed/tests/quarantine.json", "{}\n");
            _ = Git(folder, "seed", "init", "--quiet", "--initial-branch=main");
            _ = Git(folder, "seed", "add", ".");
            _ = Git(folder, "seed", "-c", "commit.gpgsign=false", "-c", "user.name=t", "-c", "user.email=t@example.com", "commit", "--quiet", "-m", "seed");
            _ = Git(folder, ".", "clone", "--quiet", "--bare", "seed", "origin.git");
        }

        string checkout = "work" + Directory.GetDirectories(folder.Path, "work*").Length;
        _ = Git(folder, ".", "clone", "--quiet", "origin.git", checkout);
        if (duringTheNight.Length > 0)
        {
            _ = folder.Write("seed/" + duringTheNight, "changed\n");
            _ = Git(folder, "seed", "add", ".");
            _ = Git(folder, "seed", "-c", "commit.gpgsign=false", "-c", "user.name=t", "-c", "user.email=t@example.com", "commit", "--quiet", "-m", "meanwhile");
            _ = Git(folder, "seed", "push", "--quiet", folder.Combine("origin.git"), "main");
        }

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
        ProcessResult result = ProcessRunner.Run("bash", [script, folder.Combine("out")], folder.Combine(checkout), environment, timeoutSeconds: 60);
        Assert.AreEqual(exitCode, result.ExitCode, result.AllOutput);
        return File.ReadAllText(calls).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    private static string Git(TempFolder folder, string directory, params string[] arguments)
    {
        ProcessResult result = ProcessRunner.Run("git", arguments, folder.Combine(directory), timeoutSeconds: 60);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        return result.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static string Job(string name)
    {
        string text = File.ReadAllText(RepoPaths.Combine(".github", "workflows", "nightly.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);
        int start = text.IndexOf($"\n  {name}:\n", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, start);

        // The comment of the next job begins after an empty line.
        return text[start..text.IndexOf("\n\n  #", start, StringComparison.Ordinal)];
    }
}
