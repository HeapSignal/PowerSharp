// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Objects;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Objects;

/// <summary><c>convertLegacyDiagram</c>: turns a diagram of Office 2003 and earlier into shapes or a SmartArt diagram (spec 15 section 12.3).</summary>
public sealed record ConvertLegacyDiagramOperation() : DeckOperation("convertLegacyDiagram")
{
    /// <summary>Gets the diagram.</summary>
    public required string Target { get; init; }

    /// <summary>Gets what it becomes.</summary>
    public required LegacyDiagramForm To { get; init; }
}

/// <summary>What a diagram of Office 2003 becomes.</summary>
[JsonConverter(typeof(LegacyDiagramFormConverter))]
public enum LegacyDiagramForm
{
    /// <summary>A group of shapes that look like the diagram.</summary>
    Group,

    /// <summary>A SmartArt diagram with the text and the levels of the nodes.</summary>
    SmartArt,
}

internal sealed class LegacyDiagramFormConverter() : JsonStringEnumConverter<LegacyDiagramForm>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class ConvertLegacyDiagramOperations
{
    internal static void Validate(ConvertLegacyDiagramOperation operation, ValidationContext context)
    {
        if (ObjectOperationSupport.Target<LegacyDiagramShape>(operation.Target, context, "a legacy diagram") is not { } frame)
        {
            return;
        }

        if (operation.To == LegacyDiagramForm.SmartArt && !frame.CanConvertToSmartArt(out string? reason))
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.WrongDiagram, "/to", reason, operation.Target, ["group"], frame.DiagramKind.ToString());
        }
        else if (operation.To == LegacyDiagramForm.Group && !frame.CanConvertToGroup())
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.WrongKind, "/target", "Nothing of the diagram can be converted to shapes.", operation.Target, ["a diagram with shapes"], frame.DiagramKind.ToString());
        }
    }

    internal static void Apply(ConvertLegacyDiagramOperation operation, ApplyContext context)
    {
        LegacyDiagramShape frame = context.ResolveTarget<LegacyDiagramShape>(operation.Target);
        var before = ElementRef.Of(frame);
        Shape converted = operation.To == LegacyDiagramForm.SmartArt ? frame.ConvertToSmartArt() : frame.ConvertToGroup();
        var after = ElementRef.Of(converted);
        if (after == before)
        {
            context.ReportChanged(after);
            return;
        }

        context.ReportDeleted(before);
        context.ReportCreated(after);
    }
}
