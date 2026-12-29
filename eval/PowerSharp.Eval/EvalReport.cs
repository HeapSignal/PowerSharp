// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Eval;

/// <summary>The result of one recording.</summary>
/// <param name="Task">The ID of the task.</param>
/// <param name="Model">The provider and the ID of the model, as the recording names them.</param>
/// <param name="IsScripted">Whether a person wrote the answers.</param>
/// <param name="Error">Why the feature gave no result, or <see langword="null"/>.</param>
/// <param name="Metrics">The numbers.</param>
public sealed record EvalTaskResult(string Task, string Model, bool IsScripted, string? Error, EvalMetrics Metrics);

/// <summary>The result of a run with one profile.</summary>
/// <param name="Profile">The name of the profile.</param>
/// <param name="IsScripted">Whether any of the answers was written by a person; the numbers then say nothing about a model.</param>
/// <param name="Metrics">The numbers of all tasks.</param>
/// <param name="Misses">The numbers that miss their threshold.</param>
/// <param name="Tasks">The results by task.</param>
public sealed record EvalReport(string Profile, bool IsScripted, EvalMetrics Metrics, IReadOnlyList<string> Misses, IReadOnlyList<EvalTaskResult> Tasks)
{
    /// <summary>Gives the report as JSON.</summary>
    /// <returns>The text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, EvalJsonContext.Default.EvalReport);
    }
}
