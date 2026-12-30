// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;

namespace PowerSharp.Bench;

/// <summary>The commands of the harness for the nightly report and for a release: <c>regressions</c>, <c>release-gate</c>, <c>release-report</c>, <c>publish-run</c> and <c>native-gate</c>.</summary>
internal static class ReleaseCommands
{
    public const string Usage =
        "  regressions         --store folder --out issues.json\n"
        + "  release-gate <results.json>...   --commit sha [--budgets eng/perf-budgets.json] [--exceptions docs/perf/exceptions.md] [--date yyyy-mm-dd] [--out notes.md]\n"
        + "  release-report <results.json>... --version v --out folder [--store folder] [--budgets eng/perf-budgets.json]\n"
        + "  publish-run <results.json>...    --branch main [--store docs/perf/runs]\n"
        + "  native-gate <folder with <rid>/results.json> --evidence folder --version v --commit sha --rid r... [--report docs/perf/native-gate.md] [--defaults NativeDefaults.g.cs] [--repository folder]\n";

    /// <summary>The options of these commands, each with a value.</summary>
    public static readonly IReadOnlySet<string> Options = new HashSet<string>(StringComparer.Ordinal) { "--commit", "--budgets", "--exceptions", "--date", "--version", "--evidence", "--rid", "--report", "--defaults", "--repository" };

    private static readonly string[] s_names = ["regressions", "release-gate", "release-report", "publish-run", "native-gate"];

    public static bool Has(string command)
    {
        return s_names.Contains(command, StringComparer.Ordinal);
    }

    public static int Run(IReadOnlyList<string> words, IReadOnlyDictionary<string, List<string>> options, TextWriter output, TextWriter error)
    {
        string? Value(string name)
        {
            return options.TryGetValue(name, out List<string>? values) && values[^1].Length > 0 ? values[^1] : null;
        }

        string Need(string name)
        {
            return Value(name) ?? throw new ArgumentException($"{words[0]} needs {name}");
        }

        try
        {
            return words[0] switch
            {
                "regressions" => Regressions(Need("--store"), Need("--out"), output),
                "release-gate" => Gate(words, Need("--commit"), Value, output),
                "publish-run" => Publish(words, Need("--branch"), Value("--store") ?? PublishedRuns.DefaultFolder, output),
                "release-report" => Report(words, Need("--version"), Need("--out"), Value, output),
                _ => Native(words, Need("--evidence"), Need("--version"), Need("--commit"), options.TryGetValue("--rid", out List<string>? rids) ? rids : throw new ArgumentException("native-gate needs --rid"), Value, output),
            };
        }
        catch (Exception exception) when (exception is IOException or JsonException or ArgumentException or FormatException or InvalidOperationException)
        {
            error.WriteLine($"powersharp-bench: {exception.Message}");
            return 2;
        }
    }

    private static int Regressions(string store, string file, TextWriter output)
    {
        List<RegressionIssue> issues = [];
        if (Directory.Exists(store))
        {
            foreach (string computer in Directory.EnumerateDirectories(store).Select(static folder => Path.GetFileName(folder)).Order(StringComparer.Ordinal))
            {
                issues.AddRange(RegressionReporter.Find(new TrendStore(store).Read(computer), Commits));
            }
        }

        File.WriteAllText(file, JsonSerializer.Serialize(issues, RegressionJsonContext.Default.IReadOnlyListRegressionIssue) + "\n");
        foreach (RegressionIssue issue in issues)
        {
            output.WriteLine(issue.Title);
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{issues.Count} benchmarks were slower for {RegressionReporter.Nights} nights"));
        return 0;
    }

    /// <summary>The commits of <c>git log</c>; none when Git does not know them, as in a checkout without history.</summary>
    private static string[] Commits(string from, string to)
    {
        (int exitCode, string text) = GitCommand.Run(".", ["log", "--format=%h %s", "--max-count=50", from + ".." + to]);
        return exitCode == 0 ? text.Split('\n', StringSplitOptions.RemoveEmptyEntries) : [];
    }

    private static List<BenchmarkResult> Results(IReadOnlyList<string> words)
    {
        return words.Count < 2
            ? throw new ArgumentException($"{words[0]} needs a file with results")
            : [.. words.Skip(1).SelectMany(static file => ResultWriter.FromJson(File.ReadAllText(file)).Results)];
    }

    private static int Gate(IReadOnlyList<string> words, string commit, Func<string, string?> value, TextWriter output)
    {
        string exceptions = value("--exceptions") ?? ReleaseGate.ExceptionsPath;
        DateOnly today = value("--date") is { } date ? DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture) : DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime);
        ReleaseGateOutcome outcome = ReleaseGate.Judge(
            PerfBudgets.Parse(File.ReadAllText(value("--budgets") ?? PerfBudgets.DefaultPath)),
            BudgetCoverageCheck.BudgetIds(File.ReadAllText(value("--spec") ?? "docs/spec/35-nfr-performance.md")),
            Results(words),
            File.Exists(exceptions) ? ReleaseGate.ReadExceptions(File.ReadAllText(exceptions)) : [],
            commit,
            today);
        foreach (string problem in outcome.Problems)
        {
            output.WriteLine($"::error::{problem}");
        }

