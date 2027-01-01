// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;

namespace PowerSharp.Bench.Tests;

/// <summary>T35.09.04, T35.09.05, FR-NFR-072, FR-NFR-073 and NFR-NFR-266: the budgets as numbers, the gate of a release and its pages.</summary>
[TestClass]
public sealed class ReleaseGateTests
{
    private const string Commit = "abc";
    private static readonly DateOnly s_today = new(2027, 1, 15);

    private static readonly PerfBudgets s_budgets = PerfBudgets.Parse("""
        { "version": 1, "budgets": [
          { "id": "NFR-NFR-001", "checks": [{ "benchmark": "load.S", "maxMs": 15 }] },
          { "id": "NFR-NFR-041", "checks": [{ "benchmark": "pdfa", "over": "pdf", "maxRatio": 1.2 }, { "benchmark": "pdfa", "over": "pdf", "maxMs": 3 }] },
          { "id": "NFR-NFR-051", "checks": [{ "benchmark": "shape", "measurement": "glyphs", "minPerSecond": 3000000 }] },
          { "id": "NFR-NFR-100", "checks": [{ "benchmark": "memory", "measurement": "heap", "max": 100, "maxPlus": { "xml": 3 } }] },
          { "id": "NFR-NFR-055", "checks": [{ "benchmark": "warm.x1000", "maxMs": 0.005, "per": 1000 }] },
          { "id": "NFR-NFR-140", "heldBy": "the size check" } ] }
        """);

    private static readonly string[] s_ids = [.. s_budgets.Budgets.Select(static budget => budget.Id)];

    private static BenchmarkResult Result(string id, double median, double p95 = 0, params (string Name, double Value)[] figures)
    {
        BenchmarkResult result = Fake.Result(id, [median]) with { MedianMs = median, P95Ms = p95 == 0 ? median : p95 };
        return result with
        {
            Environment = result.Environment with { Machine = "R1" },
            Measurements = figures.ToDictionary(static figure => figure.Name, static figure => figure.Value, StringComparer.Ordinal),
        };
    }

    private static BenchmarkResult[] Good()
    {
        return [Result("load.S", 15, 30), Result("pdf", 10), Result("pdfa", 12), Result("shape", 100, 0, ("glyphs", 300_000)), Result("memory", 1, 0, ("heap", 400), ("xml", 100)), Result("warm.x1000", 5)];
    }

    private static ReleaseGateOutcome Judge(IReadOnlyList<BenchmarkResult> results, params BudgetWaiver[] exceptions)
    {
        return ReleaseGate.Judge(s_budgets, s_ids, results, exceptions, Commit, s_today);
    }

