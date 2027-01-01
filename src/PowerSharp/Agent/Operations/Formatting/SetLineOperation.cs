// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Formatting;

/// <summary>Changes the line of auto shapes, connectors, pictures and parts of charts (spec 10 section 12.4, FR-FMT-411; spec 16 section 12.3).</summary>
public sealed record SetLineOperation() : DeckOperation("setLine")
{
    /// <summary>Gets the refs of the shapes and of the parts of charts.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets the line.</summary>
    public required LineSpecJson Line { get; init; }
}

internal static class SetLineOperations
{
    private static readonly ConditionalWeakTable<SetLineOperation, LineRequest> s_parsed = [];

    public static void Validate(SetLineOperation operation, ValidationContext context)
    {
        var request = LineRequest.Parse(new SpecReader(context), operation.Line.Value, "/line");
        foreach (FormatTarget found in FormatTarget.Resolve(context, operation.Targets))
        {
            (Shape? shape, ChartPath? part, string pointer, string target) = found;
            if (shape is null)
            {
                _ = found.CheckPart(context, "line");
                continue;
            }

            if (shape is not (VectorShape or Connector or PictureShape))
            {
                FormattingOperationErrors.UnsupportedKind(
                    context, pointer, target, shape, "line", shape switch
                    {
                        ShapeGroup => "Give the shapes inside the group.",
                        ChartShape => "Give the chart in the frame or a part of it, such as " + target + "/chart/plotArea.",
                        _ => "Use setBorders for tables.",
                    });
            }
        }

        if (request is not null)
        {
            s_parsed.AddOrUpdate(operation, request);
        }
    }

    public static void Apply(SetLineOperation operation, ApplyContext context)
    {
        LineRequest request = s_parsed.TryGetValue(operation, out LineRequest? parsed) ? parsed : throw new System.InvalidOperationException("The line was not parsed.");
        foreach (string target in operation.Targets)
        {
            if (FormatTarget.PartOf(context, target) is { } part)
            {
                FormatTarget.Change(context, part, format => format.Line = request.Change(format.Line));
                continue;
            }

            Shape shape = context.ResolveTarget<Shape>(target);
            var reference = ElementRef.Of(shape);
            context.ReportChanging(reference);
            ShapeFormat format = FormattingOperationErrors.FormatOf(shape)!;
            format.Line = request.Change(format.Line);
            context.ReportChanged(reference);
        }
    }
}
