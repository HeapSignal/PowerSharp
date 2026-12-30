// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Bench;

namespace PowerSharp.DocsSite;

/// <summary>
/// The pages about speed (T35.09.05, FR-NFR-073, NFR-NFR-266): every budget of spec 35 beside what was measured, and every benchmark with a chart of its median from the second run on.
/// The numbers are the runs in <see cref="PublishedRuns.DefaultFolder"/>; the pages say which computer they are of.
/// </summary>
/// <param name="repository">The root of the repository.</param>
/// <param name="output">The folder of this version of the site, for the charts.</param>
/// <param name="inline">Turns a line of Markdown into HTML.</param>
internal sealed partial class PerformancePages(string repository, string output, Func<string?, string> inline)
{
    /// <summary>The chapter of the specification that has the budgets.</summary>
    internal const string BudgetSource = "docs/spec/35-nfr-performance.md";

    private const string Budgets = "performance/";
    private const string Benchmarks = "performance/benchmarks/";
    private const string Charts = "performance/charts/";

    private readonly IReadOnlyList<TrendRecord> _runs = PublishedRuns.Read(Path.Combine(repository, PublishedRuns.DefaultFolder));

    /// <summary>Makes the two pages and writes the charts.</summary>
    public IReadOnlyList<PageData> Write()
    {
        IReadOnlyList<BenchmarkResult> results = PublishedRuns.Newest(_runs);
        return
        [
            new PageData(Budgets, "Speed and memory", "The budgets of PowerSharp for time and memory, and what was measured.", "", "Speed and memory", BudgetPage(results)),
            new PageData(Benchmarks, "Benchmarks", "Every benchmark of PowerSharp with its times and its memory.", "", "Benchmarks", BenchmarkPage(results)) { Where = "Speed and memory" },
        ];
    }

    private string BudgetPage(IReadOnlyList<BenchmarkResult> results)
    {
        var texts = Requirement().Matches(File.ReadAllText(Path.Combine(repository, BudgetSource))).ToDictionary(static m => m.Groups[1].Value, static m => m.Groups[2].Value, StringComparer.Ordinal);
        IReadOnlyList<BudgetOutcome> outcomes = BudgetJudge.Judge(PerfBudgets.Parse(File.ReadAllText(Path.Combine(repository, PerfBudgets.DefaultPath))), results);
        var html = new StringBuilder("<p class=\"lead\">PowerSharp has a budget for the time and the memory of everything that it does often. This page shows each budget beside what was measured.</p>\n");
        _ = html.Append(Origin(results));
        string[] states = [.. outcomes.Select(StateOf)];
        _ = html.Append(CultureInfo.InvariantCulture, $"<p>Of the {outcomes.Count} budgets, ")
            .AppendJoin(", ", states.CountBy(static state => state).OrderByDescending(static group => group.Value).ThenBy(static group => group.Key, StringComparer.Ordinal).Select(static group => string.Create(CultureInfo.InvariantCulture, $"{group.Value} are {group.Key}")))
            .Append(".</p>\n<p>S, M, L and XL are decks with 10, 50, 300 and 2,000 slides. A time is the median of many repetitions after a warm-up. ")
            .Append(CultureInfo.InvariantCulture, $"<a href=\"{Benchmarks}\">All benchmarks</a> have a page of their own.</p>\n");
        Head(html, 4, "Budget", "Limit", "Measured", "State");
        for (int i = 0; i < outcomes.Count; i++)
        {
            BudgetOutcome outcome = outcomes[i];
            string text = References().Replace(texts.GetValueOrDefault(outcome.Id) ?? outcome.Id, "").Replace(" MUST ", " must ", StringComparison.Ordinal);
            string state = outcome.IsExceeded ? $"<span class=\"tag error\">{states[i]}</span>" : states[i];
            _ = html.Append(CultureInfo.InvariantCulture, $"<tr id=\"{outcome.Id}\"><td>{inline(text)}</td><td>{Lines(outcome.Limits)}</td><td>{Lines(outcome.Measured)}</td><td>{state}</td></tr>\n");
        }

        return html.Append("</tbody></table></div>").ToString();
    }

