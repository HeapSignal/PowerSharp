// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Bench;

/// <summary>One figure that a budget sets for a benchmark. Every limit that is given has to hold.</summary>
/// <param name="Benchmark">The benchmark.</param>
public sealed record BudgetCheck(string Benchmark)
{
    /// <summary>The operations that one run of the benchmark does; its times are divided by it.</summary>
    /// <remarks>Not <c>init</c>: the generated reader would then set it to 0 when the file does not give it.</remarks>
    public double Per { get; set; } = 1;

    /// <summary>The largest median in milliseconds. The 95th percentile may be twice that (docs/perf/methodology.md), but not of a difference.</summary>
    public double? MaxMs { get; init; }

    /// <summary>Another benchmark. <see cref="MaxMs"/> then limits what the median is above that one, <see cref="Max"/> without a quotient what the figure is above it, and <see cref="MaxRatio"/> and <see cref="MinRatio"/> their quotient.</summary>
    public string? Over { get; init; }

    /// <summary>The largest quotient of the figure and that of <see cref="Over"/>.</summary>
    public double? MaxRatio { get; init; }

    /// <summary>The smallest quotient of the figure and that of <see cref="Over"/>.</summary>
    public double? MinRatio { get; init; }

    /// <summary>A figure other than the median: a name of <see cref="BenchmarkResult.Measurements"/>, <c>peakManagedBytes</c> or <c>allocatedBytesPerOp</c>.</summary>
    public string? Measurement { get; init; }

    /// <summary>The largest value of <see cref="Measurement"/>.</summary>
    public double? Max { get; init; }

    /// <summary>What other measurements add to <see cref="Max"/>: their value times the factor.</summary>
    public IReadOnlyDictionary<string, double>? MaxPlus { get; init; }

    /// <summary>The smallest value of <see cref="Measurement"/>.</summary>
    public double? Min { get; init; }

    /// <summary>The smallest number of what <see cref="Measurement"/> counts in a second of the median.</summary>
    public double? MinPerSecond { get; init; }
}

/// <summary>A budget of spec 35 section 9: what the harness checks, or what else holds it.</summary>
/// <param name="Id">The requirement.</param>
public sealed record PerfBudget(string Id)
{
    /// <summary>The checks of the benchmarks.</summary>
    public IReadOnlyList<BudgetCheck> Checks { get; set; } = [];

    /// <summary>The job or test that holds the part of the budget that the harness does not measure.</summary>
    public string? HeldBy { get; init; }

    /// <summary>What of the budget nothing measures yet. A budget with such a part is not met.</summary>
    public string? Open { get; init; }
}

/// <summary>The file <c>eng/perf-budgets.json</c>: the budgets of spec 35 section 9 as numbers.</summary>
public sealed record PerfBudgets(int Version, IReadOnlyList<PerfBudget> Budgets)
{
    /// <summary>The path of the file below the root of the repository.</summary>
    public const string DefaultPath = "eng/perf-budgets.json";

    /// <summary>What the fields mean, for the reader of the file.</summary>
    public IReadOnlyList<string> Format { get; set; } = [];

    /// <exception cref="JsonException">The text is no such file, or a budget has neither a check nor a holder nor an open part.</exception>
    public static PerfBudgets Parse(string json)
    {
        PerfBudgets budgets = JsonSerializer.Deserialize(json, PerfBudgetsJsonContext.Default.PerfBudgets) ?? throw new JsonException("the budgets are empty");
        foreach (PerfBudget budget in budgets.Budgets)
        {
            if (budget.Checks.Count == 0 && budget.HeldBy is null && budget.Open is null)
            {
                throw new JsonException($"{budget.Id} has no check");
            }

            foreach (BudgetCheck check in budget.Checks)
            {
                bool relative = check.MaxRatio is not null || check.MinRatio is not null;
                bool figure = check.Max is not null || check.Min is not null || check.MinPerSecond is not null;
                if ((check.MaxMs is null && !relative && !figure) || (relative && check.Over is null) || (figure && check.Measurement is null))
                {
                    throw new JsonException($"the check of {check.Benchmark} for {budget.Id} has no limit, or lacks what the limit is of");
                }
            }
        }

        return budgets;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(PerfBudgets))]
