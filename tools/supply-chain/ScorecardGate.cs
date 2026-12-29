// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Tools.SupplyChain;

/// <summary>A check of Scorecard.</summary>
/// <param name="Name">The name, for example <c>Pinned-Dependencies</c>.</param>
/// <param name="Score">0 to 10, or -1 when the check has no result for this repository.</param>
/// <param name="Reason">Why.</param>
/// <param name="Documentation">The address of the description of the check, or an empty text.</param>
public sealed record ScorecardCheck(string Name, int Score, string Reason, string Documentation)
{
    /// <summary>Gets a value indicating whether the check says something about this repository.</summary>
    public bool IsApplicable => Score >= 0;
}

/// <summary>A result of Scorecard.</summary>
/// <param name="Score">The aggregate score, 0 to 10.</param>
/// <param name="Checks">The checks, ordered by name.</param>
public sealed record ScorecardResult(double Score, IReadOnlyList<ScorecardCheck> Checks);

/// <summary>An issue that has to be open.</summary>
/// <param name="Title">The title, by which the issue is found again: it has no score and no date.</param>
/// <param name="Body">The text.</param>
public sealed record ScorecardIssue(string Title, string Body);

/// <summary>The rules for a result (T36.22.03): at least 7.0 in all, and an issue for each applicable check below 5 (NFR-TST-010, NFR-NFR-202) and for a score that fell (FR-PLT-057).</summary>
public static class ScorecardGate
{
    /// <summary>The label of the issues.</summary>
    public const string Label = "scorecard";

    /// <summary>The least aggregate score.</summary>
    public const double MinimumScore = 7.0;

    /// <summary>A check below this score has an issue.</summary>
    public const int IssueBelow = 5;

    /// <summary>The title of the issue about a lower score. The next run has nothing to compare it with, so a person closes it.</summary>
    public const string FellTitle = "Scorecard: the score fell";

    private const int Success = 0;
    private const int BelowMinimum = 1;
    private const int UsageError = 2;

    /// <summary>Runs the tool.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        Dictionary<string, string> options = [];
        for (int i = 0; i < args.Count; i += 2)
        {
            if (args[i] is not ("--results" or "--previous" or "--out") || i + 1 == args.Count || !options.TryAdd(args[i], args[i + 1]))
            {
                return Fail(error, "usage: --results <file> --out <dir> [--previous <file>]");
            }
        }

        if (!options.TryGetValue("--results", out string? file) || !options.TryGetValue("--out", out string? folder))
        {
            return Fail(error, "--results and --out are required");
        }

