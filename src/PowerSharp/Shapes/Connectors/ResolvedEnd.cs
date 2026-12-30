// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

/// <summary>A direction on the slide along an axis; the values count quarter turns clockwise from the right.</summary>
internal enum RouteSide
{
    Right = 0,
    Bottom = 1,
    Left = 2,
    Top = 3,
}

/// <summary>An upright rectangle on the slide in EMU.</summary>
internal readonly record struct RouteBox(double Left, double Top, double Right, double Bottom);

/// <summary>One end of a connector on the slide (FR-SHP-181).</summary>
/// <param name="x">The x coordinate of the end in EMU.</param>
/// <param name="y">The y coordinate of the end in EMU.</param>
/// <param name="angle">The outward direction in radians, clockwise from the right.</param>
/// <param name="box">
/// The frame of the target shape on the slide without its rotation, which is what PowerPoint routes around; the point itself for a free end.
/// </param>
/// <param name="isAttached">Whether the end is at a connection site of a shape.</param>
internal readonly struct ResolvedEnd(double x, double y, double angle, RouteBox box, bool isAttached)
{
    public double X { get; } = x;

    public double Y { get; } = y;

    public double Angle { get; } = angle;

    public RouteBox Box { get; } = box;

    public bool IsAttached { get; } = isAttached;

    /// <summary>Gets the axis direction in which an elbow route leaves the end: the nearest one, and the next one clockwise at 45 degrees, as in PowerPoint.</summary>
    public RouteSide Side => (RouteSide)((int)Math.Floor((Angle / (Math.PI / 2.0)) + 0.5 + 1e-9) & 3);

    /// <summary>Makes a free end, which points toward the other end along the axis on which that is farther away, the horizontal one when both are equal.</summary>
    public static ResolvedEnd Free(double x, double y, double otherX, double otherY)
    {
        double dx = otherX - x;
        double dy = otherY - y;
        RouteSide side = Math.Abs(dx) >= Math.Abs(dy)
            ? dx < 0.0 ? RouteSide.Left : RouteSide.Right
            : dy < 0.0 ? RouteSide.Top : RouteSide.Bottom;
        return new ResolvedEnd(x, y, (int)side * (Math.PI / 2.0), new RouteBox(x, y, x, y), isAttached: false);
    }
}
