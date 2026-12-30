// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Eval;

/// <summary>The results of a release: the file <c>eval/results/&lt;version&gt;.json</c>.</summary>
/// <param name="Version">The version of the release.</param>
/// <param name="Reports">The report of each profile.</param>
public sealed record EvalRelease(string Version, IReadOnlyList<EvalReport> Reports)
{
    /// <summary>Reads the results of all releases of a folder, the oldest first.</summary>
    /// <param name="folder">The folder. Without it there are no releases.</param>
    /// <returns>The releases.</returns>
    /// <exception cref="JsonException">A file has no results, or not those of the release in its name.</exception>
    public static IReadOnlyList<EvalRelease> LoadAll(string folder)
    {
        return !Directory.Exists(folder) ? [] : [.. Directory.EnumerateFiles(folder, "*.json").Select(static path =>
        {
            EvalRelease release = JsonSerializer.Deserialize(File.ReadAllText(path), EvalJsonContext.Default.EvalRelease) ?? throw new JsonException(path + " is empty.");
            return release.Version == Path.GetFileNameWithoutExtension(path) ? release : throw new JsonException(path + " has the results of " + release.Version + ".");
        }).OrderBy(static release => release.Version, VersionOrder.Instance)];
    }

    /// <summary>Gives the results as JSON.</summary>
    /// <returns>The text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, EvalJsonContext.Default.EvalRelease).ReplaceLineEndings("\n") + "\n";
    }

    // The order of SemVer 2.0: a preview comes before its release, and its numbers count as numbers.
    private sealed class VersionOrder : IComparer<string>
    {
        internal static VersionOrder Instance { get; } = new();

        public int Compare(string? x, string? y)
        {
            (string[] core, string[] preview) = Split(x!);
            (string[] otherCore, string[] otherPreview) = Split(y!);
            int order = CompareParts(core, otherCore);
            return order != 0 ? order
                : preview.Length == 0 || otherPreview.Length == 0 ? otherPreview.Length.CompareTo(preview.Length)
                : CompareParts(preview, otherPreview);
        }

        private static (string[] Core, string[] Preview) Split(string version)
        {
            string[] halves = version.Split('+')[0].Split('-', 2);
            return (halves[0].Split('.'), halves.Length == 2 ? halves[1].Split('.') : []);
        }

        private static int CompareParts(string[] parts, string[] others)
        {
            for (int i = 0; i < Math.Min(parts.Length, others.Length); i++)
            {
                bool isNumber = int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int number);
                bool isOtherNumber = int.TryParse(others[i], NumberStyles.None, CultureInfo.InvariantCulture, out int other);
                int order = isNumber && isOtherNumber ? number.CompareTo(other) : isNumber != isOtherNumber ? (isNumber ? -1 : 1) : string.CompareOrdinal(parts[i], others[i]);
                if (order != 0)
                {
                    return order;
                }
            }

            return parts.Length.CompareTo(others.Length);
        }
    }
}

/// <summary>Writes <c>docs/ai/quality.md</c>: the numbers of the newest release beside those of the release before (T39.19.04, TR-AIS-004).</summary>
public static class ReportWriter
{
    // The numbers with their meaning, and whether more is better.
    private static readonly (string Name, string Meaning, bool MoreIsBetter, Func<EvalMetrics, double?> Value)[] s_metrics =
    [
        ("schemaValidity", "Answers that follow their schema", true, static metrics => metrics.SchemaValidity),
        ("lintCleanRate", "Presentations without a warning or an error", true, static metrics => metrics.LintCleanRate),
        ("overflowRate", "Presentations with text that does not fit (less is better)", false, static metrics => metrics.OverflowRate),
        ("runIdIntegrity", "Translated segments with their formatting marks", true, static metrics => metrics.RunIdIntegrity),
        ("rubricScore", "Points of the rubrics", true, static metrics => metrics.RubricScore),
        ("completed", "Tasks with a complete result", true, static metrics => metrics.Completed),
    ];

    /// <summary>Writes the page.</summary>
    /// <param name="releases">The releases, the oldest first (<see cref="EvalRelease.LoadAll"/>).</param>
    /// <returns>The page in Markdown.</returns>
    public static string Write(IReadOnlyList<EvalRelease> releases)
    {
        ArgumentNullException.ThrowIfNull(releases);
        var page = new StringBuilder("""
            # Quality of the AI features

            The AI features of PowerSharp run on recorded answers of models before each release, and the results are measured. No model is called, so the same recordings show what changed in PowerSharp. [The evaluation](../../eval/README.md) describes the tasks and the metrics.

            <!-- Generated by eval/PowerSharp.Eval from eval/results; do not edit it by hand. -->


            """.ReplaceLineEndings("\n"));
        if (releases.Count == 0)
        {
            return page.Append("**No release has been measured yet.** The recordings that exist were written by hand to test the evaluation, so there are no numbers of a model.\n").ToString();
        }

        EvalRelease release = releases[^1];
        EvalRelease? before = releases.Count > 1 ? releases[^2] : null;
        _ = page.Append(CultureInfo.InvariantCulture, $"## Release {release.Version}{(before is null ? "" : ", compared with " + before.Version)}\n");
        if (before is null)
        {
            _ = page.Append("\nThis is the first release that was measured, so there is nothing to compare it with.\n");
        }

        foreach (EvalReport report in release.Reports)
        {
            Write(page, release.Version, report, before?.Version, before?.Reports.FirstOrDefault(other => other.Profile == report.Profile));
        }

        foreach (EvalReport gone in before?.Reports.Where(other => release.Reports.All(report => report.Profile != other.Profile)) ?? [])
        {
            _ = page.Append(CultureInfo.InvariantCulture, $"\n### Profile {gone.Profile}\n\nIt was measured for {before!.Version} and is not measured any more.\n");
        }

        return page.ToString();
    }

