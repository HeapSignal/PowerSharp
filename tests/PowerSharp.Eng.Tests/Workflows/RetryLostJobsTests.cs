// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary><c>eng/ci/retry-lost-jobs.sh</c> starts a run again only when GitHub had no runner for one of its jobs. It runs against a <c>gh</c> with prepared answers.</summary>
[TestClass]
[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
public sealed class RetryLostJobsTests
{
    private const string Gh = """
        #!/usr/bin/env bash
        filter="."
        file="jobs.json"
        post=""
        while [ $# -gt 0 ]; do
          case "$1" in
            --jq) filter="$2"; shift ;;
            --method) post="$2 "; shift ;;
            repos/*/workflows/9/runs*"event=${NEWEST_OF:-push}&"*) file="newest.json" ;;
            repos/*/workflows/9/runs*) file="other.json" ;;
            repos/*) url="$1"; case "$1" in */check-runs/*) id="${1#*/check-runs/}"; file="notes-${id%%/*}.json" ;; esac ;;
          esac
          shift
        done
        if [ -n "$post" ]; then printf '%s%s\n' "$post" "$url" >> "$FAKE/calls.txt"; exit; fi
        jq -r "$filter" "$FAKE/$file"
        """;

    private const string Jobs = """
        {"jobs":[{"id":1,"conclusion":"success","runner_id":5,"steps":[{}]},{"id":2,"conclusion":"failure","runner_id":6,"steps":[{}]},
                 {"id":3,"conclusion":"cancelled","runner_id":7,"steps":[{}]},{"id":4,"conclusion":"cancelled","runner_id":0,"steps":[]}]}
        """;

    private const string NoRunner = """[{"message":"The job was not acquired by Runner of type hosted even after multiple attempts"},{"message":"Due to capacity constraints"}]""";

    [TestMethod]
    [DataRow("1", NoRunner, true)]
    [DataRow("4", NoRunner, true)]
    [DataRow("5", NoRunner, false)]
    [DataRow("1", """[{"message":"The run was canceled by a person."}]""", false)]
    [DataRow("1", "[]", false)]
    public void Run_IsStartedAgain_OnlyWhenAJobHadNoRunner(string attempt, string annotations, bool isStarted)
    {
        using TempFolder folder = new();
        _ = folder.Write("jobs.json", Jobs);
        _ = folder.Write("notes-4.json", annotations);

        string[] calls = Run(folder, "77", attempt, exitCode: 0);

        string[] expected = isStarted ? ["POST repos/o/r/actions/runs/77/rerun-failed-jobs"] : [];
        CollectionAssert.AreEqual(expected, calls);
    }

    [TestMethod]
    public void Run_ThatHasANewerOne_IsLeftAlone()
    {
        using TempFolder folder = new();
        _ = folder.Write("jobs.json", Jobs);
        _ = folder.Write("notes-4.json", NoRunner);

        Assert.IsEmpty(Run(folder, "77", "1", exitCode: 0, newest: "78"));
    }

    [TestMethod]
    [DataRow("push")]
    [DataRow("schedule")]
    [DataRow("workflow_dispatch")]
    public void Run_IsComparedWithRunsThatBeganInTheSameWay(string started)
    {
        using TempFolder folder = new();
        _ = folder.Write("jobs.json", Jobs);
        _ = folder.Write("notes-4.json", NoRunner);
        _ = folder.Write("other.json", """{"workflow_runs":[{"id":99}]}""");

        Assert.HasCount(1, Run(folder, "77", "1", exitCode: 0, started: started));
    }

    [TestMethod]
    public void Run_OfAPullRequest_IsRefused()
    {
        using TempFolder folder = new();

        Assert.IsEmpty(Run(folder, "77", "1", exitCode: 2, started: "pull_request"));
    }

    [TestMethod]
    public void Run_WithoutACancelledJob_IsLeftAlone()
    {
        using TempFolder folder = new();
        _ = folder.Write("jobs.json", """{"jobs":[{"id":2,"conclusion":"failure","runner_id":6,"steps":[{}]}]}""");

        Assert.IsEmpty(Run(folder, "77", "1", exitCode: 0));
    }

    [TestMethod]
    public void Run_IdThatIsNoNumber_IsRefused()
    {
        using TempFolder folder = new();

        Assert.IsEmpty(Run(folder, "7/../8", "1", exitCode: 2));
    }

    // The workflow may start jobs, so nothing of a pull request may reach it.
    [TestMethod]
    public void Workflow_LooksAtRunsOfMainOnly()
    {
        string text = File.ReadAllText(RepoPaths.Combine(".github", "workflows", "retry-lost-jobs.yml"));

        Assert.Contains("branches: [main]", text);
        Assert.Contains("contains(fromJSON('[\"push\", \"schedule\", \"workflow_dispatch\"]'), github.event.workflow_run.event)", text);
        Assert.DoesNotContain("pull_request", text);
        Assert.DoesNotContain("ref:", text);
        Assert.DoesNotContain("download-artifact", text);
    }

    private static string[] Run(TempFolder folder, string run, string attempt, int exitCode, string newest = "77", string? started = null)
    {
        string gh = folder.Write("bin/gh", Gh.Replace("\r\n", "\n", StringComparison.Ordinal));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(gh, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        string calls = folder.Write("calls.txt", string.Empty);
        _ = folder.Write("newest.json", $$"""{"workflow_runs":[{"id":{{newest}}}]}""");
        Dictionary<string, string?> environment = new()
        {
            ["PATH"] = folder.Combine("bin") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
            ["FAKE"] = folder.Path,
            ["GITHUB_REPOSITORY"] = "o/r",
            ["RUN_ID"] = run,
            ["RUN_ATTEMPT"] = attempt,
            ["WORKFLOW_ID"] = "9",
            ["RUN_EVENT"] = started,
            ["NEWEST_OF"] = started,
        };
        ProcessResult result = ProcessRunner.Run("bash", [RepoPaths.Combine("eng", "ci", "retry-lost-jobs.sh")], folder.Path, environment, timeoutSeconds: 60);
        Assert.AreEqual(exitCode, result.ExitCode, result.AllOutput);
        return File.ReadAllText(calls).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }
}
