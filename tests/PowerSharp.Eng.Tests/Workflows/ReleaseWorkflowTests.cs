// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text.RegularExpressions;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// The release workflow (T02.08.01, FR-PLT-070 to FR-PLT-078, NFR-NFR-204): what GitHub checks only when a run starts, and what keeps a dry run or an
/// unfinished release from publishing.
/// </summary>
[TestClass]
public sealed partial class ReleaseWorkflowTests
{
    private static readonly string s_folder = RepoPaths.Combine(".github", "workflows");

    private static readonly IReadOnlyDictionary<string, Job> s_release = Jobs("release.yml");

    [TestMethod]
    public void EveryCalledWorkflow_CanBeCalledWithItsInputsAndPermissions()
    {
        List<string> missing = [];
        foreach (string file in Directory.GetFiles(s_folder, "*.yml").Select(static file => Path.GetFileName(file)))
        {
            foreach ((string name, Job job) in Jobs(file))
            {
                if (job.Uses is not { } uses || !uses.StartsWith("./.github/workflows/", StringComparison.Ordinal))
                {
                    continue;
                }

                string called = Path.GetFileName(uses);
                Assert.IsTrue(File.Exists(Path.Combine(s_folder, called)), $"{file}, {name}: {called} does not exist");
                string text = File.ReadAllText(Path.Combine(s_folder, called));
                Match call = CallTrigger().Match(text);
                if (!call.Success)
                {
                    missing.Add($"{called} has no workflow_call, which the job {name} of {file} needs");
                    continue;
                }

                string[] inputs = [.. InputName().Matches(call.Value).Select(static match => match.Groups[1].Value)];
                foreach (string input in job.Map("with").Keys)
                {
                    CollectionAssert.Contains(inputs, input, $"{file}, {name}: {called} has no input {input}");
                }

                // GitHub refuses the whole run when a job of the called workflow asks for more than the caller has, even when that job does not run.
                IReadOnlyDictionary<string, string> granted = job.Has("permissions") ? job.Map("permissions") : new Dictionary<string, string> { ["contents"] = "read" };
                foreach ((string inner, Job asked) in Jobs(called))
                {
                    foreach ((string scope, string level) in asked.Map("permissions"))
                    {
                        string given = granted.GetValueOrDefault(scope, "none");
                        Assert.IsTrue(given == "write" || given == level, $"{file}, {name}: the job {inner} of {called} asks for {scope}: {level}, and the caller gives {given}");
                    }
                }
            }
        }

        if (missing.Count > 0)
        {
            Assert.Inconclusive(string.Join("; ", missing));
        }
    }

    [TestMethod]
    public void EveryPublishingJob_WaitsForEverythingAndForAReviewer()
    {
        string[] publishing = ["publish-nuget", "github-release", "publish-docs", "verify", "baseline"];
        string[] before = [.. s_release.Keys.Except(publishing, StringComparer.Ordinal)];

        // Nothing but the publication itself may be left out of what it waits for.
        CollectionAssert.AreEquivalent(before, Ancestors("publish-nuget").ToArray());
        foreach (string name in publishing)
        {
            Assert.IsTrue(name == "publish-nuget" || Ancestors(name).Contains("publish-nuget"), $"{name} does not wait for publish-nuget");
        }

        Assert.AreEqual("${{ needs.plan.outputs.publish == 'true' }}", s_release["publish-nuget"].Value("if"));
        Assert.AreEqual("release", s_release["github-release"].Value("environment"));
        Assert.AreEqual("release", Jobs("_publish-nuget.yml")["push"].Value("environment"));
        Assert.AreEqual("${{ !inputs.dry-run }}", Jobs("_publish-nuget.yml")["push"].Value("if"));

        // A status function would let a job run after a failure.
        foreach ((string name, Job job) in s_release)
        {
            Assert.IsFalse(StatusFunction().IsMatch(job.Value("if") ?? string.Empty), $"{name} can run after a failure");
        }
    }

    /// <summary>TR-NFR-007: a file that is not there is reported as a week without a run, so a wrong name would never be seen.</summary>
    [TestMethod]
    public void Scorecard_IsReadFromTheFileThatTheWeeklyRunUploads()
    {
        string release = File.ReadAllText(Path.Combine(s_folder, "release.yml"));
        string weekly = File.ReadAllText(Path.Combine(s_folder, "scorecard.yml"));

        Assert.Contains("          name: scorecard\n          path: scorecard.json\n", weekly.Replace("\r\n", "\n", StringComparison.Ordinal));
        Assert.Contains("--workflow scorecard.yml --status completed ", release, "a score that is too low fails the weekly run");
        Assert.Contains("--name scorecard --dir artifacts/scorecard ", release);
        Assert.Contains("--scorecard artifacts/scorecard/scorecard.json ", release);
    }

    [TestMethod]
    public void DryRun_NeedsNoSecretAndEntersNoEnvironment()
    {
        string text = File.ReadAllText(Path.Combine(s_folder, "release.yml"));
        StringAssert.Matches(text, DryRunDefault());
        foreach ((string file, string job) in new[] { ("_sign.yml", "sign"), ("_aot-binaries.yml", "binaries") })
        {
            StringAssert.StartsWith(Jobs(file)[job].Value("environment"), "${{ inputs.sign && ", StringComparison.Ordinal);
        }

        foreach ((string name, Job job) in s_release.Where(static pair => pair.Value.Map("with").ContainsKey("sign")))
        {
            Assert.AreEqual("${{ needs.plan.outputs.publish == 'true' }}", job.Map("with")["sign"], name);
        }

        // Only a job that signs or pushes gets the secrets of the repository.
        string[] withSecrets = ["sign-native-windows", "sign-native-macos", "sign-packages", "binaries", "publish-nuget"];
        CollectionAssert.AreEquivalent(
            withSecrets,
            s_release.Where(static pair => pair.Value.Value("secrets") == "inherit").Select(static pair => pair.Key).ToArray());
    }