internal sealed partial class PerfBudgetsJsonContext : JsonSerializerContext
{
}

/// <summary>How a budget fares.</summary>
public enum BudgetState
{
    /// <summary>Every figure is within its limit.</summary>
    Met,

    /// <summary>Another job or test holds the budget, and it has to pass for a release.</summary>
    HeldElsewhere,

    /// <summary>A figure is outside, is missing, or nothing measures it.</summary>
    Unmet,
}

/// <summary>One row of the table of budgets and measured values.</summary>
/// <param name="Id">The requirement.</param>
/// <param name="State">How it fares.</param>
/// <param name="Limits">The limits, one for each check.</param>
/// <param name="Measured">The measured values, or why there is none.</param>
public sealed record BudgetOutcome(string Id, BudgetState State, IReadOnlyList<string> Limits, IReadOnlyList<string> Measured)
{
    /// <summary>Whether a figure was measured and is outside its limit. A budget can also be unmet because a figure is missing.</summary>
    public bool IsExceeded { get; init; }
}

/// <summary>Compares results with the budgets.</summary>
public static class BudgetJudge
{
    /// <summary>The outcome of every budget, in the order of the file.</summary>
    public static IReadOnlyList<BudgetOutcome> Judge(PerfBudgets budgets, IEnumerable<BenchmarkResult> results)
    {
        ArgumentNullException.ThrowIfNull(budgets);
        ArgumentNullException.ThrowIfNull(results);
        Dictionary<string, BenchmarkResult> byId = new(StringComparer.Ordinal);
        foreach (BenchmarkResult result in results)
        {
            byId[result.Id] = result;
        }

        List<BudgetOutcome> outcomes = [];
        foreach (PerfBudget budget in budgets.Budgets)
        {
            List<string> limits = [];
            List<string> measured = [];
            bool met = budget.Open is null;
            bool exceeded = false;
            foreach (BudgetCheck check in budget.Checks)
            {
                (bool holds, bool outside, string limit, string value) = Judge(check, byId);
                met &= holds;
                exceeded |= outside;
                limits.Add(limit);
                measured.Add(value);
            }

            if (budget.HeldBy is not null)
            {
                limits.Add("see the specification");
                measured.Add("held by " + budget.HeldBy);
            }

            if (budget.Open is not null)
            {
                limits.Add("see the specification");
                measured.Add("not measured: " + budget.Open);
            }

            outcomes.Add(new BudgetOutcome(budget.Id, !met ? BudgetState.Unmet : budget.Checks.Count == 0 ? BudgetState.HeldElsewhere : BudgetState.Met, limits, measured) { IsExceeded = exceeded });
        }

        return outcomes;
    }