        output.WriteLine(outcome.Passed ? "release gate passed" : string.Create(CultureInfo.InvariantCulture, $"release gate failed: {outcome.Problems.Count} problems"));
        if (value("--out") is { } notes)
        {
            File.WriteAllText(notes, outcome.Notes);
        }

        return outcome.Passed ? 0 : 1;
    }

    private static int Report(IReadOnlyList<string> words, string version, string folder, Func<string, string?> value, TextWriter output)
    {
        List<BenchmarkResult> results = Results(words);
        Directory.CreateDirectory(folder);
        IReadOnlyList<BudgetOutcome> outcomes = BudgetJudge.Judge(PerfBudgets.Parse(File.ReadAllText(value("--budgets") ?? PerfBudgets.DefaultPath)), results);
        File.WriteAllText(Path.Combine(folder, "budgets.md"), TrendReport.BudgetTable(outcomes, version, results.Count == 0 ? null : results[0].Environment));
        int charts = 0;
        if (value("--store") is { } store && results.Count > 0)
        {
            string computer = TrendStore.ComputerOf(results[0].Environment);
            SortedDictionary<string, IReadOnlyList<(DateTimeOffset Time, double MedianMs)>> trends = TrendReport.Trends(new TrendStore(store).Read(computer));
            File.WriteAllText(Path.Combine(folder, "trends.md"), TrendReport.TrendPage(trends.Keys, computer));
            foreach ((string id, IReadOnlyList<(DateTimeOffset Time, double MedianMs)> points) in trends)
            {
                File.WriteAllText(Path.Combine(folder, id + ".svg"), TrendReport.Chart(id, points));
                charts++;
            }
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"wrote {outcomes.Count} budgets and {charts} charts to {folder}"));
        return 0;
    }

    private static int Publish(IReadOnlyList<string> words, string branch, string folder, TextWriter output)
    {
        output.WriteLine("wrote " + PublishedRuns.Add(folder, new BenchmarkRun(BenchmarkRun.CurrentSchemaVersion, Results(words)), branch));
        return 0;
    }

    private static int Native(IReadOnlyList<string> words, string evidence, string version, string commit, List<string> rids, Func<string, string?> value, TextWriter output)
    {
        if (words.Count != 2)
        {
            throw new ArgumentException("native-gate needs the folder with the results");
        }

        string defaults = value("--defaults") ?? "src/PowerSharp.Rendering.Native/NativeDefaults.g.cs";
        IReadOnlyDictionary<string, ulong> before = File.Exists(defaults) ? NativeGate.EnabledRids(File.ReadAllText(defaults)) : new Dictionary<string, ulong>();
        List<NativeGateDecision> decisions = [];
        string? stale = NativeSourceAge.Problem(value("--repository") ?? ".", commit);
        // A RID that is enabled now and not asked for would silently keep a decision that nobody checked.
        foreach (string rid in rids.Union(before.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            string file = Path.Combine(words[1], rid, "results.json");
            IReadOnlyList<BenchmarkResult> results = File.Exists(file) ? ResultWriter.FromJson(File.ReadAllText(file)).Results : [];
            if (results.FirstOrDefault(result => result.CommitSha != commit) is { } other)
            {
                throw new ArgumentException($"{file} is of commit {other.CommitSha} and not of {commit}");
            }

            NativeGateDecision decision = NativeGate.Decide(rid, results, NativeGateEvidence.Read(evidence, rid), before.ContainsKey(rid), stale);
            decisions.Add(decision);
            output.WriteLine($"{rid}: {(decision.Enabled ? "on by default" : "opt-in: " + string.Join("; ", decision.Problems))}");
        }

        File.WriteAllText(value("--report") ?? "docs/perf/native-gate.md", NativeGate.Report(decisions, version, commit));
        File.WriteAllText(defaults, NativeGate.DefaultsSource(decisions));

        // The release is built from what is committed: a decision that differs from it has to be committed first.
        string[] changed = [.. decisions.Where(decision => decision.Enabled != decision.WasEnabled || (decision.Enabled && before[decision.Rid] != decision.CpuFeatures)).Select(static decision => decision.Rid)];
        foreach (string rid in changed)
        {
            output.WriteLine($"::error::The default of {rid} changes. Commit {defaults} and the report, and tag again.");
        }

        return changed.Length == 0 ? 0 : 1;
    }
}
