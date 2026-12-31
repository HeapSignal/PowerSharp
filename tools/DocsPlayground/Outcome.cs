// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;

namespace PowerSharp.DocsPlayground;

/// <summary>Something that is wrong with the input, or that went wrong while it ran. apps/docs reads it (src/app/playground/workbench.ts has the same names).</summary>
/// <param name="Severity"><c>error</c> or <c>warning</c>.</param>
/// <param name="Code">The code of the compiler or of PowerSharp, or empty.</param>
/// <param name="Line">The line in the input, the first being 1, or 0 when it is not known.</param>
/// <param name="Operation">Which operation of a batch, the first being 1, or 0.</param>
internal sealed record Problem(string Severity, string Code, string Message, int Line = 0, int Operation = 0);

/// <summary>What came of an input.</summary>
internal sealed record Outcome
{
    public IReadOnlyList<Problem> Problems { get; init; } = [];

    /// <summary>What the code wrote to the console, or the answer to the operations.</summary>
    public string Output { get; init; } = "";

    /// <summary>The file whose slides are shown, or null when there is none.</summary>
    public string? Deck { get; init; }

    /// <summary>The title of each slide, empty for one without.</summary>
    public IReadOnlyList<string> Slides { get; init; } = [];

    /// <summary>Whether there is something to play: more than one slide, an effect or a transition.</summary>
    public bool IsShow { get; init; }

    /// <summary>The files that the input made.</summary>
    public IReadOnlyList<string> Files { get; init; } = [];
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Outcome))]
internal sealed partial class OutcomeJson : JsonSerializerContext;
