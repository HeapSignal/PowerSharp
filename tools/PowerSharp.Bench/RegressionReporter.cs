// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace PowerSharp.Bench;

/// <summary>A benchmark that has been slower for several nights: the text of its issue, which <c>eng/ci/perf-issues.sh</c> opens once.</summary>
/// <param name="Id">The benchmark.</param>
/// <param name="Title">The title of the issue, the same every night.</param>
/// <param name="Body">The trend and the commits that may have caused it, in Markdown.</param>
public sealed record RegressionIssue(string Id, string Title, string Body);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true, NewLine = "\n")]
[JsonSerializable(typeof(IReadOnlyList<RegressionIssue>))]
internal sealed partial class RegressionJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Finds the benchmarks that are more than 5% slower in each of the last three nights than in the last night before them (FR-NFR-071, T35.09.03). One slow night is noise of
/// the computer; three in a row are a change of the code. The night before the three stays the reference, so a benchmark is reported in the night in which it is slow for the
/// third time and as long as the store has no newer reference.
/// </summary>
public static class RegressionReporter
{
    /// <summary>The nights in a row that make a regression.</summary>
    public const int Nights = 3;

    /// <summary>What the median may grow.</summary>
    public const double Threshold = 0.05;

    /// <summary>How many nights the table of an issue shows.</summary>
    private const int Shown = 14;

    /// <summary>The issues for the runs of one computer.</summary>
    /// <param name="records">Its runs, oldest first (<see cref="TrendStore.Read"/>). Only those of the main branch count, and of a day only the last one.</param>
    /// <param name="commits">The commits after the first and up to the second one, newest first, one line each; for the list of suspects.</param>
    public static IReadOnlyList<RegressionIssue> Find(IReadOnlyList<TrendRecord> records, Func<string, string, IReadOnlyList<string>> commits)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(commits);
        TrendRecord[] nights = [.. records.Where(static record => record.Branch == TrendStore.MainBranch).GroupBy(static record => record.Timestamp.UtcDateTime.Date).Select(static day => day.Last())];
        SortedDictionary<string, List<(TrendRecord Night, BenchmarkResult Result)>> trends = new(StringComparer.Ordinal);
        foreach (TrendRecord night in nights)
        {
            foreach (BenchmarkResult result in night.Run.Results)
            {
                if (!trends.TryGetValue(result.Id, out List<(TrendRecord, BenchmarkResult)>? trend))
                {
                    trends[result.Id] = trend = [];
                }

                trend.Add((night, result));
            }
        }

        List<RegressionIssue> issues = [];
        foreach ((string id, List<(TrendRecord Night, BenchmarkResult Result)> trend) in trends)
        {
            // A benchmark that is gone, or did not run last night, has nothing to report.
            if (trend.Count <= Nights || trend[^1].Night != nights[^1])
            {
                continue;
            }

            (TrendRecord Night, BenchmarkResult Result) reference = trend[^(Nights + 1)];
            if (trend.TakeLast(Nights).All(night => IsSlower(reference.Result, night.Result)))
            {
                issues.Add(new RegressionIssue(id, $"[perf] {id} is slower", Body(id, trend, reference, trend[^Nights].Night, commits)));
            }
        }

        return issues;
    }

    private static bool IsSlower(BenchmarkResult reference, BenchmarkResult now)
    {
        IReadOnlyList<ComparisonEntry> entries = Comparer.Compare(new BenchmarkRun(BenchmarkRun.CurrentSchemaVersion, [reference]), new BenchmarkRun(BenchmarkRun.CurrentSchemaVersion, [now]), Threshold, double.PositiveInfinity);
        return entries is [{ Verdict: ComparisonVerdict.Regression }];
    }

    private static string Body(string id, List<(TrendRecord Night, BenchmarkResult Result)> trend, (TrendRecord Night, BenchmarkResult Result) reference, TrendRecord first, Func<string, string, IReadOnlyList<string>> commits)
    {
        StringBuilder body = new();
        double ratio = trend[^1].Result.MedianMs / reference.Result.MedianMs;
        body.Append(CultureInfo.InvariantCulture, $"The benchmark `{id}` has been more than {Threshold:P0} slower for {Nights} nights in a row on `{first.Computer}`. The last median is {(ratio - 1) * 100:0.#}% above that of the reference (FR-NFR-071).\n\n");
        body.Append("| Night | Commit | Median ms | Against the reference |\n|---|---|---:|---:|\n");
        foreach ((TrendRecord night, BenchmarkResult result) in trend.TakeLast(Shown))
        {
            string against = night == reference.Night ? "reference" : string.Create(CultureInfo.InvariantCulture, $"{((result.MedianMs / reference.Result.MedianMs) - 1) * 100:+0.#;-0.#;0}%");
            body.Append(CultureInfo.InvariantCulture, $"| {night.Timestamp.UtcDateTime:yyyy-MM-dd} | {night.Commit} | {result.MedianMs:0.####} | {against} |\n");
        }

        body.Append("\nCommits between the reference and the first slow night:\n\n");
        IReadOnlyList<string> suspects = commits(reference.Night.Commit, first.Commit);
        // The subject of a commit is text of a contributor: inside a code block it mentions nobody and is no markup.
        body.Append(suspects.Count == 0 ? "None could be listed.\n" : "```text\n" + string.Concat(suspects.Select(static line => line.Replace("```", "'''", StringComparison.Ordinal) + "\n")) + "```\n");
        return body.ToString();
    }
}
