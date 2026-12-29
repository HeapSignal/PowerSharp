// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// The scripts <c>eng/ci/sync-issues.sh</c>, which keeps the issues of a scheduled check equal to its result (T35.12.03, T36.22.03, T12.27.05), and <c>eng/ci/check-unicode.sh</c>, which looks for
/// a newer release of Unicode. They run against a <c>gh</c> that writes down what it was told to do, and a <c>curl</c> that gives a prepared file.
/// </summary>
[TestClass]
[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
public sealed class IssueScriptTests
{
    private const string Gh = """
        #!/usr/bin/env bash
        if [ "$1 $2" = "issue list" ]; then cat "$FAKE/known.json"; exit; fi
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
        """;

    private const string Curl = """
        #!/usr/bin/env bash
        while [ $# -gt 0 ]; do
          if [ "$1" = "--output" ]; then cp "$FAKE/latest.txt" "$2"; fi
          shift
        done
        """;

    [TestMethod]
    public void Sync_OpensUpdatesReopensAndCloses()
    {
        using TempFolder folder = new();
        _ = folder.Write("known.json", """
            [{"number":1,"title":"Check: same","state":"OPEN"},{"number":2,"title":"Check: back","state":"CLOSED"},{"number":3,"title":"Check: gone","state":"OPEN"},
             {"number":4,"title":"Check: old","state":"CLOSED"},{"number":5,"title":"by hand","state":"OPEN"},{"number":6,"title":"Check: same","state":"CLOSED"}]
            """);
        _ = folder.Write("out/1.md", "one $(id)");
        _ = folder.Write("out/issues.json", """
            {"label":"check","description":"What it is","manual":["by hand"],"issues":[{"title":"Check: same","bodyFile":"1.md"},{"title":"Check: back","bodyFile":"1.md"},{"title":"Check: new $(id)","bodyFile":"1.md"}]}
            """);

        string[] calls = Run(folder, "sync-issues.sh", folder.Combine("out"));

        string[] expected =
        [
            "gh label create check --color FBCA04 --description What it is --force",
            "gh issue edit 1 {one $(id)}",
            "gh issue reopen 2",
            "gh issue edit 2 {one $(id)}",
            "gh issue create --title Check: new $(id) --label check {one $(id)}",
            "gh issue close 3 --comment The check does not report this any more: https://example.test/run",
        ];
        CollectionAssert.AreEqual(expected, calls);
    }

    // bash goes on after an error in the list of a loop, so a wrong answer could look like "nothing to close".
    [TestMethod]
    public void Sync_AnswerThatIsNoJson_FailsAndClosesNothing()
    {
        using TempFolder folder = new();
        _ = folder.Write("known.json", "HTTP 502");
        _ = folder.Write("out/issues.json", """{"label":"check","description":"What it is","issues":[]}""");

        string[] calls = Run(folder, "sync-issues.sh", folder.Combine("out"), exitCode: null);

        Assert.AreEqual("gh label create check --color FBCA04 --description What it is --force", string.Join('\n', calls));
    }

    [TestMethod]
    [DataRow("99.0.0", 1)]
    [DataRow("17.0.1", 1)]
    [DataRow("17.0.0", 0)]
    [DataRow("9.0.0", 0)]
    public void Unicode_HasAnIssueWhenANewerReleaseIsOut(string latest, int issues)
    {
        using TempFolder folder = new();
        _ = folder.Write("latest.txt", $"# Blocks-{latest}.txt\n# Date: 2030-01-01\n");
        _ = folder.Write("known.json", """[{"number":8,"title":"Adopt Unicode 17.0.0","state":"OPEN"}]""");

        _ = Run(folder, "check-unicode.sh", folder.Combine("out"));
        string[] calls = Run(folder, "sync-issues.sh", folder.Combine("out"));

        Assert.HasCount(issues, calls.Where(call => call.StartsWith($"gh issue create --title Adopt Unicode {latest} --label unicode-update {{Unicode {latest} is published, ", StringComparison.Ordinal)).ToArray());
        Assert.HasCount(1, calls.Where(static call => call.StartsWith("gh issue close 8 ", StringComparison.Ordinal)).ToArray());
        Assert.Contains(latest, File.ReadAllText(folder.Combine("summary.md")));
    }

    // A page of the server about an error, or another form of the file, must not look like "nothing new".
    [TestMethod]
    [DataRow("<!DOCTYPE html>\n")]
    [DataRow("# Blocks-$(id).txt\n")]
    [DataRow("")]
    public void Unicode_AnswerWithoutAVersion_FailsTheRun(string answer)
    {
        using TempFolder folder = new();
        _ = folder.Write("latest.txt", answer);

        _ = Run(folder, "check-unicode.sh", folder.Combine("out"), exitCode: 1);

        Assert.IsFalse(File.Exists(folder.Combine("out/issues.json")));
    }

    private static string[] Run(TempFolder folder, string script, string argument, int? exitCode = 0)
    {
        foreach ((string name, string text) in ((string, string)[])[("gh", Gh), ("curl", Curl)])
        {
            string file = folder.Write("bin/" + name, text.Replace("\r\n", "\n", StringComparison.Ordinal));
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        // The script reads the pinned version from the folder that it runs in.
        _ = folder.Write("eng/unicode/versions.json", """{"current":"17.0.0"}""");
        string calls = folder.Write("calls.txt", string.Empty);
        Dictionary<string, string?> environment = new()
        {
            ["PATH"] = folder.Combine("bin") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
            ["FAKE"] = folder.Path,
            ["GH_REPO"] = "o/r",
            ["RUN_URL"] = "https://example.test/run",
            ["GITHUB_STEP_SUMMARY"] = folder.Combine("summary.md"),
        };
        ProcessResult result = ProcessRunner.Run("bash", [RepoPaths.Combine("eng", "ci", script), argument], folder.Path, environment, timeoutSeconds: 60);
        if (exitCode is { } code)
        {
            Assert.AreEqual(code, result.ExitCode, result.AllOutput);
        }
        else
        {
            Assert.AreNotEqual(0, result.ExitCode, result.AllOutput);
        }

        return File.ReadAllText(calls).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }
}
