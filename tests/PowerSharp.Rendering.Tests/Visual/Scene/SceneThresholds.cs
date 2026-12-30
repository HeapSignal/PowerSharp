// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.Testing.Visual;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Visual.Scene;

/// <summary>How one slide of the scene corpus compares with PowerPoint's picture.</summary>
/// <param name="Slide">The slide as <c>deck#number</c>.</param>
/// <param name="Ssim">The SSIM.</param>
/// <param name="Tags">The features of the deck.</param>
/// <param name="Difference">The path of the picture of the differences below the folder of the report.</param>
internal sealed record SceneScore(string Slide, double Ssim, IReadOnlyList<string> Tags, string Difference);

/// <summary>A slide that may stay below the fifth percentile, because an open issue says why.</summary>
/// <param name="Slide">The slide as <c>deck#number</c>.</param>
/// <param name="Ssim">What the slide must still reach.</param>
/// <param name="Reason">What is different.</param>
/// <param name="Issue">The address of the issue.</param>
internal sealed record SceneException(string Slide, double Ssim, string Reason, string Issue);

/// <summary>The limits of a milestone.</summary>
/// <param name="Median">The lowest median.</param>
/// <param name="FifthPercentile">The lowest fifth percentile.</param>
internal sealed record SceneLimits(double Median, double FifthPercentile);

/// <summary>The file <c>scene-thresholds.json</c> (T24.26.02, TR-SCN-002).</summary>
/// <param name="Median">The lowest median now.</param>
/// <param name="FifthPercentile">The lowest fifth percentile now.</param>
/// <param name="Release">The limits of version 1.0, which are only shown until then.</param>
/// <param name="Exceptions">The slides that the fifth percentile leaves out.</param>
internal sealed record SceneThresholds(double Median, double FifthPercentile, SceneLimits Release, IReadOnlyList<SceneException> Exceptions)
{
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    /// <summary>Reads the file of the repository.</summary>
    public static SceneThresholds Load()
    {
        return Parse(File.ReadAllText(RepositoryFiles.Path("tests/PowerSharp.Rendering.Tests/Visual/Scene/scene-thresholds.json")));
    }

    /// <summary>Reads thresholds.</summary>
    /// <exception cref="JsonException">A field is missing, or an exception has no reason or no issue of GitHub.</exception>
    public static SceneThresholds Parse(string json)
    {
        SceneThresholds thresholds = JsonSerializer.Deserialize<SceneThresholds>(json, s_json) ?? throw new JsonException("The file is empty.");
        foreach (SceneException exception in thresholds.Exceptions)
        {
            bool hasIssue = Uri.TryCreate(exception.Issue, UriKind.Absolute, out Uri? issue) && issue is { Scheme: "https", Host: "github.com" } && issue.Segments is [_, _, _, "issues/", var number]
                && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out _);
            if (!hasIssue || string.IsNullOrWhiteSpace(exception.Reason))
            {
                throw new JsonException($"The exception for {exception.Slide} needs a reason and the address of its issue.");
            }
        }

        return thresholds;
    }

    /// <summary>Lists what is wrong with a run.</summary>
    /// <param name="scores">The slides, at least one.</param>
    /// <returns>The failures; none when the run passes.</returns>
    public IReadOnlyList<string> Judge(IReadOnlyList<SceneScore> scores)
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        List<string> failures = [];
        double median = Thresholds.Median(scores.Select(static score => score.Ssim));
        if (median < Median)
        {
            failures.Add(string.Create(invariant, $"The median SSIM is {median:F4}, below {Median}."));
        }

        // An exception takes a slide out of the percentile and not out of the median, which a few slides do not move.
        double[] others = [.. scores.Where(score => Exceptions.All(exception => exception.Slide != score.Slide)).Select(static score => score.Ssim)];
        if (others.Length > 0 && Thresholds.FifthPercentile(others) is var fifth && fifth < FifthPercentile)
        {
            failures.Add(string.Create(invariant, $"The fifth percentile of the SSIM is {fifth:F4}, below {FifthPercentile}."));
        }

        foreach (SceneException exception in Exceptions)
        {
            if (scores.FirstOrDefault(score => score.Slide == exception.Slide) is not { } score)
            {
                failures.Add($"The exception for {exception.Slide} is about no slide of the run.");
            }
            else if (score.Ssim < exception.Ssim)
            {
                failures.Add(string.Create(invariant, $"{score.Slide} has the SSIM {score.Ssim:F4}, below the {exception.Ssim} of its exception ({exception.Issue})."));
            }
            else if (score.Ssim >= FifthPercentile)
            {
                failures.Add(string.Create(invariant, $"{score.Slide} reaches {FifthPercentile} now: remove its exception ({exception.Issue})."));
            }
        }

        return failures;
    }

    /// <summary>Writes the report, the worst slide first.</summary>
    /// <param name="scores">The slides, at least one.</param>
    /// <returns>The report, Markdown.</returns>
    public string Report(IReadOnlyList<SceneScore> scores)
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        double median = Thresholds.Median(scores.Select(static score => score.Ssim));
        double fifth = Thresholds.FifthPercentile(scores.Select(static score => score.Ssim));
        StringBuilder text = new();
        _ = text.Append(invariant, $"# Scenes against PowerPoint\n\n{scores.Count} slides. Median SSIM {median:F4} (now {Median}, version 1.0 {Release.Median}), fifth percentile {fifth:F4} (now {FifthPercentile}, version 1.0 {Release.FifthPercentile}).\n\n");
        foreach (string failure in Judge(scores))
        {
            _ = text.Append(invariant, $"- {failure}\n");
        }

        _ = text.Append("\n| Slide | SSIM | Difference | Features | Exception |\n|---|---:|---|---|---|\n");
        foreach (SceneScore score in scores.OrderBy(static score => score.Ssim).ThenBy(static score => score.Slide, StringComparer.Ordinal))
        {
            string issue = Exceptions.FirstOrDefault(exception => exception.Slide == score.Slide)?.Issue ?? string.Empty;
            _ = text.Append(invariant, $"| {score.Slide} | {score.Ssim:F4} | [picture]({score.Difference}) | {string.Join(", ", score.Tags)} | {issue} |\n");
        }

        return text.ToString();
    }
}
