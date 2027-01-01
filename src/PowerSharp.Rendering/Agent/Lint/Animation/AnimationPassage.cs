// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Animation;

namespace PowerSharp.Rendering.Lint;

/// <summary>A stretch of the show of a slide that a rule samples: a click step, or what a click on a shape starts.</summary>
/// <param name="Step">The click step.</param>
/// <param name="Begin">When it begins, in seconds since the start of the step.</param>
/// <param name="Seconds">How long it takes.</param>
/// <param name="Input">The clicks on shapes until then, or <see langword="null"/>.</param>
internal sealed record AnimationPassage(int Step, double Begin, double Seconds, TimelineInput? Input)
{
    /// <summary>
    /// Gets the steps of the main sequence, and the clicks of each interactive sequence one after the other: once before the first step and once when the last one is over, because a shape can be at
    /// another place then.
    /// </summary>
    /// <param name="timeline">The timeline of the slide.</param>
    /// <param name="timing">Its timing.</param>
    /// <param name="maxSeconds">The most seconds of a stretch, which an effect without an end has.</param>
    internal static IEnumerable<AnimationPassage> Of(SlideTimeline timeline, SlideTiming timing, double maxSeconds)
    {
        for (int step = 0; step <= timeline.ClickCount; step++)
        {
            yield return new AnimationPassage(step, 0, GetSeconds(timeline, step, maxSeconds), null);
        }

        foreach (InteractiveSequence sequence in timing.InteractiveSequences)
        {
            if (sequence.TriggerShape is not { } shape)
            {
                continue;
            }

            int clicks = Math.Max(1, sequence.Effects.Count(static effect => effect.Trigger == EffectTrigger.OnClick));
            foreach (int step in timeline.ClickCount == 0 ? [0] : (int[])[0, timeline.ClickCount])
            {
                double begin = GetSeconds(timeline, step, maxSeconds);
                var triggers = new List<SimulatedTrigger>(clicks);
                for (int click = 0; click < clicks; click++)
                {
                    triggers.Add(new SimulatedTrigger(step, TimeSpan.FromSeconds(begin), shape.Id, sequence.TriggerBookmark));
                    var input = new TimelineInput { Triggers = [.. triggers] };
                    double end = timeline.GetEffectRuns(input).Where(run => run.Step == step).Select(static run => (run.Begin + run.Duration) / 1000).DefaultIfEmpty(begin).Max();
                    double seconds = Math.Clamp(end - begin, 0, maxSeconds);
                    yield return new AnimationPassage(step, begin, seconds, input);
                    begin += seconds + 0.001;
                }
            }
        }
    }

    /// <summary>Gets the state at a time of the stretch.</summary>
    /// <param name="timeline">The timeline.</param>
    /// <param name="seconds">The seconds since the stretch began.</param>
    internal SlideAnimationState Evaluate(SlideTimeline timeline, double seconds)
    {
        return timeline.Evaluate(new TimelinePosition(Step, TimeSpan.FromSeconds(Begin + seconds)), Input);
    }

    private static double GetSeconds(SlideTimeline timeline, int step, double maxSeconds)
    {
        return Math.Min(timeline.GetStepDuration(step).Time?.TotalSeconds ?? maxSeconds, maxSeconds);
    }
}