    [TestMethod]
    public void EveryBudgetMet_Passes()
    {
        ReleaseGateOutcome outcome = Judge(Good());

        Assert.IsTrue(outcome.Passed, string.Join("\n", outcome.Problems));
        StringAssert.Contains(outcome.Notes, "Every budget of spec 35 is met.", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("load.S", 15.1, 15.1, "NFR-NFR-001")]
    [DataRow("load.S", 15, 30.1, "NFR-NFR-001")]
    [DataRow("pdfa", 12.1, 12.1, "NFR-NFR-041")]
    [DataRow("warm.x1000", 5.1, 5.1, "NFR-NFR-055")]
    public void MissedBudget_FailsUnlessTheOwnerAcceptedIt(string id, double median, double p95, string budget)
    {
        BenchmarkResult[] results = [.. Good().Select(result => result.Id == id ? result with { MedianMs = median, P95Ms = p95 } : result)];

        ReleaseGateOutcome refused = Judge(results);
        Assert.IsFalse(refused.Passed);
        StringAssert.StartsWith(refused.Problems.Single(), budget + " is not met: ", StringComparison.Ordinal);
        Assert.AreEqual("## Performance budgets\n\nThe performance gate did not pass:\n\n- " + refused.Problems.Single() + "\n", refused.Notes);

        ReleaseGateOutcome accepted = Judge(results, new BudgetWaiver(budget, "a known cost", "owner", s_today));
        Assert.IsTrue(accepted.Passed);
        StringAssert.Contains(accepted.Notes, "Accepted by owner: a known cost", StringComparison.Ordinal);
        Assert.DoesNotContain("Every budget", accepted.Notes);
        Assert.IsFalse(Judge(results, new BudgetWaiver(budget, "a known cost", "owner", s_today.AddDays(-1))).Passed);
    }

    [TestMethod]
    public void MissingFigure_Fails()
    {
        Assert.HasCount(1, Judge([.. Good().Where(static result => result.Id != "load.S")]).Problems);
        Assert.HasCount(1, Judge([.. Good().Select(static result => result.Id == "shape" ? result with { Measurements = null } : result)]).Problems);
        Assert.HasCount(1, Judge([.. Good().Select(static result => result.Id == "memory" ? Result("memory", 1, 0, ("heap", 401), ("xml", 100)) : result)]).Problems);
        Assert.HasCount(5, Judge([]).Problems);
    }

    [TestMethod]
    public void OtherComputerOrCommit_ProvesNothing()
    {
        StringAssert.Contains(Judge([.. Good().Select(static result => result with { Environment = result.Environment with { Machine = "R2" } })]).Problems.Single(), "computer 'R2'", StringComparison.Ordinal);
        StringAssert.Contains(Judge([.. Good().Select(static result => result with { CommitSha = "def" })]).Problems.Single(), "commit 'def'", StringComparison.Ordinal);
        StringAssert.Contains(ReleaseGate.Judge(s_budgets, [.. s_ids, "NFR-NFR-999"], Good(), [], Commit, s_today).Problems.Single(), "NFR-NFR-999 is not in", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Exceptions_NeedReasonApprovalAndDate()
    {
        Assert.AreEqual(new BudgetWaiver("NFR-NFR-004", "slow", "owner", new DateOnly(2027, 3, 31)), ReleaseGate.ReadExceptions("| Budget | Reason | Approved by | Until |\n|---|---|---|---|\n| NFR-NFR-004 | slow | owner | 2027-03-31 |\n").Single());
        foreach (string row in new[] { "| NFR-NFR-004 | slow | pending | 2027-03-31 |", "| NFR-NFR-004 | slow | | 2027-03-31 |", "| NFR-NFR-004 | | owner | 2027-03-31 |", "| NFR-NFR-004 | slow | owner | later |", "| NFR-NFR-004 | slow |" })
        {
            Assert.ThrowsExactly<FormatException>(() => ReleaseGate.ReadExceptions(row), row);
        }
    }

    [TestMethod]
    public void NativeBudgets_AreTheTimesAndSizesOfTheSpecification()
    {
        var budgets = PerfBudgets.Parse(File.ReadAllText(Repository("eng", "native-perf-budgets.json")));
        var targets = PerfBudgets.Parse(File.ReadAllText(Repository("eng", "native-perf-targets.json")));

        CollectionAssert.AreEqual(
            new[] { "NFR-NAT-001", "NFR-NAT-002", "NFR-NAT-003", "NFR-NAT-004", "NFR-NAT-005", "NFR-NAT-006" }, budgets.Budgets.Select(static budget => budget.Id).ToArray());
        string spec = File.ReadAllText(Repository("docs", "spec", "26-native-core.md"));
        Assert.IsTrue(budgets.Budgets.All(budget => spec.Contains($"| {budget.Id} |", StringComparison.Ordinal)));
        BudgetCheck least = budgets.Budgets[0].Checks.Single();
        BudgetCheck target = targets.Budgets.Single().Checks.Single();
        Assert.AreEqual(1 / 1.5, least.MaxRatio!.Value, 1e-4);
        Assert.AreEqual(1 / 2.5, target.MaxRatio!.Value, 1e-4);
        Assert.AreEqual(least.Benchmark, target.Benchmark);
        Assert.AreEqual(1 / 2.8, budgets.Budgets[1].Checks.Single().MaxRatio!.Value, 1e-4);

        // The gate takes the mean over all pairs with this ending, which these benchmarks must not change.
        Assert.IsFalse(budgets.Budgets.SelectMany(static budget => budget.Checks).Any(static check => check.Benchmark.EndsWith(".native", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow("22-ppt-binary-io.md", "NFR-PPT-", "NFR-PPT-001 NFR-PPT-002 NFR-PPT-003 NFR-PPT-004")]
    [DataRow("23-odp-io.md", "NFR-ODP-", "NFR-ODP-001 NFR-ODP-002 NFR-ODP-003 NFR-ODP-004")]
    [DataRow("34-convenience-apis.md", "NFR-LOW-", "NFR-LOW-001 NFR-LOW-003 NFR-LOW-004")]
    public void FormatBudgets_AreInTheSpecificationWithTheSameNumbers(string chapter, string prefix, string expected)
    {
        string[] lines = File.ReadAllLines(Repository("docs", "spec", chapter));
        PerfBudget[] budgets = [.. PerfBudgets.Parse(File.ReadAllText(Repository("eng", "format-perf-budgets.json"))).Budgets.Where(budget => budget.Id.StartsWith(prefix, StringComparison.Ordinal))];

        CollectionAssert.AreEqual(expected.Split(' '), budgets.Select(static budget => budget.Id).ToArray());
        foreach (PerfBudget budget in budgets)
        {
            string requirement = lines.Single(line => line.StartsWith($"| {budget.Id} |", StringComparison.Ordinal));
            foreach (BudgetCheck check in budget.Checks)
            {
                string[] limits =
                [
                    .. check.MaxMs is { } ms ? new[] { ms >= 1000 ? $"{(ms / 1000).ToString(CultureInfo.InvariantCulture)} s" : $"{ms.ToString(CultureInfo.InvariantCulture)} ms" } : [],
                    .. (check.MaxPlus ?? new Dictionary<string, double>()).Values.Select(static factor => factor.ToString(CultureInfo.InvariantCulture) + "×"),
                    .. check.Max is { } max and > 0 ? new[] { max >= 1048576 ? $"{max / 1048576} MB" : $"{max}%" } : [],
                ];
                Assert.IsNotEmpty(limits);
                Assert.IsTrue(limits.All(limit => requirement.Contains(limit, StringComparison.Ordinal)), $"{budget.Id}: {string.Join(", ", limits)}");
            }
        }
    }

    [TestMethod]
    public void ChartBudgets_AreThoseOfTheSpecification()
    {
        var budgets = PerfBudgets.Parse(File.ReadAllText(Repository("eng", "chart-perf-budgets.json")));

        CollectionAssert.AreEqual(
            Enumerable.Range(1, 10).Select(static number => string.Create(CultureInfo.InvariantCulture, $"NFR-CHM-{number:000}")).Append("NFR-CHR-011").ToArray(), budgets.Budgets.Select(static budget => budget.Id).ToArray());
        string spec = File.ReadAllText(Repository("docs", "spec", "16-charts-model-data.md")) + File.ReadAllText(Repository("docs", "spec", "17-charts-rendering.md"));
        Assert.IsTrue(budgets.Budgets.All(budget => spec.Contains($"| {budget.Id} |", StringComparison.Ordinal)));
        Assert.IsTrue(budgets.Budgets.All(static budget => budget.Checks.Count > 0 && budget.Open is null && budget.HeldBy is null));
        Assert.Contains("eng/chart-perf-budgets.json", File.ReadAllText(Repository(".github", "workflows", "perf-nightly.yml")), StringComparison.Ordinal);
    }

    [TestMethod]
    public void ChapterBudgets_AreInTheSpecificationAndComparedEveryNight()
    {
        var budgets = PerfBudgets.Parse(File.ReadAllText(Repository("eng", "chapter-perf-budgets.json")));
        string[] rows = [.. Directory.EnumerateFiles(Repository("docs", "spec"), "*.md").SelectMany(File.ReadLines).Where(static line => line.StartsWith("| ", StringComparison.Ordinal))];

        CollectionAssert.AllItemsAreUnique(budgets.Budgets.Select(static budget => budget.Id).ToArray());
        foreach (PerfBudget budget in budgets.Budgets)
        {
            string row = rows.Single(line => line.StartsWith($"| {budget.Id} |", StringComparison.Ordinal)).Replace("under 1 second", "under 1000 ms", StringComparison.Ordinal);
            string[] times = [.. budget.Checks.Where(static check => check.Per == 1 && !check.Benchmark.Contains(".x1", StringComparison.Ordinal)).Select(Milliseconds).OfType<double>().Select(TimeOf)];

            // The sizes and throughputs that the file turns into a time are in its description.
            Assert.IsTrue(
                budget.Id is "NFR-PKG-002" or "NFR-PKG-003" or "NFR-VBA-002" or "NFR-IMP-006" || times.All(time => row.Contains(time, StringComparison.Ordinal)),
                $"{budget.Id}: {string.Join(", ", times)}");
        }

        foreach (string workflow in (string[])["perf-nightly.yml", "nightly.yml"])
        {
            Assert.Contains("eng/chapter-perf-budgets.json", File.ReadAllText(Repository(".github", "workflows", workflow)), StringComparison.Ordinal);
        }

        static double? Milliseconds(BudgetCheck check)
        {
            return check.MaxMs ?? (check.Measurement == "milliseconds" ? check.Max : null);
        }

        static string TimeOf(double ms)
        {
            return ms >= 2000 ? string.Create(CultureInfo.InvariantCulture, $"{ms / 1000} s") : ms < 0.1 ? string.Create(CultureInfo.InvariantCulture, $"{ms * 1000:0.####} µs") : string.Create(CultureInfo.InvariantCulture, $"{ms} ms");
        }
    }

    [TestMethod]
    public void Judge_LimitOfAFigureAboveAnotherBenchmark_ComparesTheDifference()
    {
        var budgets = PerfBudgets.Parse("""{ "version": 1, "budgets": [{ "id": "NFR-SMA-001", "checks": [{ "benchmark": "with", "over": "without", "measurement": "bytes", "max": 10 }] }] }""");
        BenchmarkResult[] results = Good();
        BenchmarkResult without = results[0] with { Id = "without", Measurements = new Dictionary<string, double> { ["bytes"] = 90 } };

        BudgetOutcome met = BudgetJudge.Judge(budgets, [without, without with { Id = "with", Measurements = new Dictionary<string, double> { ["bytes"] = 100 } }]).Single();
        BudgetOutcome missed = BudgetJudge.Judge(budgets, [without, without with { Id = "with", Measurements = new Dictionary<string, double> { ["bytes"] = 101 } }]).Single();

        Assert.AreEqual(BudgetState.Met, met.State);
        Assert.AreEqual("bytes of with at most 10 above without", met.Limits.Single());
        Assert.AreEqual(BudgetState.Unmet, missed.State);
        Assert.AreEqual("11", missed.Measured.Single());
    }

    [TestMethod]
    public void RepositoryFiles_FitTheSpecification()
    {
        var budgets = PerfBudgets.Parse(File.ReadAllText(Repository("eng", "perf-budgets.json")));
        IReadOnlyList<string> required = BudgetCoverageCheck.BudgetIds(File.ReadAllText(Repository("docs", "spec", "35-nfr-performance.md")));

        CollectionAssert.AreEquivalent(required.ToArray(), budgets.Budgets.Select(static budget => budget.Id).ToArray());
        _ = ReleaseGate.ReadExceptions(File.ReadAllText(Repository("docs", "perf", "exceptions.md")));
        Assert.ThrowsExactly<JsonException>(() => PerfBudgets.Parse("""{ "version": 1, "budgets": [{ "id": "NFR-NFR-001" }] }"""));
        Assert.ThrowsExactly<JsonException>(() => PerfBudgets.Parse("""{ "version": 1, "budgets": [{ "id": "NFR-NFR-001", "checks": [{ "benchmark": "a" }] }] }"""));
        Assert.ThrowsExactly<JsonException>(() => PerfBudgets.Parse("""{ "version": 1, "budgets": [{ "id": "NFR-NFR-001", "checks": [{ "benchmark": "a", "max": 1 }] }] }"""));
    }

    [TestMethod]
    public void BudgetTable_ShowsLimitsAndValues()
    {
        BenchmarkResult[] results = Good();

        string table = TrendReport.BudgetTable(BudgetJudge.Judge(s_budgets, results.Skip(1)), "1.0.0", results[0].Environment);

        const string Expected = """
            # Budgets and measured values of 1.0.0

            Measured on R1: cpu, linux-x64, .NET 10.0.0. The rules are in [methodology.md](../methodology.md).

            | Budget | State | Limit | Measured |
            |---|---|---|---|
            | NFR-NFR-001 | **not met** | load.S at most 15 ms | load.S was not measured |
            | NFR-NFR-041 | met | pdfa at most 1.2 times pdf<br>pdfa at most 3 ms above pdf | 1.2 times<br>2 ms |
            | NFR-NFR-051 | met | shape at least 3,000,000 glyphs per second | 3,000,000 per second |
            | NFR-NFR-100 | met | heap of memory at most 3 × xml + 100 | 400 of 400 |
            | NFR-NFR-055 | met | warm.x1000 at most 0.005 ms | 0.005 ms, 95th percentile 0.005 ms |
            | NFR-NFR-140 | held by another check | see the specification | held by the size check |

            """;
        Assert.AreEqual(Expected.ReplaceLineEndings("\n"), table);
    }

    [TestMethod]
    public void Chart_IsAReproducibleSvgWithAnAxisFromZero()
    {
        DateTimeOffset start = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

        string svg = TrendReport.Chart("load.pptx.M", [(start, 40), (start.AddDays(1), 50), (start.AddDays(2), 45)]);

        var document = System.Xml.Linq.XDocument.Parse(svg);
        Assert.AreEqual("svg", document.Root!.Name.LocalName);
        StringAssert.Contains(svg, "points=\"56,44 342,12 628,28\"", StringComparison.Ordinal);
        StringAssert.Contains(svg, "3 runs from 2026-06-01 to 2026-06-03; the last median is 45 ms.", StringComparison.Ordinal);
        Assert.AreEqual(svg, TrendReport.Chart("load.pptx.M", [(start, 40), (start.AddDays(1), 50), (start.AddDays(2), 45)]));
        StringAssert.Contains(TrendReport.Chart("one", [(start, 3)]), "points=\"56,76\"", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Commands_GateAndReport()
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-gate").FullName;
        try
        {
            string results = Path.Combine(folder, "results.json");
            string budgets = Path.Combine(folder, "budgets.json");
            string notes = Path.Combine(folder, "notes.md");
            string spec = Path.Combine(folder, "spec.md");
            File.WriteAllText(results, ResultWriter.ToJson(Fake.Run(Result("load.S", 15))));
            File.WriteAllText(budgets, """{ "version": 1, "budgets": [{ "id": "NFR-NFR-001", "checks": [{ "benchmark": "load.S", "maxMs": 15 }] }] }""");
            File.WriteAllText(spec, "## 9. Requirements\n\n| NFR-NFR-001 | text | P1 | M7 | B |\n");
            string[] gate = ["release-gate", results, "--budgets", budgets, "--spec", spec, "--exceptions", Path.Combine(folder, "none.md"), "--out", notes, "--commit"];
            using StringWriter output = new();

            Assert.AreEqual(0, BenchmarkCli.Run([.. gate, Commit], new BenchmarkCatalog([]), output, output), output.ToString());
            StringAssert.Contains(File.ReadAllText(notes), "Every budget", StringComparison.Ordinal);
            Assert.AreEqual(1, BenchmarkCli.Run([.. gate, "other"], new BenchmarkCatalog([]), output, output));
            Assert.AreEqual(2, BenchmarkCli.Run(["release-gate", results], new BenchmarkCatalog([]), output, output));

            Assert.AreEqual(0, BenchmarkCli.Run(["release-report", results, "--budgets", budgets, "--version", "1.0.0", "--out", Path.Combine(folder, "pages")], new BenchmarkCatalog([]), output, output));
            StringAssert.Contains(File.ReadAllText(Path.Combine(folder, "pages", "budgets.md")), "| NFR-NFR-001 | met |", StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string Repository(params string[] path)
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        return Path.Combine([directory!.FullName, .. path]);
    }
}
