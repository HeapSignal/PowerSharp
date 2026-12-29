// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Lint;
using PowerSharp.Ai;
using PowerSharp.Ai.TestKit;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Eval;

/// <summary>Runs the features of PowerSharp.Ai on the recordings of a dataset and measures the results (T39.19.02, TR-AIS-008). It calls no model.</summary>
/// <param name="dataset">The dataset.</param>
/// <param name="recordingsFolder">The folder of the recordings.</param>
public sealed class EvalRunner(EvalDataset dataset, string recordingsFolder)
{
    // Text that does not fit: as the features report it, and as the linter does.
    private static readonly string[] s_overflowRules = ["PSL3820", "PSL1805", "PSL2404"];

    // A white pixel. A recording has the answer, so nobody looks at the picture.
    private const string Pixel = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8/5+hHgAHggJ/PchI7wAAAABJRU5ErkJggg==";

    /// <summary>Runs all recordings of a profile.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The report.</returns>
    /// <exception cref="InvalidOperationException">The dataset has no recording for the profile.</exception>
    public async Task<EvalReport> RunAsync(EvalProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var results = new List<(EvalTaskResult Result, AnswerObserver Answers)>();
        foreach (EvalRecording recording in dataset.Recordings.Where(recording => recording.Profile == profile.Name))
        {
            EvalTask task = dataset.Tasks.Single(task => task.Id == recording.Task);
            ChatRecording content = RecordingReader.LoadRecording(Path.Combine(recordingsFolder, recording.Path));
            using ScriptedChatClient replay = content.CreateClient();
            using var client = new AnswerObserver(replay, task.Kind == EvalTaskKind.Translation);
            (Outcome? outcome, string? error) = await TryRunAsync(task, client, profile, cancellationToken).ConfigureAwait(false);
            replay.VerifyAllConsumed();
            results.Add((new EvalTaskResult(task.Id, content.Provider + "/" + content.ModelId, recording.Scripted, error, Measure(task, client, outcome)), client));
        }

        if (results.Count == 0)
        {
            throw new InvalidOperationException("The dataset has no recording for the profile " + profile.Name + ".");
        }

        // Answers and segments count one by one, so that a task with many of them weighs more; the other numbers are means of the tasks.
        EvalMetrics total = new(
            Share(results.Sum(static item => item.Answers.ValidAnswers), results.Sum(static item => item.Answers.Answers)),
            Mean(static metrics => metrics.LintCleanRate),
            Mean(static metrics => metrics.OverflowRate),
            Share(results.Sum(static item => item.Answers.IntactSegments), results.Sum(static item => item.Answers.Segments)),
            Mean(static metrics => metrics.RubricScore),
            Mean(static metrics => metrics.Completed));
        return new EvalReport(profile.Name, results.Any(static item => item.Result.IsScripted), total, profile.FindMisses(total), [.. results.Select(static item => item.Result)]);

        double? Mean(Func<EvalMetrics, double?> value)
        {
            return results.Select(item => value(item.Result.Metrics)).Average();
        }
    }

    private static double? Share(int part, int whole)
    {
        return whole == 0 ? null : (double)part / whole;
    }

    private static EvalMetrics Measure(EvalTask task, AnswerObserver answers, Outcome? outcome)
    {
        int points = task.Rubric.Sum(static item => item.Points);
        int reached = outcome is null ? 0 : task.Rubric.Where(item => outcome.Text.Contains(item.Contains ?? item.Excludes!, StringComparison.OrdinalIgnoreCase) == (item.Contains is not null)).Sum(static item => item.Points);
        return new EvalMetrics(
            Share(answers.ValidAnswers, answers.Answers),
            outcome is null ? 0 : outcome.Findings.Any(static finding => finding.Severity >= DiagnosticSeverity.Warning) ? 0 : 1,
            outcome is null ? null : outcome.Findings.Any(static finding => s_overflowRules.Contains(finding.RuleId)) ? 1 : 0,
            Share(answers.IntactSegments, answers.Segments),
            (double)reached / points,
            outcome is { IsComplete: true } ? 1 : 0);
    }

