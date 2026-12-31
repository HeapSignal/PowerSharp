// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>Turns the corner points of a route into the geometry and place of a connector (spec 09 section 6.10, step 6).</summary>
internal static class RouteEmitter
{
    /// <summary>
    /// A route of one to four bends becomes <c>bentConnector2</c> to <c>bentConnector5</c>; a straight one becomes <c>bentConnector3</c>, so that it stays an elbow connector. A longer one
    /// gives <see langword="null"/>: it would need custom geometry, which PowerPoint does not accept in a connector. <paramref name="startSide"/> is the direction of the first segment.
    /// </summary>
    public static (PresetGeometry Geometry, ShapePose Pose)? Emit(IReadOnlyList<(long X, long Y)> points, RouteSide startSide)
    {
        if (points.Count > 6)
        {
            return null;
        }

        (double X, double Y)[] corners = [.. points.Select(static point => ((double)point.X, (double)point.Y))];
        if (corners.Length == 2)
        {
            (double x, double y) = ((corners[0].X + corners[1].X) / 2.0, (corners[0].Y + corners[1].Y) / 2.0);
            corners = [corners[0], (x, y), (x, y), corners[1]];
        }

        RoutedConnector bent = BentConnectorGeometry.Create(new ElbowRoute(startSide, corners));
        return (bent.Geometry, bent.Pose);
    }
}
