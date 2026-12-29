// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai;

namespace PowerSharp.Eval;

/// <summary>The numbers of a run, each from 0 to 1. A number is <see langword="null"/> when no task of the run has anything to count for it.</summary>
/// <param name="SchemaValidity">The share of the answers that follow the schema of their request.</param>
/// <param name="LintCleanRate">The share of the presentations without a warning or an error of the linter.</param>
/// <param name="OverflowRate">The share of the presentations with a text that does not fit. Less is better.</param>
/// <param name="RunIdIntegrity">The share of the translated segments with the run marks of the request.</param>
/// <param name="RubricScore">The mean share of the points of the rubrics.</param>
/// <param name="Completed">The share of the tasks with a complete result.</param>
public sealed record EvalMetrics(double? SchemaValidity, double? LintCleanRate, double? OverflowRate, double? RunIdIntegrity, double? RubricScore, double? Completed);

/// <summary>A kind of model with the prompts for it and what is expected of it: <c>eval/profiles/*.json</c>.</summary>
/// <param name="Name">The name.</param>
/// <param name="Prompts"><c>standard</c> or <c>compact</c>, the <see cref="AiPromptProfile"/>.</param>
/// <param name="Thresholds">The least that each number has to be, and the most for the overflow rate.</param>
public sealed record EvalProfile(string Name, string Prompts, EvalMetrics Thresholds)
{
    /// <summary>Gets the prompts.</summary>
    /// <exception cref="JsonException">The name of the prompts is not known.</exception>
    internal AiPromptProfile PromptProfile => Prompts switch
    {
        "standard" => AiPromptProfile.Standard,
        "compact" => AiPromptProfile.Compact,
        _ => throw new JsonException("The prompts are standard or compact, not " + Prompts + "."),
    };

    /// <summary>Reads a profile.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The profile.</returns>
    /// <exception cref="JsonException">The file is not a profile.</exception>
    public static EvalProfile Load(string path)
    {
        EvalProfile profile = JsonSerializer.Deserialize(File.ReadAllText(path), EvalJsonContext.Default.EvalProfile) ?? throw new JsonException("The profile is empty.");
        _ = profile.PromptProfile;
        return profile;
    }

    /// <summary>Finds the numbers that miss their threshold.</summary>
    /// <param name="metrics">The numbers of a run.</param>
    /// <returns>A sentence for each.</returns>
    public IReadOnlyList<string> FindMisses(EvalMetrics metrics)
    {
        var misses = new List<string>();
        Compare("schemaValidity", metrics.SchemaValidity, Thresholds.SchemaValidity, isMost: false);
        Compare("lintCleanRate", metrics.LintCleanRate, Thresholds.LintCleanRate, isMost: false);
        Compare("overflowRate", metrics.OverflowRate, Thresholds.OverflowRate, isMost: true);
        Compare("runIdIntegrity", metrics.RunIdIntegrity, Thresholds.RunIdIntegrity, isMost: false);
        Compare("rubricScore", metrics.RubricScore, Thresholds.RubricScore, isMost: false);
        Compare("completed", metrics.Completed, Thresholds.Completed, isMost: false);
        return misses;

        void Compare(string name, double? value, double? threshold, bool isMost)
        {
            if (value is { } actual && threshold is { } wanted && (isMost ? actual > wanted : actual < wanted))
            {
                misses.Add(FormattableString.Invariant($"{name} is {actual:0.###}, the threshold is {wanted:0.###}."));
            }
        }
    }
}
