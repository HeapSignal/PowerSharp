// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Ai.TestKit;

namespace PowerSharp.Eval;

/// <summary>What a task asks of a feature.</summary>
public enum EvalTaskKind
{
    /// <summary>A presentation from a prompt.</summary>
    Generation,

    /// <summary>The alternative text of a picture on each slide.</summary>
    AltText,

    /// <summary>The translation of a presentation.</summary>
    Translation,
}

/// <summary>The input of a task.</summary>
/// <param name="Language">The language of the result.</param>
/// <param name="Prompt">What a generation is asked for.</param>
/// <param name="Slides">The text boxes of each slide of the deck that is described or translated.</param>
public sealed record EvalInput(string Language, string? Prompt = null, IReadOnlyList<IReadOnlyList<string>>? Slides = null);

/// <summary>One line of a rubric.</summary>
/// <param name="Points">What it counts.</param>
/// <param name="Contains">A text that the result has to have, compared without regard to case.</param>
/// <param name="Excludes">A text that it must not have.</param>
public sealed record EvalRubricItem(int Points, string? Contains = null, string? Excludes = null);

/// <summary>A task.</summary>
/// <param name="Id">The name.</param>
/// <param name="Kind">The feature.</param>
/// <param name="License">The SPDX identifier of the license of the input.</param>
/// <param name="Source">Where the input comes from.</param>
/// <param name="Input">The input.</param>
/// <param name="Rubric">What a good result has.</param>
public sealed record EvalTask(string Id, EvalTaskKind Kind, string License, string Source, EvalInput Input, IReadOnlyList<EvalRubricItem> Rubric);

/// <summary>A recording of the answers to a task.</summary>
/// <param name="Task">The ID of the task.</param>
/// <param name="Profile">The name of the profile that it was made with.</param>
/// <param name="Path">The file below the folder of the recordings.</param>
/// <param name="License">The SPDX identifier of the license of the answers.</param>
/// <param name="Scripted">Whether a person wrote the answers. Such a recording tests the evaluation and says nothing about a model.</param>
public sealed record EvalRecording(string Task, string Profile, string Path, string License, bool Scripted = false);

/// <summary>The dataset: <c>eval/datasets/manifest.json</c>.</summary>
/// <param name="Format">Always <see cref="FormatName"/>.</param>
/// <param name="Version">Always 1.</param>
/// <param name="Tasks">The tasks.</param>
/// <param name="Recordings">The recordings.</param>
public sealed record EvalDataset(string Format, int Version, IReadOnlyList<EvalTask> Tasks, IReadOnlyList<EvalRecording> Recordings)
{
    /// <summary>The value of <see cref="Format"/>.</summary>
    public const string FormatName = "powersharp.eval-dataset";

    private const string ScriptedPrefix = "scripted";

    /// <summary>Reads a dataset. Unknown members are refused.</summary>
    /// <param name="path">The manifest.</param>
    /// <returns>The dataset.</returns>
    /// <exception cref="JsonException">The file is not a manifest.</exception>
    public static EvalDataset Load(string path)
    {
        return JsonSerializer.Deserialize(File.ReadAllText(path), EvalJsonContext.Default.EvalDataset) ?? throw new JsonException("The manifest is empty.");
    }

    /// <summary>Finds what is wrong with the manifest and with the files that it names.</summary>
    /// <param name="recordingsFolder">The folder of the recordings.</param>
    /// <param name="profiles">The names of the profiles.</param>
    /// <returns>The problems; none for a dataset that can be run.</returns>
    public IReadOnlyList<string> Validate(string recordingsFolder, IReadOnlyCollection<string> profiles)
    {
        var problems = new List<string>();
        if (Format != FormatName || Version != 1)
        {
            problems.Add("The format or its version is not known.");
        }

        problems.AddRange(Tasks.CountBy(static task => task.Id).Where(static count => count.Value > 1).Select(static count => count.Key + ": there are two tasks with this ID."));
        foreach (EvalTask task in Tasks)
        {
            Check(!string.IsNullOrWhiteSpace(task.License) && !string.IsNullOrWhiteSpace(task.Source), task.Id, "it has no license or no source.");
            Check(task.Kind == EvalTaskKind.Generation ? !string.IsNullOrWhiteSpace(task.Input.Prompt) : task.Input.Slides is { Count: > 0 }, task.Id, "it has no input for its kind.");
            Check(task.Rubric.Count > 0 && task.Rubric.All(static item => item.Points > 0 && (item.Contains is null) != (item.Excludes is null)), task.Id, "its rubric is not valid.");
        }

        problems.AddRange(Recordings.CountBy(static recording => recording.Path).Where(static count => count.Value > 1).Select(static count => count.Key + ": it is listed twice."));
        foreach (EvalRecording recording in Recordings)
        {
            Check(Tasks.Any(task => task.Id == recording.Task), recording.Path, "its task does not exist.");
            Check(profiles.Contains(recording.Profile), recording.Path, "its profile does not exist.");
            Check(!string.IsNullOrWhiteSpace(recording.License), recording.Path, "it has no license.");
            string file = Path.GetFullPath(Path.Combine(recordingsFolder, recording.Path));
            if (!file.StartsWith(Path.GetFullPath(recordingsFolder) + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(file))
            {
                problems.Add(recording.Path + ": the file does not exist.");
                continue;
            }

            ChatRecording content = RecordingReader.LoadRecording(file);

            // Nobody may take what a person wrote for the answer of a model, so the manifest, the file and its folder have to say the same.
            bool saysScripted = content.Provider == ScriptedPrefix && content.ModelId?.StartsWith(ScriptedPrefix + "-", StringComparison.Ordinal) == true;
            bool looksScripted = content.Provider?.Contains(ScriptedPrefix, StringComparison.OrdinalIgnoreCase) == true || recording.Path.StartsWith(ScriptedPrefix + "/", StringComparison.Ordinal);
            Check(recording.Scripted ? saysScripted && looksScripted : content.Provider is "hosted" or "local" && !string.IsNullOrWhiteSpace(content.ModelId) && !looksScripted, recording.Path, "it does not say clearly who gave the answers.");
        }

        return problems;

        void Check(bool isRight, string name, string problem)
        {
            if (!isRight)
            {
                problems.Add(name + ": " + problem);
            }
        }
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UseStringEnumConverter = true,
    WriteIndented = true)]
[JsonSerializable(typeof(EvalDataset))]
[JsonSerializable(typeof(EvalProfile))]
[JsonSerializable(typeof(EvalReport))]
[JsonSerializable(typeof(EvalRelease))]
internal sealed partial class EvalJsonContext : JsonSerializerContext;