    // A model that gives no usable answer in all of its tries has failed the task, and the run goes on.
    private static async Task<(Outcome? Outcome, string? Error)> TryRunAsync(EvalTask task, AnswerObserver client, EvalProfile profile, CancellationToken cancellationToken)
    {
        try
        {
            return (await RunAsync(task, client, profile.PromptProfile, cancellationToken).ConfigureAwait(false), null);
        }
        catch (PowerSharpAiException exception)
        {
            return (null, exception.Message);
        }
    }

    private static async Task<Outcome> RunAsync(EvalTask task, AnswerObserver client, AiPromptProfile prompts, CancellationToken cancellationToken)
    {
        switch (task.Kind)
        {
            case EvalTaskKind.Generation:
                GenerationResult generated = await PresentationAssistant.GenerateAsync(
                    task.Input.Prompt!, null, null, new GenerateOptions { Client = client, Profile = prompts, Language = task.Input.Language, MaxReviewRounds = 0 }, cancellationToken).ConfigureAwait(false);
                using (generated.Presentation)
                {
                    return Look(generated.Presentation, generated.Findings, generated.IsComplete);
                }

            case EvalTaskKind.AltText:
                using (Presentation deck = Build(task.Input, withPictures: true))
                {
                    HashSet<string> before = Lint(deck);
                    AltTextResult described = await PresentationAssistant.GenerateAltTextAsync(
                        deck, new AltTextOptions { Client = client, Profile = prompts, Language = task.Input.Language }, cancellationToken).ConfigureAwait(false);
                    Outcome outcome = Look(deck, [], described.IsComplete, before);

                    // Only the new texts count, not those that were on the slides before.
                    return outcome with { Text = string.Join('\n', deck.Slides.SelectMany(static slide => slide.Shapes.Shapes).Select(static shape => shape.AltText)) };
                }

            default:
                using (Presentation deck = Build(task.Input, withPictures: false))
                {
                    HashSet<string> before = Lint(deck);
                    TranslationResult translated = await PresentationAssistant.TranslateAsync(
                        deck, task.Input.Language, new TranslateOptions { Client = client, Profile = prompts }, cancellationToken).ConfigureAwait(false);
                    using (translated.Presentation)
                    {
                        return Look(translated.Presentation, translated.Findings, translated.IsComplete, before);
                    }
                }
        }
    }

    // What a deck has before a feature works on it, so that only the findings that the feature adds count.
    private static HashSet<string> Lint(Presentation deck)
    {
        return [.. new DeckLinter().Lint(deck).Findings.Select(NameOf)];
    }

    private static string NameOf(LintFinding finding)
    {
        return finding.RuleId + " " + finding.Ref;
    }

    private static Outcome Look(Presentation deck, IReadOnlyList<LintFinding> findings, bool isComplete, HashSet<string>? before = null)
    {
        string text = string.Join('\n', deck.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<VectorShape>().Select(static shape => shape.TextBody?.GetPlainText()));
        return new Outcome(text, [.. findings.Concat(new DeckLinter().Lint(deck).Findings).Where(finding => before?.Contains(NameOf(finding)) != true)], isComplete);
    }

    private static Presentation Build(EvalInput input, bool withPictures)
    {
        var deck = Presentation.Create();
        foreach (IReadOnlyList<string> texts in input.Slides!)
        {
            Slide slide = deck.Slides.Add(deck.Layouts[0]);
            VectorShape[] places = [.. slide.Shapes.Shapes.OfType<VectorShape>().Where(static shape => shape.TextBody is not null)];
            for (int i = 0; i < texts.Count; i++)
            {
                places[i].TextBody!.Paragraphs[0].Text = texts[i];
            }

            if (withPictures)
            {
                Shape picture = slide.Shapes.Shapes.AddPicture(
                    deck.Images.Add(Convert.FromBase64String(Pixel)).Reference, new Rect2D(Length.FromInches(1), Length.FromInches(5), Length.FromInches(2), Length.FromInches(1)));
                picture.AltText = null;
            }
        }

        return deck;
    }

    private sealed record Outcome(string Text, IReadOnlyList<LintFinding> Findings, bool IsComplete);
}
