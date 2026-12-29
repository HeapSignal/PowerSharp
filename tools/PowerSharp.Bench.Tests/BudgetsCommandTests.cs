// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench.Tests;

/// <summary>The command <c>budgets</c>: a run against the numbers of the budgets (FR-NFR-001), as far as the run has their benchmarks.</summary>
[TestClass]
public sealed class BudgetsCommandTests
{
    [TestMethod]
    [DataRow(9, 1, "1 of 2 budgets with a benchmark in this run are met.")]
    [DataRow(10, 0, "2 of 2 budgets with a benchmark in this run are met.")]
    public void Budgets_JudgesWhatTheRunHas(int secondLimit, int expected, string summary)
    {
        string budgets = $$"""
            { "version": 1, "budgets": [
              { "id": "NFR-X-001", "checks": [{ "benchmark": "load", "maxMs": 10 }, { "benchmark": "save", "maxMs": 1 }] },
              { "id": "NFR-X-002", "checks": [{ "benchmark": "load", "maxMs": {{secondLimit}} }], "open": "the rest" },
              { "id": "NFR-X-003", "checks": [{ "benchmark": "load", "over": "save", "maxRatio": 1 }] },
              { "id": "NFR-X-004", "open": "nothing measures it" } ] }
            """;

        (int exitCode, string output) = Judge(budgets);

        Assert.AreEqual(expected, exitCode);
        Assert.Contains("| NFR-X-001 | load at most 10 ms | 10 ms, 95th percentile 10 ms | met |", output);
        Assert.Contains(summary, output);
        Assert.DoesNotContain("save", output);
        Assert.DoesNotContain("NFR-X-004", output);
    }

    [TestMethod]
    public void Budgets_OfADamagedFile_IsAUsageError()
    {
        Assert.AreEqual(2, Judge("""{ "version": 1, "budgets": [{ "id": "NFR-X-001" }] }""").ExitCode);
    }

    private static (int ExitCode, string Output) Judge(string budgets)
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-budgets-").FullName;
        try
        {
            string results = Path.Combine(folder, "results.json");
            string file = Path.Combine(folder, "budgets.json");
            File.WriteAllText(results, ResultWriter.ToJson(Fake.Run(Fake.Result("load", [10, 10, 10]))));
            File.WriteAllText(file, budgets);
            using StringWriter output = new();
            return (BenchmarkCli.Run(["budgets", results, "--budgets", file], new BenchmarkCatalog([]), output, TextWriter.Null), output.ToString());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
