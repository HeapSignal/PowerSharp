// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.AgentInterface.Lint.Shapes;

/// <summary>PSL0911: an adjust value whose name the preset of the shape does not define. It changes nothing, and PowerPoint repairs the file.</summary>
internal sealed class UnknownAdjustmentRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0911", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach (Shape shape in ShapeRules.AllOf(context))
        {
            if (shape.CurrentGeometry is PresetGeometry { Preset: not PresetShape.Unknown, Adjustments.Count: > 0 } geometry)
            {
                CheckGeometry(context, shape, geometry);
            }
        }
    }

    private static void CheckGeometry(LintContext context, Shape shape, PresetGeometry geometry)
    {
        var program = GuideProgram.ForPreset(geometry.Preset);
        if (FirstUnknown(program, geometry.Adjustments) is not { } name)
        {
            return;
        }

        ShapePlacement frame = shape.GetEffectiveFrame().Value;
        var kept = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (AdjustmentInfo info in geometry.DescribeAdjustments(frame.Width, frame.Height).Where(info => GeometryEvaluator.FindDeclared(geometry.Adjustments, info.Name) >= 0))
        {
            // The preset limits the value in the same way when it draws the shape.
            kept[info.Name] = Limit(geometry.GetAdjustment(info.Name), info.Minimum, info.Maximum);
        }

        var reference = ElementRef.Of(shape);
        bool canFix = SetGeometryOperations.HasGeometry(shape) && !ShapeRules.IsLocked(shape, ShapeLockFlags.AdjustHandles);
        context.Report(
            reference,
            "The preset {preset} has no adjust value {name}.",
            [new LintValue("preset", geometry.Token), new LintValue("name", name)],
            canFix ? [new SetGeometryOperation { Target = reference.ToString(), ResetAdjustments = true, Adjustments = kept.Count == 0 ? null : kept }] : null);
    }

    private static string? FirstUnknown(GuideProgram program, IReadOnlyList<GeometryGuide> guides)
    {
        return guides.Select(static guide => guide.Name).FirstOrDefault(name => !PresetGuideList.IsDefined(program, name));
    }

    private static long Limit(long value, long? minimum, long? maximum)
    {
        value = minimum is { } least && value < least ? least : value;
        return maximum is { } most && value > most ? most : value;
    }
}
