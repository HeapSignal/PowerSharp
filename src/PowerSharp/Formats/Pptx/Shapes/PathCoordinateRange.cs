// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// Keeps the coordinates of a path in 32 bits. The schema allows more, but PowerPoint repairs a file with a larger one (measured in PowerPoint 16.118.1 for macOS). A path with a coordinate space of its own keeps its
/// form, because the space gets smaller by the same factor; where that is not possible, the coordinate is cut at the limit.
/// </summary>
internal static class PathCoordinateRange
{
    private const long Limit = int.MaxValue;

    /// <summary>Gets a path that PowerPoint can read.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The path itself when all of its coordinates are in the range.</returns>
    internal static OutlinePath Fit(OutlinePath path)
    {
        long largest = Math.Max(path.Width, path.Height);
        bool hasGuide = false;
        foreach (GeometryValue value in path.Commands.SelectMany(GetLengths))
        {
            hasGuide |= value.IsGuide;
            largest = value.IsLiteral ? Math.Max(largest, Math.Abs(value.Literal)) : largest;
        }

        if (largest <= Limit)
        {
            return path;
        }

        // One factor for both directions, so that the angles of arcs stay right.
        decimal factor = path.Width > 0 && path.Height > 0 && !hasGuide ? (decimal)Limit / largest : 1;
        return path with
        {
            Width = ScaleSize(path.Width, factor),
            Height = ScaleSize(path.Height, factor),
            Commands = [.. path.Commands.Select(command => Scale(command, factor))],
        };
    }

    private static IEnumerable<GeometryValue> GetLengths(PathCommand command)
    {
        return command switch
        {
            MoveToCommand move => [move.Point.X, move.Point.Y],
            LineToCommand line => [line.Point.X, line.Point.Y],
            ArcToCommand arc => [arc.WidthRadius, arc.HeightRadius],
            QuadraticBezierToCommand quad => [quad.Control.X, quad.Control.Y, quad.End.X, quad.End.Y],
            CubicBezierToCommand cubic => [cubic.Control1.X, cubic.Control1.Y, cubic.Control2.X, cubic.Control2.Y, cubic.End.X, cubic.End.Y],
            _ => [],
        };
    }

    private static PathCommand Scale(PathCommand command, decimal factor)
    {
        return command switch
        {
            MoveToCommand move => new MoveToCommand(Scale(move.Point, factor)),
            LineToCommand line => new LineToCommand(Scale(line.Point, factor)),
            ArcToCommand arc => arc with { WidthRadius = Scale(arc.WidthRadius, factor), HeightRadius = Scale(arc.HeightRadius, factor) },
            QuadraticBezierToCommand quad => new QuadraticBezierToCommand(Scale(quad.Control, factor), Scale(quad.End, factor)),
            CubicBezierToCommand cubic => new CubicBezierToCommand(Scale(cubic.Control1, factor), Scale(cubic.Control2, factor), Scale(cubic.End, factor)),
            _ => command,
        };
    }

    private static GeometryPoint Scale(GeometryPoint point, decimal factor)
    {
        return new GeometryPoint(Scale(point.X, factor), Scale(point.Y, factor));
    }

    private static GeometryValue Scale(GeometryValue value, decimal factor)
    {
        return value.IsGuide ? value : GeometryValue.Of(Scale(value.Literal, factor));
    }

    // A size of 0 means the units of the shape, so a small one does not become 0. The writer of the attribute reports a negative one.
    private static long ScaleSize(long value, decimal factor)
    {
        return value <= 0 ? value : Math.Max(1, Scale(value, factor));
    }

    private static long Scale(long value, decimal factor)
    {
        return (long)Math.Clamp(Math.Round(value * factor, MidpointRounding.AwayFromZero), -Limit, Limit);
    }
}