    private static (bool Holds, bool IsOutside, string Limit, string Measured) Judge(BudgetCheck check, Dictionary<string, BenchmarkResult> results)
    {
        List<string> limits = [];
        List<string> values = [];
        bool holds = true;
        bool outside = false;
        BenchmarkResult? result = results.GetValueOrDefault(check.Benchmark);
        BenchmarkResult? over = check.Over is null ? null : results.GetValueOrDefault(check.Over);
        string? missing = result is null ? $"{check.Benchmark} was not measured" : check.Over is not null && over is null ? $"{check.Over} was not measured" : null;

        // What the benchmark adds to another one is limited, except where the other one gives a quotient.
        bool relative = check.Over is not null && check.MaxRatio is null && check.MinRatio is null;

        void Limit(string limit, Func<(bool Holds, string Value)?> judge)
        {
            limits.Add(limit);
            if (missing is not null)
            {
                holds = false;
                return;
            }

            if (judge() is { } judged)
            {
                holds &= judged.Holds;
                outside |= !judged.Holds;
                values.Add(judged.Value);
            }
            else
            {
                holds = false;
                values.Add($"{check.Benchmark} has no figure {check.Measurement}");
            }
        }

        if (check.MaxMs is { } maxMs)
        {
            Limit(over is null && check.Over is null ? $"{check.Benchmark} at most {Number(maxMs)} ms" : $"{check.Benchmark} at most {Number(maxMs)} ms above {check.Over}", () =>
            {
                if (over is not null)
                {
                    double added = (result!.MedianMs - over.MedianMs) / check.Per;
                    return (added <= maxMs, $"{Number(added)} ms");
                }

                double median = result!.MedianMs / check.Per;
                double p95 = result.P95Ms / check.Per;
                return (median <= maxMs && p95 <= 2 * maxMs, $"{Number(median)} ms, 95th percentile {Number(p95)} ms");
            });
        }

        if (check.MaxRatio is { } maxRatio)
        {
            Limit($"{check.Benchmark} at most {Number(maxRatio)} times {check.Over}", () => Ratio() is { } ratio ? (ratio <= maxRatio, $"{Number(ratio)} times") : null);
        }

        if (check.MinRatio is { } minRatio)
        {
            Limit($"{check.Benchmark} at least {Number(minRatio)} times {check.Over}", () => Ratio() is { } ratio ? (ratio >= minRatio, $"{Number(ratio)} times") : null);
        }

        if (check.Max is not null || check.MaxPlus is not null)
        {
            string sum = string.Join(" + ", (check.MaxPlus ?? new Dictionary<string, double>()).OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"{Number(pair.Value)} × {pair.Key}").Append(Number(check.Max ?? 0)));
            Limit($"{check.Measurement} of {check.Benchmark} at most {sum}{(relative ? " above " + check.Over : string.Empty)}", () =>
            {
                double limit = check.Max ?? 0;
                foreach ((string name, double factor) in check.MaxPlus ?? new Dictionary<string, double>())
                {
                    if (Figure(result!, name) is not { } part)
                    {
                        return null;
                    }

                    limit += part * factor;
                }

                return Added() is { } value ? (value <= limit, $"{Number(value)}{(check.MaxPlus is null ? string.Empty : $" of {Number(limit)}")}") : null;
            });
        }

        if (check.Min is { } min)
        {
            Limit($"{check.Measurement} of {check.Benchmark} at least {Number(min)}", () => Figure(result!, check.Measurement) is { } value ? (value >= min, Number(value)) : null);
        }

        if (check.MinPerSecond is { } minPerSecond)
        {
            Limit($"{check.Benchmark} at least {Number(minPerSecond)} {check.Measurement} per second", () =>
                Figure(result!, check.Measurement) is { } count ? (count / result!.MedianMs * 1000 >= minPerSecond, $"{Number(count / result.MedianMs * 1000)} per second") : null);
        }

        return (holds, outside, string.Join("; ", limits), missing ?? string.Join("; ", values));

        double? Added()
        {
            return !relative ? Figure(result!, check.Measurement) : Figure(result!, check.Measurement) is { } value && Figure(over!, check.Measurement) is { } other ? value - other : null;
        }

        double? Ratio()
        {
            return Figure(result!, check.Measurement) is { } value && Figure(over!, check.Measurement) is { } other ? value / other : null;
        }
    }

    private static double? Figure(BenchmarkResult result, string? name)
    {
        return name switch
        {
            null => result.MedianMs,
            "peakManagedBytes" => result.PeakManagedBytes,
            "allocatedBytesPerOp" => result.AllocatedBytesPerOp,
            _ => result.Measurements is { } measurements && measurements.TryGetValue(name, out double value) ? value : null,
        };
    }

    private static string Number(double value)
    {
        return value.ToString(Math.Abs(value) >= 1000 ? "#,##0" : "0.####", CultureInfo.InvariantCulture);
    }
}
