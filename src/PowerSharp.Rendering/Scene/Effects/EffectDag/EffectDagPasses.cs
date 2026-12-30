// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formatting;

namespace PowerSharp.Rendering.Scene;

/// <summary>One time that a shape is drawn for a graph of effects.</summary>
/// <param name="Effects">The effects that the shape has then.</param>
/// <param name="ShowsShape">Whether the shape is seen; otherwise only its outer shadow is.</param>
internal readonly record struct EffectDagPass(EffectList Effects, bool ShowsShape);

/// <summary>Divides a graph of effects into passes, from the bottom to the top (T24.24.03, FR-FMT-130, FR-SCN-183).</summary>
/// <remarks>
/// Measured in PowerPoint for Windows: every effect of a graph draws its own output only. Siblings lie above each other in the order of the file, so a shadow after a glow covers it, and a shadow at
/// the end of a chain is seen without the shape that casts it. A list cannot say either of the two.
/// </remarks>
internal static class EffectDagPasses
{
    /// <summary>Gets the passes.</summary>
    /// <param name="effects">The effects of a shape.</param>
    /// <returns>The passes, or <see langword="null"/> when the list of <see cref="EffectDagLinearizer"/> is as good or nothing better is known.</returns>
    internal static IReadOnlyList<EffectDagPass>? Find(EffectProperties effects)
    {
        if (effects is not EffectDag dag)
        {
            return null;
        }

        var graph = EffectDagGraph.Create(dag);
        if (graph.HasCycle || graph.HasUnsupportedNodes)
        {
            return null;
        }

        int root = EffectDagLinearizer.Unwrap(graph, graph.Root);
        IReadOnlyList<int> outputs = graph.Nodes[root].Kind == EffectDagNodeKind.Siblings ? graph.Nodes[root].Inputs : [root];
        var passes = new List<EffectDagPass>(outputs.Count);
        foreach (int output in outputs)
        {
            if (GetPass(graph, output) is not { } pass)
            {
                return null;
            }

            passes.Add(pass);
        }

        // One effect below the shape is a list, and so is an effect that changes what is seen.
        return passes is [] or [{ ShowsShape: true }] or [_, { Effects.IsEmpty: true, ShowsShape: true }] ? null : passes;
    }

    // An output is the shape itself, or a chain of effects that starts at the shape.
    private static EffectDagPass? GetPass(EffectDagGraph graph, int output)
    {
        int node = EffectDagLinearizer.Unwrap(graph, output);
        bool showsShape = true;
        EffectList list = EffectList.Empty;
        for (bool isTop = true; graph.Nodes[node].Kind == EffectDagNodeKind.Effect; isTop = false)
        {
            if (graph.Nodes[node].Effect is not DagListEffect { Effect: var effect })
            {
                return null;
            }

            // The list applies a soft edge before a blur and both before a shadow, and has one of each.
            switch (effect)
            {
                case { OuterShadow: { } shadow } when isTop && !EffectLayerPlanner.IsAnchored(shadow):
                    list = new EffectList(OuterShadow: shadow);
                    showsShape = false;
                    break;
                case { Blur: { } blur } when list is { Blur: null, SoftEdge: null }:
                    list = list with { Blur = blur };
                    break;
                case { SoftEdge: { } softEdge } when list.SoftEdge is null:
                    list = list with { SoftEdge = softEdge };
                    break;
                case { Glow: { } glow } when isTop && EffectDagLinearizer.IsShape(graph.Nodes[EffectDagLinearizer.Unwrap(graph, graph.Nodes[node].Inputs[0])]):
                    // The glow without the shape has no layer of its own; the shape is above it (IsCovered).
                    list = new EffectList(Glow: glow);
                    break;
                default:
                    return null;
            }

            node = EffectDagLinearizer.Unwrap(graph, graph.Nodes[node].Inputs[0]);
        }

        return EffectDagLinearizer.IsShape(graph.Nodes[node]) ? new EffectDagPass(list, showsShape) : null;
    }

    /// <summary>Tells whether the shape of every glow, which the graph does not show there, is below the shape itself.</summary>
    /// <param name="passes">The passes.</param>
    internal static bool IsCovered(IReadOnlyList<EffectDagPass> passes)
    {
        bool isCovered = true;
        foreach (EffectDagPass pass in passes)
        {
            isCovered = pass.Effects.Glow is null ? isCovered || pass is { Effects.IsEmpty: true } : false;
        }

        return isCovered;
    }
}
