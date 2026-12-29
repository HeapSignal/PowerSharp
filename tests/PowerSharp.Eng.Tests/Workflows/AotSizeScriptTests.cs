// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// The script <c>eng/ci/compare-aot-size.sh</c> (T02.09.06). It runs against a <c>gh</c> whose runs have a prepared size as their artifact, and a <c>dotnet</c> that writes the first lines of the
/// report of <c>powersharp-eng size-diff</c>.
/// </summary>
[TestClass]
[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
public sealed class AotSizeScriptTests
{
    private const string Gh = """
        #!/usr/bin/env bash
        if [ "$1 $2" = "run list" ]; then cat "$FAKE/runs.json"; exit; fi
        if [ ! -f "$FAKE/run-$3" ]; then echo "no artifact" >&2; exit 1; fi
        mkdir -p "$7"
        cp "$FAKE/run-$3" "$7/render.mstat"
        """;

    private const string Dotnet = """
        #!/usr/bin/env bash
        printf 'Code and data: %s bytes before, %s now (+1).\n\n| Assembly | table |\n' "$(cat "$3")" "$(cat "$4")"
        """;

    // 5 has no artifact, 4 is the newest with one, 3 is of the same day, 2 is a day older.
    private const string Runs = """
        [{"databaseId":5,"createdAt":"2030-01-03T12:00:00Z","headSha":"5555555555555555"},{"databaseId":4,"createdAt":"2030-01-03T10:00:00Z","headSha":"4444444444444444"},
        {"databaseId":3,"createdAt":"2030-01-03T01:00:00Z","headSha":"3333333333333333"},{"databaseId":2,"createdAt":"2030-01-02T09:00:00Z","headSha":"2222222222222222"}]
        """;

    [TestMethod]
    [DataRow("1,000,000", "1,020,000", false)]
    [DataRow("1,000,000", "1,020,001", true)]
    [DataRow("1,000,000", "900,000", false)]
    public void Growth_OfMoreThanTwoPercent_IsAWarningWithTheTable(string before, string now, bool warns)
    {
        using TempFolder folder = new();
        _ = folder.Write("run-4", now);
        _ = folder.Write("run-3", "1");
        _ = folder.Write("run-2", before);

        (int exitCode, string output, string summary) = Run(folder);

        Assert.AreEqual(0, exitCode, output);
        Assert.Contains("222222222222 to 444444444444", summary);
        Assert.Contains($"- render: Code and data: {before} bytes before, {now} now", summary);
        Assert.AreEqual(warns, output.Contains("::warning title=NativeAOT size::render grew", StringComparison.Ordinal), output);
        Assert.AreEqual(warns, summary.Contains("| Assembly | table |", StringComparison.Ordinal), summary);
    }

    [TestMethod]
    public void WithoutARunOfTheDayBefore_SaysSoAndPasses()
    {
        using TempFolder folder = new();
        _ = folder.Write("run-4", "1,000");
        _ = folder.Write("run-3", "1");

        (int exitCode, string output, string summary) = Run(folder);

        Assert.AreEqual(0, exitCode, output);
        Assert.Contains("are not compared", summary);
    }

    [TestMethod]
    public void ReportWithoutTheSizes_Fails()
    {
        using TempFolder folder = new();
        _ = folder.Write("run-4", "many");
        _ = folder.Write("run-2", "1,000");

        Assert.AreEqual(1, Run(folder).ExitCode);
    }

    private static (int ExitCode, string Output, string Summary) Run(TempFolder folder)
    {
        _ = folder.Write("runs.json", Runs);
        foreach ((string name, string text) in ((string, string)[])[("gh", Gh), ("dotnet", Dotnet)])
        {
            string file = folder.Write("bin/" + name, text.Replace("\r\n", "\n", StringComparison.Ordinal));
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        string summary = folder.Write("summary.md", string.Empty);
        Dictionary<string, string?> environment = new()
        {
            ["PATH"] = folder.Combine("bin") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
            ["FAKE"] = folder.Path,
            ["GITHUB_STEP_SUMMARY"] = summary,
        };
        ProcessResult result = ProcessRunner.Run("bash", [RepoPaths.Combine("eng", "ci", "compare-aot-size.sh"), folder.Combine("out")], folder.Path, environment, timeoutSeconds: 60);
        return (result.ExitCode, result.AllOutput, File.ReadAllText(summary));
    }
}
