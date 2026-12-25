// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Rendering;

/// <summary>Sets how shapes are drawn in grayscale and in black and white (spec 24 section 12.2, FR-SCN-522); the same as <see cref="Shape.GrayscaleMode"/>.</summary>
public sealed record SetBlackWhiteModeOperation() : DeckOperation("setBlackWhiteMode")
{
    /// <summary>Gets the refs of the shapes.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>
    /// Gets the mode, or <see langword="null"/> to remove it, so that the shape has the mode of its group, else <see cref="GrayscaleMode.Automatic"/>.
    /// <see cref="GrayscaleMode.Unknown"/> cannot be set.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    [JsonConverter(typeof(BlackWhiteModeConverter))]
    public required GrayscaleMode? Mode { get; init; }
}

internal sealed class BlackWhiteModeConverter() : JsonStringEnumConverter<GrayscaleMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class BlackWhiteModeOperations
{
    /// <summary>The modes that can be set, as the operation writes them.</summary>
    internal static string[] Names { get; } =
        [.. Enumerable.Range((int)GrayscaleMode.Color, (int)GrayscaleMode.Hidden + 1).Select(static mode => JsonNamingPolicy.CamelCase.ConvertName(((GrayscaleMode)mode).ToString()))];

    public static void Validate(SetBlackWhiteModeOperation operation, ValidationContext context)
    {
        if (operation.Mode is { } mode && (uint)mode > (uint)GrayscaleMode.Hidden)
        {
            context.Report(
                PsaCodes.SchemaViolation, "/mode", "The mode is not one that can be set.", null, Names, JsonNamingPolicy.CamelCase.ConvertName(mode.ToString()),
                "Give one of the modes, such as automatic, or null to remove the mode of the shapes.");
        }

        if (operation.Targets.Count == 0)
        {
            context.Report(PsaCodes.SchemaViolation, "/targets", "targets is empty; list the refs of one or more shapes.", null, ["one or more shape refs"], "none", "Give targets as a list of shape refs such as slide:257/shape:4.");
        }

        for (int i = 0; i < operation.Targets.Count; i++)
        {
            _ = context.TryResolveTarget(operation.Targets[i], "/targets/" + i.ToString(CultureInfo.InvariantCulture), out Shape? _);
        }
    }

    public static void Apply(SetBlackWhiteModeOperation operation, ApplyContext context)
    {
        foreach (Shape shape in ShapeTargets.Of(context, operation.Targets))
        {
            if (shape.GrayscaleMode != operation.Mode)
            {
                shape.GrayscaleMode = operation.Mode;
                context.ReportChanged(ElementRef.Of(shape));
            }
        }
    }
}
