// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Testing.Visual;

namespace PowerSharp.VisualTool;

/// <summary>The SSIM of a page with one kind of baseline on a day.</summary>
/// <param name="Date">The day.</param>
/// <param name="Ssim">The SSIM.</param>
internal sealed record DayScore(DateOnly Date, double Ssim);

/// <summary>The scores of a page with one kind of baseline, the newest last.</summary>
/// <param name="Page">The page, as <see cref="VisualPage.Parse"/> reads it: a corpus ID and a number, never content.</param>
/// <param name="Baseline">The kind of the baseline.</param>
/// <param name="Scores">The scores, one for each day.</param>
internal sealed record PageHistory(string Page, string Baseline, IReadOnlyList<DayScore> Scores);

/// <summary>The scores of the last nights, which each night hands to the next.</summary>
/// <param name="Schema">The value <see cref="CurrentSchema"/>.</param>
/// <param name="Pages">The pages, ordered by page and baseline.</param>
internal sealed record VisualHistory(string Schema, IReadOnlyList<PageHistory> Pages)
{
    /// <summary>The value of <see cref="Schema"/>.</summary>
    public const string CurrentSchema = "powersharp-visual-history/1";
}

/// <summary>A page that is less like its baseline than before.</summary>
/// <param name="Page">The page.</param>
/// <param name="Baseline">The kind of the baseline.</param>
/// <param name="Ssim">The SSIM of this night.</param>
/// <param name="Median">The median of the days before.</param>
/// <param name="Days">How many days the median is of.</param>
internal sealed record TrendAlert(string Page, string Baseline, double Ssim, double Median, int Days);

/// <summary>What the dashboard shows of a night (<c>powersharp-reports dashboard --visual-trend</c>).</summary>
/// <param name="Schema">The value <see cref="CurrentSchema"/>.</param>
/// <param name="Compared">How many scores had days before them.</param>
/// <param name="Alerts">The pages that dropped, the largest drop first.</param>
internal sealed record VisualTrend(string Schema, int Compared, IReadOnlyList<TrendAlert> Alerts)
{
    /// <summary>The value of <see cref="Schema"/>.</summary>
    public const string CurrentSchema = "powersharp-visual-trend/1";
}

/// <summary>The trend of the scores over the nightly runs (T36.26.02, FR-TST-150).</summary>
/// <remarks>
/// A page fails when it leaves its threshold. One that comes closer to the threshold every night does not, so each score is compared with the median of the seven days before it as well.
/// </remarks>
internal static class Trends
{
    /// <summary>The name of the history file in the output folder.</summary>
    public const string HistoryFile = "visual-history.json";

    /// <summary>The name of the file for the dashboard in the output folder.</summary>
    public const string TrendFile = "visual-trend.json";

    /// <summary>The number of days before a night whose median counts.</summary>
    public const int Days = 7;

    /// <summary>A page is reported when its SSIM is more than this below the median.</summary>
    public const double MaxDrop = 0.01;

    // A difference of the last binary digit is no drop.
    private const double Rounding = 1e-9;