    [TestMethod]
    [DataRow("true", "refs/heads/main", "", "pending", 0, "false")]
    [DataRow("false", "refs/tags/v1.0.0", "", "pending", 1, null)]
    [DataRow("false", "refs/tags/v1.0.0", "", "approved", 0, "true")]
    [DataRow("false", "refs/heads/main", "", "approved", 1, null)]
    [DataRow("false", "refs/tags/v1.0.0", "true", "approved", 1, null)]
    public void Plan_PublishesOnlyTheTagAndOnlyWhenTheOwnerDecided(string dryRun, string reference, string failValidation, string review, int expected, string? publish)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("The script runs on Linux.");
        }

        // A copy of the parts that the script reads, with the decisions of the case.
        using TempFolder folder = new();
        folder.Write("docs/decisions.md", $"| D-001 | a | b | c | decided | | |\n| D-011 | a | b | c | {review} | | |\n");
        string tool = Path.Combine("tools", "PowerSharp.Eng", "bin", "Release", "net10.0");
        Directory.CreateDirectory(folder.Combine(tool));
        foreach (string file in Directory.GetFiles(AppContext.BaseDirectory, "powersharp-eng.*").Concat(Directory.GetFiles(AppContext.BaseDirectory, "*.dll")).Distinct(StringComparer.Ordinal))
        {
            File.CreateSymbolicLink(folder.Combine(Path.Combine(tool, Path.GetFileName(file))), file);
        }

        string output = folder.Write("output.txt", string.Empty);
        ProcessStartInfo start = new("bash", [RepoPaths.Combine("eng", "release", "plan.sh")]) { WorkingDirectory = folder.Path, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach ((string name, string value) in new[] { ("RELEASE_TAG", "v1.0.0"), ("DRY_RUN", dryRun), ("ATTEST", "false"), ("FAIL_VALIDATION", failValidation), ("GITHUB_REF", reference), ("GITHUB_OUTPUT", output), ("GITHUB_STEP_SUMMARY", "/dev/null") })
        {
            start.Environment[name] = value;
        }

        using Process process = Process.Start(start)!;
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        Assert.AreEqual(expected, process.ExitCode, text + errors.Result);
        Assert.AreEqual(publish is null ? string.Empty : $"tag=v1.0.0\npublish={publish}\nattest={publish}\n", File.ReadAllText(output));
        Assert.AreEqual(review == "pending", text.Contains("D-011", StringComparison.Ordinal), text);
    }

    private static HashSet<string> Ancestors(string name)
    {
        HashSet<string> found = new(StringComparer.Ordinal);
        Stack<string> open = new(s_release[name].Needs);
        while (open.TryPop(out string? next))
        {
            if (found.Add(next))
            {
                foreach (string need in s_release[next].Needs)
                {
                    open.Push(need);
                }
            }
        }

        return found;
    }

    private static Dictionary<string, Job> Jobs(string file)
    {
        string text = File.ReadAllText(Path.Combine(s_folder, file)).ReplaceLineEndings("\n");
        string jobs = text[(text.IndexOf("\njobs:\n", StringComparison.Ordinal) + 7)..];
        Match[] heads = [.. JobHead().Matches(jobs).Cast<Match>()];
        return heads.Select((head, i) => (head.Groups[1].Value, new Job(jobs[head.Index..(i + 1 < heads.Length ? heads[i + 1].Index : jobs.Length)])))
            .ToDictionary(static pair => pair.Value, static pair => pair.Item2, StringComparer.Ordinal);
    }

    [GeneratedRegex(@"^  ([A-Za-z0-9_-]+):$", RegexOptions.Multiline)]
    private static partial Regex JobHead();

    [GeneratedRegex(@"^  workflow_call:\s*$(\n(?:    .*|\s*|\s*#.*)$)*", RegexOptions.Multiline)]
    private static partial Regex CallTrigger();

    [GeneratedRegex(@"^      ([A-Za-z0-9_-]+):\s*$", RegexOptions.Multiline)]
    private static partial Regex InputName();

    [GeneratedRegex(@"\b(always|failure|cancelled)\(\)")]
    private static partial Regex StatusFunction();

    [GeneratedRegex(@"      dry-run:\n        description: .*\n        type: boolean\n        default: true\n")]
    private static partial Regex DryRunDefault();

    /// <summary>One job as text; the workflows of this repository are indented by two spaces.</summary>
    private sealed class Job(string text)
    {
        public string? Uses => Value("uses");

        public string[] Needs => Value("needs") is { } needs ? needs.Trim('[', ']').Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : [];

        public bool Has(string key)
        {
            return Regex.IsMatch(text, $@"^    {key}:", RegexOptions.Multiline);
        }

        public string? Value(string key)
        {
            Match match = Regex.Match(text, $@"^    {key}: (.+)$", RegexOptions.Multiline);
            return match.Success ? match.Groups[1].Value.Trim() : null;
        }

        public Dictionary<string, string> Map(string key)
        {
            Match match = Regex.Match(text, $@"^    {key}:\s*$((?:\n      .*)+)", RegexOptions.Multiline);
            return match.Success
                ? Regex.Matches(match.Groups[1].Value, @"^      ([A-Za-z0-9_-]+): (.+)$", RegexOptions.Multiline).ToDictionary(static entry => entry.Groups[1].Value, static entry => entry.Groups[2].Value.Split(" #")[0].Trim(), StringComparer.Ordinal)
                : [];
        }
    }
}
