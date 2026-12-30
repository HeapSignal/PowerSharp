// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;

namespace PowerSharp.Animation;

/// <summary>A condition that another node or a click fulfills.</summary>
/// <param name="node">The index of the node that has the condition.</param>
/// <param name="isEnd">Whether the node ends, and does not start.</param>
/// <param name="delay">The time between.</param>
/// <param name="isSync">Whether the condition is the one that ends a container without a duration.</param>
internal readonly struct TimeGraphListener(int node, bool isEnd, double delay, bool isSync = false)
{
    public int Node { get; } = node;

    public bool IsEnd { get; } = isEnd;

    public double Delay { get; } = delay;

    public bool IsSync { get; } = isSync;
}

/// <summary>A condition that waits for a click on a shape or for a bookmark.</summary>
/// <param name="condition">The condition.</param>
/// <param name="listener">What it does.</param>
internal readonly struct TimeGraphTrigger(TimeGraphCondition condition, TimeGraphListener listener)
{
    public TimeGraphCondition Condition { get; } = condition;

    public TimeGraphListener Listener { get; } = listener;
}

/// <summary>An effect of the slide.</summary>
/// <param name="node">The index of its node.</param>
/// <param name="shapeId">The shape that it animates, or <see langword="null"/>.</param>
/// <param name="class">Its class, or <see langword="null"/>.</param>
/// <param name="presetId">The number of its preset, or <see langword="null"/>.</param>
/// <param name="reference">Its ref, or <see langword="null"/> when the node has no ID.</param>
internal sealed class TimeGraphEffect(int node, uint? shapeId, EffectClass? @class, int? presetId, ElementRef? reference)
{
    public int Node { get; } = node;

    public uint? ShapeId { get; } = shapeId;

    public EffectClass? Class { get; } = @class;

    public int? PresetId { get; } = presetId;

    public ElementRef? Reference { get; } = reference;
}

/// <summary>The timing tree of a slide, compiled: every node with its times, its conditions and what it changes (FR-ANI-400). It is not changed after it was compiled, and it holds nothing of the presentation.</summary>
internal sealed partial class TimeGraph
{
    private readonly TimeGraphListener[]?[] _beginListeners;
    private readonly TimeGraphListener[]?[] _endListeners;

    private TimeGraph(TimeGraphNode[] nodes, TimeGraphEffect[] effects, uint slideId)
    {
        Nodes = nodes;
        Effects = effects;
        SlideId = slideId;
        _beginListeners = new TimeGraphListener[]?[nodes.Length];
        _endListeners = new TimeGraphListener[]?[nodes.Length];
    }

    /// <summary>Gets the nodes in document order; the root is the first.</summary>
    public TimeGraphNode[] Nodes { get; }

    /// <summary>Gets the effects in document order.</summary>
    public TimeGraphEffect[] Effects { get; }

    /// <summary>Gets the ID of the slide.</summary>
    public uint SlideId { get; }

    /// <summary>Gets the slots of the targets.</summary>
    public Slot[] Slots { get; private set; } = [];

    /// <summary>Gets the sequences that a click on the slide moves on.</summary>
    public int[] ClickSequences { get; private set; } = [];

    /// <summary>Gets the sequences that a click on a shape or a bookmark moves on.</summary>
    public int[] TriggerSequences { get; private set; } = [];

    /// <summary>Gets the conditions that wait for a click on the slide.</summary>
    public TimeGraphListener[] ClickListeners { get; private set; } = [];

    /// <summary>Gets the conditions that wait for the command that stops sounds.</summary>
    public TimeGraphListener[] SoundListeners { get; private set; } = [];

    /// <summary>Gets the conditions that wait for a click on a shape or a bookmark.</summary>
    public TimeGraphTrigger[] Triggers { get; private set; } = [];

    /// <summary>Gets what <see cref="TimelineOptions.ReducedMotion"/> changed, or <see langword="null"/>.</summary>
    public IReadOnlyList<ReducedMotionSubstitution>? Substitutions { get; private set; }

    /// <summary>Gets the conditions that wait for the start of a node.</summary>
    /// <param name="node">The index of the node.</param>
    /// <returns>The conditions.</returns>
    public ReadOnlySpan<TimeGraphListener> BeginListeners(int node)
    {
        return _beginListeners[node];
    }

    /// <summary>Gets the conditions that wait for the end of a node.</summary>
    /// <param name="node">The index of the node.</param>
    /// <returns>The conditions.</returns>
    public ReadOnlySpan<TimeGraphListener> EndListeners(int node)
    {
        return _endListeners[node];
    }

    /// <summary>Gets the text parts that a behavior goes through.</summary>
    /// <param name="node">The behavior.</param>
    /// <returns>The parts, or <see langword="null"/>.</returns>
    public IterationPlan? PlanOf(TimeGraphNode node)
    {
        return node.PlanNode < 0 ? null : Nodes[node.PlanNode].Iteration;
    }
}