    private static void Write(StringBuilder page, string version, EvalReport report, string? versionBefore, EvalReport? before)
    {
        _ = page.Append(CultureInfo.InvariantCulture, $"\n### Profile {report.Profile}\n\n");
        _ = page.Append(report.IsScripted
            ? "**A person wrote some or all of these answers to test the evaluation. The numbers say nothing about a model.**\n\n"
            : string.Create(CultureInfo.InvariantCulture, $"Models: {string.Join(", ", report.Tasks.Select(static task => task.Model).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))}. Tasks: {report.Tasks.Count}.\n\n"));
        if (before is not null && before.IsScripted != report.IsScripted)
        {
            _ = page.Append(CultureInfo.InvariantCulture, $"The numbers of {versionBefore} are not compared: only one of the two releases has answers written by a person.\n\n");
            before = null;
        }
        else if (before is null && versionBefore is not null)
        {
            _ = page.Append(CultureInfo.InvariantCulture, $"This profile was not measured for {versionBefore}.\n\n");
        }
        else if (before is not null && !Recordings(report).SetEquals(Recordings(before)))
        {
            _ = page.Append("The recordings are not the same in both releases, so a change can come from the answers and not from PowerSharp.\n\n");
        }

        _ = page.Append(before is null ? $"| Metric | {version} |\n|---|---|\n" : $"| Metric | {versionBefore} | {version} | Change |\n|---|---|---|---|\n");
        foreach ((string name, string meaning, bool moreIsBetter, Func<EvalMetrics, double?> value) in s_metrics)
        {
            double? now = value(report.Metrics);
            _ = page.Append(CultureInfo.InvariantCulture, $"| `{name}`: {meaning} | ");
            _ = before is null
                ? page.Append(CultureInfo.InvariantCulture, $"{Percent(now)} |\n")
                : page.Append(CultureInfo.InvariantCulture, $"{Percent(value(before.Metrics))} | {Percent(now)} | {Change(value(before.Metrics), now, moreIsBetter)} |\n");
        }

        if (report.Misses.Count > 0)
        {
            _ = page.Append("\nThresholds that are missed:\n\n").AppendJoin("", report.Misses.Select(static miss => $"- {miss}\n"));
        }

        if (before is not null)
        {
            WriteTasks(page, report, before);
        }
    }

    private static void WriteTasks(StringBuilder page, EvalReport report, EvalReport before)
    {
        List<string> lines = [];
        Dictionary<(string, string), EvalTaskResult> old = before.Tasks.ToDictionary(static task => (task.Task, task.Model));
        foreach (EvalTaskResult task in report.Tasks)
        {
            if (old.Remove((task.Task, task.Model), out EvalTaskResult? other))
            {
                string[] changes =
                [
                    .. s_metrics.Where(metric => Percent(metric.Value(other.Metrics)) != Percent(metric.Value(task.Metrics)))
                        .Select(metric => $"{metric.Name} {Percent(metric.Value(other.Metrics))} to {Percent(metric.Value(task.Metrics))}"),
                    .. task.Error is not null && other.Error is null ? new[] { "gives no result any more" } : [],
                    .. task.Error is null && other.Error is not null ? new[] { "gives a result now" } : [],
                ];
                if (changes.Length > 0)
                {
                    lines.Add($"- {task.Task} with {task.Model}: {string.Join(", ", changes)}\n");
                }
            }
            else
            {
                lines.Add($"- {task.Task} with {task.Model}: new\n");
            }
        }

        lines.AddRange(old.Values.Select(static task => $"- {task.Task} with {task.Model}: left out\n"));
        _ = page.Append(lines.Count == 0 ? "\nNo task has other numbers than before.\n" : "\nTasks with other numbers than before:\n\n").AppendJoin("", lines);
    }

    private static HashSet<(string Task, string Model)> Recordings(EvalReport report)
    {
        return [.. report.Tasks.Select(static task => (task.Task, task.Model))];
    }

    private static string Percent(double? value)
    {
        return value is { } share ? (share * 100).ToString("0.#", CultureInfo.InvariantCulture) + " %" : "not counted";
    }

    private static string Change(double? before, double? now, bool moreIsBetter)
    {
        if (before is not { } old || now is not { } current)
        {
            return before is null && now is null ? "same" : "not comparable";
        }

        double points = Math.Round((current - old) * 100, 1);
        return points == 0 ? "same" : string.Create(CultureInfo.InvariantCulture, $"{points:+0.#;-0.#} points, {(points > 0 == moreIsBetter ? "better" : "worse")}");
    }
}