    private string BenchmarkPage(IReadOnlyList<BenchmarkResult> results)
    {
        SortedDictionary<string, IReadOnlyList<(DateTimeOffset Time, double MedianMs)>> trends = TrendReport.Trends(_runs);
        var html = new StringBuilder("<p class=\"lead\">The newest result of every benchmark. The median is the time that half of the repetitions stay below.</p>\n");
        _ = html.Append(Origin(results));
        _ = html.Append(trends.Values.Any(static points => points.Count > 1)
            ? "<p>A benchmark with more than one run has a chart. Its axis begins at zero, so a small change looks small.</p>\n"
            : "<p>There are no charts yet: a benchmark gets one when it was measured a second time on the same computer.</p>\n");
        foreach (IGrouping<string, BenchmarkResult> category in results.GroupBy(static result => result.Category).OrderBy(static group => group.Key, StringComparer.Ordinal))
        {
            string title = category.Key[..1].ToUpperInvariant() + category.Key[1..];
            _ = html.Append(CultureInfo.InvariantCulture, $"<h2 id=\"{MarkdownHtml.Slug(category.Key)}\">{MarkdownHtml.Escape(title)}</h2>\n");
            Head(html, 1, "Benchmark", "Median", "95th percentile", "Allocated for one run");
            var charts = new StringBuilder();
            foreach (BenchmarkResult result in category)
            {
                string id = MarkdownHtml.Escape(result.Id);
                _ = html.Append(CultureInfo.InvariantCulture, $"<tr><td><code>{id}</code></td><td class=\"right\">{Number(result.MedianMs)} ms</td><td class=\"right\">{Number(result.P95Ms)} ms</td><td class=\"right\">{Bytes(result.AllocatedBytesPerOp)}</td></tr>\n");
                if (trends.TryGetValue(result.Id, out IReadOnlyList<(DateTimeOffset Time, double MedianMs)>? points) && points.Count > 1)
                {
                    string file = Path.Combine(output, Charts, result.Id + ".svg");
                    _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    File.WriteAllText(file, TrendReport.Chart(result.Id, points));
                    _ = charts.Append(CultureInfo.InvariantCulture, $"<h3>{id}</h3><p><img src=\"{MarkdownHtml.Escape(Charts + Uri.EscapeDataString(result.Id))}.svg\" width=\"640\" height=\"200\" loading=\"lazy\" ")
                        .Append(CultureInfo.InvariantCulture, $"alt=\"Median time of {id} in {points.Count} runs: {Number(points[0].MedianMs)} ms on {Day(points[0].Time)}, {Number(points[^1].MedianMs)} ms on {Day(points[^1].Time)}\"></p>\n");
                }
            }

            _ = html.Append("</tbody></table></div>\n").Append(charts);
        }

        return html.ToString();
    }

    // Which computer the numbers are of. The budgets are set for one computer, so numbers of another one do not decide whether they are met.
    private string Origin(IReadOnlyList<BenchmarkResult> results)
    {
        if (_runs.Count == 0)
        {
            return "<p><strong>Nothing was measured yet.</strong></p>\n";
        }

        EnvironmentInfo computer = results.MaxBy(static result => result.Timestamp)!.Environment;
        string measured = _runs.Count == 1
            ? string.Create(CultureInfo.InvariantCulture, $"in one run on {Day(_runs[0].Timestamp)}, of commit <code>{_runs[0].Commit[..Math.Min(9, _runs[0].Commit.Length)]}</code>")
            : string.Create(CultureInfo.InvariantCulture, $"in {_runs.Count} runs from {Day(_runs[0].Timestamp)} to {Day(_runs[^1].Timestamp)}, the last of commit <code>{_runs[^1].Commit[..Math.Min(9, _runs[^1].Commit.Length)]}</code>");
        string about = string.Create(CultureInfo.InvariantCulture, $"{MarkdownHtml.Escape(computer.Cpu)}, {computer.LogicalCores} logical cores, {computer.MemoryBytes / (1024.0 * 1024 * 1024):0} GB of memory, {MarkdownHtml.Escape(computer.Os)}, .NET {MarkdownHtml.Escape(computer.DotNetVersion)}");
        return PublishedRuns.IsReference(_runs[^1])
            ? $"<p>The numbers are of the reference computer, for which the budgets are set: {about}. They were measured {measured}.</p>\n"
            : $"<p><strong>These are not numbers of the reference computer.</strong> The budgets are set for a desktop computer with 8 fast x86-64 cores and Linux, and no numbers of such a computer exist yet. "
                + $"What you see was measured on another one: {about}, {measured}. It shows where PowerSharp stands. It does not decide whether a budget is met.</p>\n";
    }

    private static string StateOf(BudgetOutcome outcome)
    {
        return outcome.State switch
        {
            BudgetState.Met => "within the limit",
            BudgetState.HeldElsewhere => "checked by another test",
            _ => outcome.IsExceeded ? "over the limit" : "not measured completely",
        };
    }

    // The columns after those with text have numbers, which stand on the right.
    private static void Head(StringBuilder html, int textColumns, params string[] columns)
    {
        _ = html.Append(MarkdownHtml.TableStart(columns)).Append("<thead><tr>").AppendJoin("", columns.Select((column, i) => $"<th scope=\"col\"{(i < textColumns ? "" : " class=\"right\"")}>{column}</th>")).Append("</tr></thead><tbody>\n");
    }

    private static string Lines(IEnumerable<string> lines)
    {
        return string.Join("<br>", lines.Select(MarkdownHtml.Escape));
    }

    private static string Number(double value)
    {
        return value.ToString(value >= 100 ? "#,##0" : value >= 1 ? "0.0#" : "0.####", CultureInfo.InvariantCulture);
    }

    private static string Bytes(long value)
    {
        return value switch
        {
            < 1024 => string.Create(CultureInfo.InvariantCulture, $"{value} B"),
            < 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{value / 1024.0:0.#} KB"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{value / (1024.0 * 1024):#,##0.#} MB"),
        };
    }

    private static string Day(DateTimeOffset time)
    {
        return time.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"^\| (NFR-NFR-\d+[a-z]?) \| (.*?) \|", RegexOptions.Multiline)]
    private static partial Regex Requirement();

    // What only a reader of the specification needs: the numbers of requirements, decisions and sections in brackets.
    [GeneratedRegex(@"\s*\((?:spec|[A-Z]+-[A-Z]+-|D-)[^)]*\)")]
    private static partial Regex References();
}
