// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Animation;

// The trigger of an effect (T20.11.03, FR-ANI-141, FR-ANI-150).
public sealed partial class AnimationEffect
{
    /// <summary>
    /// Gets or sets what starts the effect. A change puts the effects into other groups, as in PowerPoint: the effects after it that start with or after it stay with it, and the groups that
    /// follow start when those before them end.
    /// </summary>
    public EffectTrigger Trigger
    {
        get
        {
            if (Node.Parent is TimeNode { Parent: TimeNode { Parent: SequenceTimeNode sequence } click } group)
            {
                return GroupBuilder.TriggerOf(Node, sequence.Children.IndexOf(click), click.Children.IndexOf(group) == 0, group.Children.IndexOf(Node));
            }

            return GroupBuilder.TriggerOf(Node);
        }

        set
        {
            ModelProperty.ThrowIfUndefined(value, nameof(value));
            SequenceTimeNode sequence = SequenceNode() ?? throw Removed();
            _timing.ThrowIfNotCanonical();
            if (Trigger == value)
            {
                return;
            }

            using var batch = ChangeBatch.Begin(_timing);
            var groups = new GroupBuilder(sequence);
            groups.Entries[groups.IndexOf(Node)] = new GroupBuilder.Entry(Node, value);
            groups.Apply();
        }
    }

    /// <summary>Gives several effects of one sequence other triggers in one step, which regroups the sequence once.</summary>
    /// <param name="changes">The effects and their triggers.</param>
    internal static void SetTriggers(IReadOnlyList<(AnimationEffect Effect, EffectTrigger Trigger)> changes)
    {
        if (changes.Count == 0)
        {
            return;
        }

        SlideTiming timing = changes[0].Effect._timing;
        SequenceTimeNode sequence = changes[0].Effect.SequenceNode() ?? throw Removed();
        timing.ThrowIfNotCanonical();
        using var batch = ChangeBatch.Begin(timing);
        var groups = new GroupBuilder(sequence);
        foreach ((AnimationEffect effect, EffectTrigger trigger) in changes)
        {
            groups.Entries[groups.IndexOf(effect.Node)] = new GroupBuilder.Entry(effect.Node, trigger);
        }

        groups.Apply();
    }
}
