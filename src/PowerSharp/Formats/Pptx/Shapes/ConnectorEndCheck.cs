// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// Reports the connector ends of a tree that was read that name a shape the tree does not have, or a site the geometry of the shape does not have (<c>PS0908</c>, FR-SHP-182).
/// The ends stay as they are.
/// </summary>
/// <remarks>
/// It runs when the IDs of the whole tree are settled, since a connector may come before its shapes. A shape without a geometry of its own is not looked at closer: it takes
/// that of its layout, which may not have been read yet.
/// </remarks>
internal static class ConnectorEndCheck
{
    // The number of sites does not depend on the size.
    private static readonly Length s_any = Length.FromInches(1);

    /// <summary>Checks the glued connectors of a tree.</summary>
    /// <param name="connectors">The connectors with their places in the file.</param>
    /// <param name="diagnostics">Receives the reports.</param>
    /// <param name="partName">The name of the part.</param>
    public static void Run(List<(Connector Connector, DiagnosticLocation Location)> connectors, DiagnosticsReporter diagnostics, string? partName)
    {
        foreach ((Connector connector, DiagnosticLocation location) in connectors)
        {
            Check(connector, connector.Start, "start", location);
            Check(connector, connector.End, "end", location);
        }

        void Check(Connector connector, ConnectionEnd? end, string side, DiagnosticLocation location)
        {
            if (end is { } glue && !IsKnown(connector, glue))
            {
                diagnostics.Report(
                    DiagnosticDescriptors.ConnectorEndReferencesMissingShape,
                    location,
                    default,
                    string.Concat("PS0908:", side, ":", string.Concat(partName, ":", MessageText.Invariant(connector.Id))));
            }
        }
    }

    private static bool IsKnown(Connector connector, ConnectionEnd glue)
    {
        if (ConnectionResolver.FindTarget(connector, glue) is not { } target)
        {
            return false;
        }

        ShapeGeometry? geometry = SketchedGeometry.FindBent(target) ?? target.DeclaredGeometry;
        return geometry is null || (uint)glue.SiteIndex < (uint)GeometryEvaluator.Evaluate(geometry, s_any, s_any).ConnectionSites.Count;
    }
}
