// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Formatting;

/// <summary>Changes the effects of auto shapes, connectors, pictures, groups and parts of charts (spec 10 section 12.4, FR-FMT-412; spec 16 section 12.3).</summary>
public sealed record SetEffectsOperation() : DeckOperation("setEffects")
{
    /// <summary>Gets the refs of the shapes and of the parts of charts.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets the effects.</summary>
    public required EffectsSpecJson Effects { get; init; }

    /// <summary>Gets whether effects that are not named keep their declared values; <see langword="true"/> when left out.</summary>
    public bool? Merge { get; init; }
}

internal static class SetEffectsOperations
{
    private static readonly ConditionalWeakTable<SetEffectsOperation, EffectsRequest> s_parsed = [];

    public static void Validate(SetEffectsOperation operation, ValidationContext context)
    {
        var request = EffectsRequest.Parse(new SpecReader(context), operation.Effects.Value, "/effects");
        foreach (FormatTarget found in FormatTarget.Resolve(context, operation.Targets))
        {
            (Shape? shape, ChartPath? part, string pointer, string target) = found;
            if (shape is null)
            {
                if (found.CheckPart(context, "effects") && ReplacesGraph(operation, request, FormatTarget.Declared(part!)?.Effects))
                {
                    ReportGraph(context, pointer, target);
                }

                continue;
            }

            if (!FormattingOperationErrors.IsFormattable(shape))
            {
                FormattingOperationErrors.UnsupportedKind(context, pointer, target, shape, "effects", shape is ChartShape ? "Give the chart in the frame or a part of it, such as " + target + "/chart/plotArea." : "Effects go with auto shapes, connectors, pictures, groups and parts of charts.");
            }
            else if (ReplacesGraph(operation, request, Declared(shape)))
            {
                ReportGraph(context, pointer, target);
            }
        }

        if (request is not null)
        {
            s_parsed.AddOrUpdate(operation, request);
        }
    }

    public static void Apply(SetEffectsOperation operation, ApplyContext context)
    {
        EffectsRequest request = s_parsed.TryGetValue(operation, out EffectsRequest? parsed) ? parsed : throw new System.InvalidOperationException("The effects were not parsed.");
        foreach (string target in operation.Targets)
        {
            if (FormatTarget.PartOf(context, target) is { } part)
            {
                FormatTarget.Change(context, part, format => format.Effects = request.Apply(
                    format.Effects, () => format.GetEffective().Effects.Value as EffectList ?? EffectList.Empty, operation.Merge != false));
                continue;
            }

            Shape shape = context.ResolveTarget<Shape>(target);
            var reference = ElementRef.Of(shape);
            context.ReportChanging(reference);
            EffectProperties? effects = request.Apply(
                Declared(shape), () => shape.GetEffectiveFormat().Effects.Value as EffectList ?? EffectList.Empty, operation.Merge != false);
            if (shape is ShapeGroup group)
            {
                group.Format.Effects = effects;
            }
            else
            {
                FormattingOperationErrors.FormatOf(shape)!.Effects = effects;
            }

            context.ReportChanged(reference);
        }
    }

    private static bool ReplacesGraph(SetEffectsOperation operation, EffectsRequest? request, EffectProperties? declared)
    {
        return request is { Inherit: false, None: false } && operation.Merge != false && declared is EffectDag;
    }

    private static void ReportGraph(ValidationContext context, string pointer, string target)
    {
        context.Report(
            "PSA1009", pointer, PsaCodes.Format("PSA1009", "The target has an effect graph, which cannot be edited effect by effect."), target,
            ["merge false", "effects none or inherit"], "effectDag", "Set merge to false to replace the graph, or remove it with \"none\" or \"inherit\".");
    }

    private static EffectProperties? Declared(Shape shape)
    {
        return shape is ShapeGroup group ? group.Format.Effects : FormattingOperationErrors.FormatOf(shape)?.Effects;
    }
}