        try
        {
            ScorecardResult result = Parse(File.ReadAllText(file));
            ScorecardResult? previous = options.TryGetValue("--previous", out string? before) && File.Exists(before) ? Parse(File.ReadAllText(before)) : null;
            string summary = Summarize(result, previous);
            _ = Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "summary.md"), summary);
            WriteIssues(folder, Issues(result, previous));
            output.Write(summary);
            return result.Score >= MinimumScore ? Success : BelowMinimum;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException)
        {
            return Fail(error, exception.Message);
        }
    }

    /// <summary>Reads a result.</summary>
    /// <param name="json">The JSON that Scorecard writes.</param>
    /// <returns>The result.</returns>
    /// <exception cref="FormatException">The text is no such result.</exception>
    public static ScorecardResult Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            List<ScorecardCheck> checks = [];
            foreach (JsonElement check in root.GetProperty("checks").EnumerateArray())
            {
                string address = check.TryGetProperty("documentation", out JsonElement documentation) && documentation.ValueKind == JsonValueKind.Object && documentation.TryGetProperty("url", out JsonElement url)
                    ? url.GetString() ?? string.Empty
                    : string.Empty;
                checks.Add(new ScorecardCheck(check.GetProperty("name").GetString() ?? string.Empty, check.GetProperty("score").GetInt32(), check.GetProperty("reason").GetString() ?? string.Empty, address));
            }

            return checks.Count == 0 ? throw new FormatException("The result of Scorecard has no checks.") : new ScorecardResult(root.GetProperty("score").GetDouble(), [.. checks.OrderBy(static check => check.Name, StringComparer.Ordinal)]);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new FormatException("This is no result of Scorecard: " + exception.Message, exception);
        }
    }

    /// <summary>Gets the issues that have to be open.</summary>
    /// <param name="result">The result.</param>
    /// <param name="previous">The result of the run before, or <see langword="null"/>.</param>
    /// <returns>The issues: the one about the score first, then one for each check in the order of the names.</returns>
    public static IReadOnlyList<ScorecardIssue> Issues(ScorecardResult result, ScorecardResult? previous)
    {
        List<ScorecardIssue> issues = [];
        if (previous is not null && result.Score < previous.Score)
        {
            var text = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"The aggregate score of OpenSSF Scorecard fell from {previous.Score:F1} to {result.Score:F1} (FR-PLT-057).\n"));
            var before = previous.Checks.ToDictionary(static check => check.Name, static check => check.Score, StringComparer.Ordinal);
            foreach (ScorecardCheck check in result.Checks.Where(check => before.TryGetValue(check.Name, out int score) && check.Score < score))
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"\n- {Code(check.Name)}: {Score(before[check.Name])} before, {Score(check.Score)} now");
            }

            issues.Add(new ScorecardIssue(FellTitle, text.Append('\n').ToString()));
        }

        foreach (ScorecardCheck check in result.Checks.Where(static check => check.IsApplicable && check.Score < IssueBelow))
        {
            string link = check.Documentation.StartsWith("https://", StringComparison.Ordinal) ? $"\n\nWhat the check wants: {check.Documentation}" : string.Empty;
            issues.Add(new ScorecardIssue(
                "Scorecard: " + check.Name,
                string.Create(CultureInfo.InvariantCulture, $"OpenSSF Scorecard gives the check {Code(check.Name)} {check.Score} of 10; {IssueBelow} is the least without an issue (NFR-TST-010).\n\nReason: {Code(check.Reason)}{link}\n\nThe issue closes by itself when the score is better.\n")));
        }

        return issues;
    }

    /// <summary>Writes the summary of the job.</summary>
    /// <param name="result">The result.</param>
    /// <param name="previous">The result of the run before, or <see langword="null"/>.</param>
    /// <returns>Markdown with LF line ends.</returns>
    public static string Summarize(ScorecardResult result, ScorecardResult? previous)
    {
        var text = new StringBuilder("### OpenSSF Scorecard\n\n");
        _ = text.Append(CultureInfo.InvariantCulture, $"Score {result.Score:F1} of 10{(previous is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $", {previous.Score:F1} in the run before"))}. ")
            .Append(CultureInfo.InvariantCulture, $"The least is {MinimumScore:F1} (NFR-NFR-202): {(result.Score >= MinimumScore ? "passed" : "failed")}.\n\n| Check | Score | Reason |\n|---|---:|---|\n");
        foreach (ScorecardCheck check in result.Checks)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"| {Code(check.Name)} | {Score(check.Score)}{(check.IsApplicable && check.Score < IssueBelow ? " (issue)" : string.Empty)} | {Code(check.Reason)} |\n");
        }

        return text.Append('\n').ToString();
    }

    private static string Score(int score)
    {
        return score < 0 ? "n/a" : score.ToString(CultureInfo.InvariantCulture);
    }

    // The texts of Scorecard are data: as code they are no markup and mention nobody.
    private static string Code(string text)
    {
        return "`" + text.Replace('`', '\'').Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ') + "`";
    }

    private static void WriteIssues(string folder, IReadOnlyList<ScorecardIssue> issues)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            json.WriteStartObject();
            json.WriteString("label", Label);
            json.WriteString("description", "A check of OpenSSF Scorecard that needs work (NFR-TST-010)");
            json.WriteStartArray("issues");
            for (int i = 0; i < issues.Count; i++)
            {
                string name = string.Create(CultureInfo.InvariantCulture, $"issue-{i + 1}.md");
                File.WriteAllText(Path.Combine(folder, name), issues[i].Body);
                json.WriteStartObject();
                json.WriteString("title", issues[i].Title);
                json.WriteString("bodyFile", name);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("manual");
            json.WriteStringValue(FellTitle);
            json.WriteEndArray();
            json.WriteEndObject();
        }

        File.WriteAllBytes(Path.Combine(folder, "issues.json"), stream.ToArray());
    }

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine("scorecard: " + message);
        return UsageError;
    }
}
