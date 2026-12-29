// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Bench;

/// <summary>
/// The pages of a release about its speed (FR-NFR-073, NFR-NFR-266, T35.09.05): the table of budgets and measured values, and for each benchmark a chart of its median over
/// time as SVG. The same store gives the same bytes, and the pages need no script.
/// </summary>
public static class TrendReport
{
    private const int Width = 640;
    private const int Height = 200;
    private const int Left = 56;
    private const int Right = 12;
    private const int Top = 12;
    private const int Bottom = 28;

    /// <summary>The table of the budgets of spec 35 and what was measured, in Markdown.</summary>
    /// <param name="outcomes">The budgets, <see cref="BudgetJudge.Judge(PerfBudgets, IEnumerable{BenchmarkResult})"/>.</param>
    /// <param name="version">The version of the release.</param>
    /// <param name="environment">The computer of the results, or <see langword="null"/> without results.</param>
    public static string BudgetTable(IReadOnlyList<BudgetOutcome> outcomes, string version, EnvironmentInfo? environment)
    {
        ArgumentNullException.ThrowIfNull(outcomes);
        StringBuilder text = new();
        text.Append(CultureInfo.InvariantCulture, $"# Budgets and measured values of {version}\n\n");
        text.Append(environment is null
            ? "Nothing was measured for this release.\n\n"
            : string.Create(CultureInfo.InvariantCulture, $"Measured on {environment.Machine}: {environment.Cpu}, {environment.Rid}, .NET {environment.DotNetVersion}. The rules are in [methodology.md](../methodology.md).\n\n"));
        text.Append("| Budget | State | Limit | Measured |\n|---|---|---|---|\n");
        foreach (BudgetOutcome outcome in outcomes)
        {
            string state = outcome.State switch { BudgetState.Met => "met", BudgetState.HeldElsewhere => "held by another check", _ => "**not met**" };
            text.Append(CultureInfo.InvariantCulture, $"| {outcome.Id} | {state} | {string.Join("<br>", outcome.Limits)} | {string.Join("<br>", outcome.Measured)} |\n");
        }

        return text.ToString();
    }

    /// <summary>The page with the chart of every benchmark of a computer, in Markdown; the pictures are beside it.</summary>
    /// <param name="ids">The benchmarks.</param>
    /// <param name="computer">The computer, <see cref="TrendStore.ComputerOf"/>.</param>
    public static string TrendPage(IEnumerable<string> ids, string computer)
    {
        ArgumentNullException.ThrowIfNull(ids);
        StringBuilder text = new();
        text.Append(CultureInfo.InvariantCulture, $"# Trends on {computer}\n\nThe median time of each benchmark on the main branch, one point for each run.\n");
        foreach (string id in ids)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n## {id}\n\n![Median time of {id} over time]({id}.svg)\n");
        }

        return text.ToString();
    }

    /// <summary>The runs of every benchmark of the main branch, by ID.</summary>
    public static SortedDictionary<string, IReadOnlyList<(DateTimeOffset Time, double MedianMs)>> Trends(IEnumerable<TrendRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        SortedDictionary<string, IReadOnlyList<(DateTimeOffset, double)>> trends = new(StringComparer.Ordinal);
        foreach (IGrouping<string, (DateTimeOffset, double)> group in records.Where(static record => record.Branch == TrendStore.MainBranch)
            .SelectMany(static record => record.Run.Results.Select(result => (result.Id, Point: (record.Timestamp, result.MedianMs)))).GroupBy(static entry => entry.Id, static entry => entry.Point, StringComparer.Ordinal))
        {
            trends[group.Key] = [.. group];
        }

        return trends;
    }

    /// <summary>A line chart. The axis begins at zero, so that a small change looks small.</summary>
    /// <param name="id">The benchmark, for the description of the picture.</param>
    /// <param name="points">The runs, oldest first.</param>
    public static string Chart(string id, IReadOnlyList<(DateTimeOffset Time, double MedianMs)> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentOutOfRangeException.ThrowIfZero(points.Count);
        double top = Ceiling(points.Max(static point => point.MedianMs));
        long first = points[0].Time.ToUnixTimeSeconds();
        long span = Math.Max(1, points[^1].Time.ToUnixTimeSeconds() - first);
        string X(DateTimeOffset time)
        {
            return Number(Left + ((Width - Left - Right) * (double)(time.ToUnixTimeSeconds() - first) / span));
        }

        string Y(double value)
        {
            return Number(Height - Bottom - ((Height - Top - Bottom) * value / top));
        }

        string name = id.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal);
        StringBuilder svg = new();
        svg.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {Width} {Height}\" role=\"img\" font-family=\"sans-serif\" font-size=\"11\">\n");
        svg.Append(CultureInfo.InvariantCulture, $"<title>Median time of {name}</title>\n");
        svg.Append(CultureInfo.InvariantCulture, $"<desc>{points.Count} runs from {Day(points[0])} to {Day(points[^1])}; the last median is {Number(points[^1].MedianMs)} ms.</desc>\n");
        svg.Append(CultureInfo.InvariantCulture, $"<rect width=\"{Width}\" height=\"{Height}\" fill=\"#ffffff\"/>\n");
        foreach (double share in new[] { 0, 0.5, 1 })
        {
            string y = Y(top * share);
            svg.Append(CultureInfo.InvariantCulture, $"<path d=\"M{Left} {y}H{Width - Right}\" stroke=\"#d0d0d0\"/><text x=\"{Left - 6}\" y=\"{y}\" text-anchor=\"end\" dominant-baseline=\"middle\" fill=\"#404040\">{Number(top * share)} ms</text>\n");
        }

        svg.Append(CultureInfo.InvariantCulture, $"<text x=\"{Left}\" y=\"{Height - 8}\" fill=\"#404040\">{Day(points[0])}</text><text x=\"{Width - Right}\" y=\"{Height - 8}\" text-anchor=\"end\" fill=\"#404040\">{Day(points[^1])}</text>\n");
        svg.Append(CultureInfo.InvariantCulture, $"<polyline fill=\"none\" stroke=\"#1f5fa8\" stroke-width=\"2\" points=\"{string.Join(' ', points.Select(point => X(point.Time) + "," + Y(point.MedianMs)))}\"/>\n");
        svg.Append(CultureInfo.InvariantCulture, $"<circle cx=\"{X(points[^1].Time)}\" cy=\"{Y(points[^1].MedianMs)}\" r=\"3\" fill=\"#1f5fa8\"/>\n</svg>\n");
        return svg.ToString();
    }

    // The next 1, 2 or 5 times a power of ten; steps by division and multiplication give the same digits on every platform.
    private static double Ceiling(double value)
    {
        decimal target = (decimal)Math.Max(value, 0.0001);
        decimal unit = 0.0001m;
        while (unit * 10 < target)
        {
            unit *= 10;
        }

        decimal[] steps = [1m, 2m, 5m, 10m];
        return (double)steps.Select(step => step * unit).First(step => step >= target);
    }

    private static string Day((DateTimeOffset Time, double MedianMs) point)
    {
        return point.Time.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string Number(double value)
    {
        return value.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