    /// <summary>Compares a night with the days before it and adds it to the history.</summary>
    /// <param name="history">The history up to now.</param>
    /// <param name="results">The results of the night.</param>
    /// <param name="today">The day of the night. The scores of an earlier run on the same day are replaced.</param>
    /// <returns>The new history, without days that no later night needs, and the trend.</returns>
    public static (VisualHistory History, VisualTrend Trend) Add(VisualHistory history, IEnumerable<VisualResults> results, DateOnly today)
    {
        DateOnly first = today.AddDays(-Days);
        SortedDictionary<(string Page, string Baseline), List<DayScore>> pages = new(Comparer<(string Page, string Baseline)>.Create(static (left, right) =>
            string.CompareOrdinal(left.Page, right.Page) is var order and not 0 ? order : string.CompareOrdinal(left.Baseline, right.Baseline)));
        foreach (PageHistory page in history.Pages)
        {
            List<DayScore> before = [.. page.Scores.Where(score => score.Date >= first && score.Date < today).OrderBy(static score => score.Date)];
            if (before.Count > 0)
            {
                pages[(page.Page, page.Baseline)] = before;
            }
        }

        int compared = 0;
        List<TrendAlert> alerts = [];

        // A page that two suites draw counts with its lower score.
        IEnumerable<((string Page, string Kind) Key, double Ssim)> scores = results.SelectMany(static run => run.Pages)
            .SelectMany(static page => page.Baselines, static (page, baseline) => (page.Page, baseline.Kind, baseline.Metrics?.Ssim))
            .Where(static score => score.Ssim is not null)
            .GroupBy(static score => (score.Page, score.Kind), static score => score.Ssim!.Value)
            .Select(static group => (group.Key, Ssim: group.Min()));
        foreach (((string Page, string Kind) key, double ssim) in scores)
        {
            if (pages.TryGetValue(key, out List<DayScore>? days))
            {
                compared++;
                double median = Median([.. days.Select(static day => day.Ssim)]);
                if (median - ssim > MaxDrop + Rounding)
                {
                    alerts.Add(new TrendAlert(key.Page, key.Kind, ssim, median, days.Count));
                }
            }
            else
            {
                pages.Add(key, days = []);
            }

            days.Add(new DayScore(today, ssim));
        }

        return (
            new VisualHistory(VisualHistory.CurrentSchema, [.. pages.Select(static pair => new PageHistory(pair.Key.Page, pair.Key.Baseline, pair.Value))]),
            new VisualTrend(VisualTrend.CurrentSchema, compared, [.. alerts.OrderByDescending(static alert => alert.Median - alert.Ssim).ThenBy(static alert => alert.Page, StringComparer.Ordinal).ThenBy(static alert => alert.Baseline, StringComparer.Ordinal)]));
    }

    /// <summary>Runs the command <c>trend</c>: reads the results and the history, and writes the new history and the trend.</summary>
    /// <param name="results">A folder in which the results files are searched.</param>
    /// <param name="historyPath">The history of the night before; a missing file is an empty history.</param>
    /// <param name="outputFolder">The folder for <see cref="HistoryFile"/> and <see cref="TrendFile"/>.</param>
    /// <param name="today">The day.</param>
    /// <param name="output">Gets the summary.</param>
    /// <returns><see cref="Cli.Success"/>: the dashboard reports the pages, not the exit code.</returns>
    public static int Run(string results, string historyPath, string outputFolder, DateOnly today, TextWriter output)
    {
        string[] files = Directory.GetFiles(results, VisualResults.FileName, SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.Ordinal);
        VisualHistory history = File.Exists(historyPath)
            ? JsonSerializer.Deserialize(File.ReadAllText(historyPath), TrendJson.Default.VisualHistory) ?? throw new JsonException("The history is null.")
            : new VisualHistory(VisualHistory.CurrentSchema, []);
        if (history.Schema != VisualHistory.CurrentSchema)
        {
            throw new InvalidDataException($"'{historyPath}' is not a {VisualHistory.CurrentSchema} file.");
        }

        (VisualHistory next, VisualTrend trend) = Add(history, files.Select(static file => VisualResults.Parse(File.ReadAllText(file))), today);
        _ = Directory.CreateDirectory(outputFolder);
        File.WriteAllText(Path.Combine(outputFolder, HistoryFile), JsonSerializer.Serialize(next, TrendJson.Default.VisualHistory) + "\n");
        File.WriteAllText(Path.Combine(outputFolder, TrendFile), JsonSerializer.Serialize(trend, TrendJson.Default.VisualTrend) + "\n");
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{files.Length} results files, {trend.Compared} scores compared with the days before, {trend.Alerts.Count} below their median by more than {MaxDrop}."));
        foreach (TrendAlert alert in trend.Alerts)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {alert.Page} ({alert.Baseline}): {alert.Ssim:F4}, median of {alert.Days} days {alert.Median:F4}"));
        }

        return Cli.Success;
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        int middle = values.Length / 2;
        return values.Length % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;
    }
}

/// <summary>The JSON form of the history and the trend.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true, NewLine = "\n", RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(VisualHistory))]
[JsonSerializable(typeof(VisualTrend))]
internal sealed partial class TrendJson : JsonSerializerContext;
