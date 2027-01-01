// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Formatting;

/// <summary>Sets the fill of auto shapes, connectors, pictures, groups and parts of charts (spec 10 section 12.4, FR-FMT-410; spec 16 section 12.3).</summary>
public sealed record SetFillOperation() : DeckOperation("setFill")
{
    /// <summary>Gets the refs of the shapes and of the parts of charts.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets the fill.</summary>
    public required FillSpecJson Fill { get; init; }
}

internal static class SetFillOperations
{
    private static readonly ConditionalWeakTable<SetFillOperation, FillRequest> s_parsed = [];

    public static void Validate(SetFillOperation operation, ValidationContext context)
    {
        var request = FillRequest.Parse(new SpecReader(context), operation.Fill.Value, "/fill", FillUse.Shape);
        foreach (FormatTarget found in FormatTarget.Resolve(context, operation.Targets))
        {
            (Shape? shape, ChartPath? part, string pointer, string target) = found;
            if (shape is null)
            {
                if (found.CheckPart(context, "fill"))
                {
                    CheckPartFill(context, request, pointer, target);
                }

                continue;
            }

            if (!FormattingOperationErrors.IsFormattable(shape))
            {
                FormattingOperationErrors.UnsupportedKind(context, pointer, target, shape, "fill", shape is ChartShape ? "Give the chart in the frame or a part of it, such as " + target + "/chart/plotArea." : "Use setTableStyle or setCellFormat for tables.");
            }
            else if (request?.Background == true && shape is not VectorShape)
            {
                FormattingOperationErrors.UnsupportedKind(context, pointer, target, shape, "background fill", "The fill \"background\" goes with auto shapes.");
            }
            else if (request?.Fill is PowerSharp.Formatting.GroupFill && shape.ContainingGroup is null)
            {
                context.Report(
                    "PSA1013", pointer, PsaCodes.Format("PSA1013", "The shape is not in a group."), target, ["a shape in a group"], shape.GetType().Name,
                    "Give a fill of its own, or group the shape first.");
            }
        }

        if (request is not null)
        {
            s_parsed.AddOrUpdate(operation, request);
        }
    }

    private static void CheckPartFill(ValidationContext context, FillRequest? request, string pointer, string target)
    {
        string? why = request switch
        {
            { Background: true } => "The fill \"background\" goes with auto shapes.",
            { Fill: PowerSharp.Formatting.GroupFill } => "The fill \"group\" goes with shapes in a group.",
            { Picture.Mode: "cover" or "contain" } => "The size of a part of a chart is not known, so an image cannot cover it or be contained in it.",
            _ => null,
        };
        if (why is not null)
        {
            context.Report(
                "PSA1008", pointer, PsaCodes.Format("PSA1008", why), target, ["a color", "none", "inherit", "a gradient, pattern or picture"], null,
                "Give another fill; a picture takes the mode stretch or tile.");
        }
    }

    public static void Apply(SetFillOperation operation, ApplyContext context)
    {
        FillRequest request = s_parsed.TryGetValue(operation, out FillRequest? parsed) ? parsed : throw new System.InvalidOperationException("The fill was not parsed.");
        foreach (string target in operation.Targets)
        {
            if (FormatTarget.PartOf(context, target) is { } part)
            {
                FormatTarget.Change(context, part, format => format.Fill = request.Resolve(context, null));
                continue;
            }

            Shape shape = context.ResolveTarget<Shape>(target);
            var reference = ElementRef.Of(shape);
            context.ReportChanging(reference);
            if (shape is ShapeGroup group)
            {
                group.Format.Fill = request.Resolve(context, FormattingOperationErrors.BoxOf(shape));
            }
            else
            {
                if (shape is VectorShape auto)
                {
                    auto.FillsLikeBackground = request.Background;
                }

                FormattingOperationErrors.FormatOf(shape)!.Fill = request.Resolve(context, FormattingOperationErrors.BoxOf(shape));
            }

            context.ReportChanged(reference);
        }
    }
}
