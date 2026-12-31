// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;

namespace PowerSharp.CorpusGen.Tests;

/// <summary>
/// The budgets that the benchmarks declare against the files with their numbers: a budget that <c>perf-nightly.yml</c> does not compare is measured for nothing.
/// </summary>
[TestClass]
public sealed partial class BudgetFileTests
{
    private static readonly BenchmarkDescriptor[] s_benchmarks = [.. HarnessCatalog.Create().Select(static benchmark => benchmark.Descriptor)];

    [TestMethod]
    public void Budgets_OfTheBenchmarks_AreComparedEveryNight()
    {
        Dictionary<string, PerfBudget> budgets = Compared();

        string[] missing =
        [
            .. s_benchmarks.SelectMany(static benchmark => benchmark.Budgets.Select(id => (Id: id, Benchmark: benchmark.Id)))
                .GroupBy(static declared => declared.Id, static declared => declared.Benchmark, StringComparer.Ordinal)
                .Where(declared => !budgets.TryGetValue(declared.Key, out PerfBudget? budget)
                    || (budget.HeldBy is null && !budget.Checks.Any(check => declared.Contains(check.Benchmark) || declared.Contains(check.Over))))
                .Select(static declared => $"{declared.Key}: {string.Join(", ", declared)}")
                .Order(StringComparer.Ordinal),
        ];

        Assert.IsEmpty(missing, "Budgets of benchmarks that no file of eng compares: " + string.Join("; ", missing));
    }

    [TestMethod]
    public void Checks_NameBenchmarksThatExist()
    {
        var known = s_benchmarks.Select(static benchmark => benchmark.Id).ToHashSet(StringComparer.Ordinal);

        // The benchmarks of the native core need its library, and those of the vectors a processor that has their width. The startup command measures a process.
        string[] unknown =
        [
            .. Compared().Values.SelectMany(static budget => budget.Checks)
                .SelectMany(static check => new[] { check.Benchmark, check.Over })
                .OfType<string>()
                .Where(id => !known.Contains(id) && !id.StartsWith("native.", StringComparison.Ordinal) && !id.StartsWith("startup.", StringComparison.Ordinal) && !VectorKernel().IsMatch(id))
                .Distinct(StringComparer.Ordinal),
        ];

        Assert.IsEmpty(unknown, "Benchmarks that do not exist: " + string.Join(", ", unknown));
    }

    [GeneratedRegex("^raster\\.kernel\\..+\\.(256|512)\\.x1000$")]
    private static partial Regex VectorKernel();

    [GeneratedRegex("eng/[a-z-]*perf-budgets\\.json")]
    private static partial Regex BudgetFile();

    // The budgets of the files that the workflow names, and of the one that the command reads without a name.
    private static Dictionary<string, PerfBudget> Compared()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "PowerSharp.slnx")))
        {
            root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("The repository was not found.");
        }

        string workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "perf-nightly.yml"));
        return BudgetFile().Matches(workflow).Select(static match => match.Value).Append(PerfBudgets.DefaultPath).Distinct(StringComparer.Ordinal)
            .SelectMany(file => PerfBudgets.Parse(File.ReadAllText(Path.Combine(root, file))).Budgets)
            .ToDictionary(static budget => budget.Id, StringComparer.Ordinal);
    }
}
