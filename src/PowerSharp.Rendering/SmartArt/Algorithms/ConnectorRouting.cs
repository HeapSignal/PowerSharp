// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The side of a shape at which a connector ends. A bend leaves a side at a right angle.</summary>
internal enum ConnectorSide
{
    /// <summary>A corner, the center or a point that is no middle of a side.</summary>
    None,
    Left,
    Right,
    Top,
    Bottom,
}

/// <summary>An end of a connector in millimeters.</summary>
internal readonly record struct ConnectorPoint(double X, double Y, ConnectorSide Side = ConnectorSide.None);

/// <summary>What a connector looks like, lengths in millimeters.</summary>
/// <param name="Routing">The route.</param>
/// <param name="Dimension">Whether it is a line, an arrow with an area or the shape of the definition.</param>
/// <param name="Shape">The shape type of the definition when it is a preset, or <see langword="null"/>.</param>
/// <param name="HasBeginArrow">Whether it has an arrowhead at its begin.</param>
/// <param name="HasEndArrow">Whether it has an arrowhead at its end.</param>
/// <param name="Height">The height, which an arrow with an area fills.</param>
/// <param name="Stem">The thickness of the stem.</param>
/// <param name="HeadWidth">The extent of the head along the connector (<c>wArH</c>).</param>
/// <param name="HeadHeight">The extent of the head across the connector (<c>hArH</c>).</param>
/// <param name="BendPoint">Which end the elbow of a bend is counted from.</param>
/// <param name="BendDistance">How far the elbow is from that end.</param>
/// <param name="Diameter">The circle that a curve follows, negative for counterclockwise, or 0 for one around the two ends.</param>
internal readonly record struct ConnectorLook(
    DiagramConnectorRouting Routing,
    DiagramConnectorDimension Dimension,
    PresetShape? Shape,
    bool HasBeginArrow,
    bool HasEndArrow,
    double Height,
    double Stem,
    double HeadWidth,
    double HeadHeight,
    DiagramBendPoint BendPoint,
    double BendDistance,
    double Diameter = 0);

/// <summary>All that decides the way of a connector: <see cref="ConnectorRouting"/> draws it from this.</summary>
/// <param name="Look">The parameters and constraints of the connector.</param>
/// <param name="From">Where it begins.</param>
/// <param name="To">Where it ends.</param>
/// <param name="BeginPadding">The distance from its begin.</param>
/// <param name="EndPadding">The distance from its end.</param>
internal readonly record struct ConnectorPath(ConnectorLook Look, ConnectorPoint From, ConnectorPoint To, double BeginPadding, double EndPadding)
{
    /// <summary>Makes the geometry.</summary>
    internal ShapeGeometry Draw()
    {
        return ConnectorRouting.Route(Look, From, To, BeginPadding, EndPadding).Geometry!;
    }
}

/// <summary>The box, the rotation and the geometry of a connector.</summary>
/// <param name="CenterX">The center of the box.</param>
/// <param name="CenterY">The center of the box.</param>
/// <param name="Width">The width before the rotation.</param>
/// <param name="Height">The height before the rotation.</param>
/// <param name="Rotation">The rotation in degrees.</param>
/// <param name="Geometry">The geometry, or <see langword="null"/> when only the place was asked for.</param>
internal readonly record struct ConnectorRoute(double CenterX, double CenterY, double Width, double Height, double Rotation, ShapeGeometry? Geometry);

/// <summary>Turns two ends into a shape as PowerPoint 16.0 build 20625 draws it (FR-SMA-177, docs/smartart/engine-notes.md).</summary>
internal static class ConnectorRouting
{
    // PowerPoint draws an arrow without a height, a stem or a head this thick, in millimeters.
    private const double LeastThickness = 0.1;

    // The box of a bend is at least this wide and high; its path starts half as far inside.
    private const double LeastBendBox = 2.54;

    // The end of a bend that is less off the axis is straight.
    private const double Straight = 1e-6;

    private const int MostPoints = 4;

    /// <summary>Routes a connector.</summary>
    /// <param name="look">What it looks like.</param>
    /// <param name="from">Its begin before the padding.</param>
    /// <param name="to">Its end before the padding.</param>
    /// <param name="beginPadding">The distance that it keeps from the begin.</param>
    /// <param name="endPadding">The distance that it keeps from the end.</param>
    /// <param name="draws">Whether to make the geometry too, or only the box and the turn.</param>
    internal static ConnectorRoute Route(ConnectorLook look, ConnectorPoint from, ConnectorPoint to, double beginPadding, double endPadding, bool draws = true)
    {
        return look.Shape is not null ? Line(look, from, to, beginPadding, endPadding, draws) : look.Routing switch
        {
            DiagramConnectorRouting.Bend => Bend(look, from, to, beginPadding, endPadding, draws),
            DiagramConnectorRouting.Curve or DiagramConnectorRouting.LongCurve => Curve(look, from, to, beginPadding, endPadding, draws),
            _ => Line(look, from, to, beginPadding, endPadding, draws),
        };
    }

    internal static double Distance(ConnectorPoint from, ConnectorPoint to)
    {
        return Math.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)));
    }

    private static ConnectorRoute Line(ConnectorLook look, ConnectorPoint from, ConnectorPoint to, double beginPadding, double endPadding, bool draws)
    {
        double distance = Distance(from, to);
        double length = Math.Max(0, distance - beginPadding - endPadding);
        double part = distance > 0 ? (beginPadding + (length / 2)) / distance : 0;
        double x = from.X + ((to.X - from.X) * part);
        double y = from.Y + ((to.Y - from.Y) * part);
        double degrees = DeterministicMath.Atan2(to.Y - from.Y, to.X - from.X) * 180 / Math.PI;
        degrees = degrees < 0 ? degrees + 360 : degrees;
        if (look.Shape is { } shape)
        {
            return new ConnectorRoute(x, y, length, look.Height, degrees, draws ? PresetGeometry.Create(shape) : null);
        }

        if (look.Dimension == DiagramConnectorDimension.OneDimensional)
        {
            return new ConnectorRoute(x, y, length, look.Height, degrees, draws ? Path(length, look.Height, (0, look.Height / 2), [(length, look.Height / 2)]) : null);
        }

        double stem = Math.Max(LeastThickness, look.Stem);
        if (look.Dimension == DiagramConnectorDimension.Custom)
        {
            return new ConnectorRoute(x, y, length, look.Height, degrees, draws ? PresetGeometry.Create(PresetShape.Rectangle) : null);
        }

        if (!look.HasBeginArrow && !look.HasEndArrow)
        {
            return new ConnectorRoute(x, y, length, stem, degrees, draws ? PresetGeometry.Create(PresetShape.Rectangle) : null);
        }

        double height = Math.Max(stem, Math.Max(LeastThickness, look.HeadHeight));
        PresetGeometry? arrow = !draws ? null : PresetGeometry.Create(look.HasBeginArrow ? look.HasEndArrow ? PresetShape.LeftRightArrow : PresetShape.LeftArrow : PresetShape.RightArrow);

        // A head takes at most half of the arrow, and its adjustment counts in the shorter side.
        double head = Math.Min(Math.Max(LeastThickness, look.HeadWidth), length / 2);
        double shorter = Math.Min(length, height);
        return new ConnectorRoute(x, y, length, height, degrees, arrow is null ? null : OutputGeometry.Adjust(arrow, [stem / height, shorter > 0 ? head / shorter : 0.5]));
    }

    // A half circle over the ends: clockwise for curve and counterclockwise for longCurve; with diam the shorter arc of a circle of that size, counterclockwise
    // for a negative one, and for longCurve the rest of that circle, the other way round. The paddings are lengths on the circle.
    private static ConnectorRoute Curve(ConnectorLook look, ConnectorPoint from, ConnectorPoint to, double beginPadding, double endPadding, bool draws)
    {
        double distance = Distance(from, to);
        double radius = distance / 2;
        double x = (from.X + to.X) / 2;
        double y = (from.Y + to.Y) / 2;
        double arc = 180;
        bool isClockwise = look.Routing == DiagramConnectorRouting.Curve;
        if (look.Diameter != 0 && distance > 0)
        {
            radius = Math.Max(radius, Math.Abs(look.Diameter) / 2);
            isClockwise = look.Diameter > 0;
            double off = Math.Sqrt(Math.Max(0, (radius * radius) - (distance * distance / 4))) / distance * (isClockwise ? 1 : -1);
            (x, y) = (x - ((to.Y - from.Y) * off), y + ((to.X - from.X) * off));
            arc = double.RadiansToDegrees(2 * DeterministicMath.Asin(Math.Min(1, distance / 2 / radius)));
            if (look.Routing == DiagramConnectorRouting.LongCurve)
            {
                (arc, isClockwise) = (360 - arc, !isClockwise);
            }
        }

        if (look.Dimension == DiagramConnectorDimension.Custom || radius <= 0)
        {
            return new ConnectorRoute(x, y, radius * 2, radius * 2, 0, draws ? PresetGeometry.Create(PresetShape.Rectangle) : null);
        }

        double turn = isClockwise ? 1 : -1;
        double begin = DeterministicMath.Atan2(from.Y - y, from.X - x) * 180 / Math.PI;
        double cut = double.RadiansToDegrees(beginPadding / radius);
        double sweep = Math.Max(0, arc - cut - double.RadiansToDegrees(endPadding / radius)) * turn;
        double start = Turn(begin + (cut * turn));
        double end = Turn(start + sweep);
        if (look.Dimension == DiagramConnectorDimension.OneDimensional)
        {
            if (!draws)
            {
                return new ConnectorRoute(x, y, radius * 2, radius * 2, 0, null);
            }

            (double sine, double cosine) = DeterministicMath.SinCosDegrees(start);
            var size = GeometryValue.Of(Emu(radius));
            return new ConnectorRoute(x, y, radius * 2, radius * 2, 0, Path(
                radius * 2,
                radius * 2,
                (radius + (cosine * radius), radius + (sine * radius)),
                [],
                new ArcToCommand(size, size, GeometryValue.Of(Angle(start)), GeometryValue.Of(Angle(sweep)))));
        }

        double stem = Math.Max(LeastThickness, look.Stem);
        if (!look.HasBeginArrow && !look.HasEndArrow)
        {
            double band = (radius * 2) + (stem / 2);
            return new ConnectorRoute(x, y, band, band, 0, draws ? Adjust(PresetShape.BlockArc, Angle(isClockwise ? start : end), Angle(isClockwise ? end : start), Part(stem / band)) : null);
        }

        double head = double.RadiansToDegrees(2 * DeterministicMath.Asin(Math.Min(1, Math.Max(LeastThickness, look.HeadWidth) / 2 / radius)));
        double headHeight = Math.Max(LeastThickness, look.HeadHeight);
        double box = (radius * 2) + headHeight + (stem / 2);
        long thickness = Part(stem / box);
        long reach = Part(Math.Max(0, headHeight - (stem / 2)) / box);
        PresetGeometry? geometry = (look.HasBeginArrow, look.HasEndArrow) switch
        {
            _ when !draws => null,
            (true, true) when isClockwise => Adjust(PresetShape.LeftRightCircularArrow, thickness, Angle(head), Angle(Turn(end - head)), Angle(Turn(start + head)), reach),
            (true, true) => Adjust(PresetShape.LeftRightCircularArrow, thickness, Angle(head), Angle(Turn(start + head)), Angle(Turn(end - head)), reach),
            (true, false) when isClockwise => Adjust(PresetShape.LeftCircularArrow, thickness, Angle(head), Angle(Turn(start + head)), Angle(end), reach),
            (true, false) => Adjust(PresetShape.CircularArrow, thickness, Angle(head), Angle(Turn(start - head)), Angle(end), reach),
            _ when isClockwise => Adjust(PresetShape.CircularArrow, thickness, Angle(head), Angle(Turn(end - head)), Angle(start), reach),
            _ => Adjust(PresetShape.LeftCircularArrow, thickness, Angle(head), Angle(Turn(end + head)), Angle(start), reach),
        };
        return new ConnectorRoute(x, y, box, box, 0, geometry);
    }

    private static ConnectorRoute Bend(ConnectorLook look, ConnectorPoint from, ConnectorPoint to, double beginPadding, double endPadding, bool draws)
    {
        // The two ends and at most two corners.
        Span<(double X, double Y)> room = stackalloc (double X, double Y)[MostPoints];
        int count = Corners(look, from, to, room[1..]) + 1;
        (room[0], room[count++]) = ((from.X, from.Y), (to.X, to.Y));
        Span<(double X, double Y)> points = room[..Distinct(room[..count])];

        points = Shorten(points, beginPadding);
        points.Reverse();
        points = Shorten(points, endPadding);
        points.Reverse();
        (double left, double top, double right, double bottom) = (points[0].X, points[0].Y, points[0].X, points[0].Y);
        foreach ((double x, double y) in points)
        {
            (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
        }

        double width = right - left;
        double height = bottom - top;
        if (look.Dimension == DiagramConnectorDimension.Custom)
        {
            return new ConnectorRoute(left + (width / 2), top + (height / 2), width, height, 0, draws ? PresetGeometry.Create(PresetShape.Rectangle) : null);
        }

        if (width < LeastBendBox)
        {
            (left, width) = (left - (LeastBendBox / 2), LeastBendBox);
        }

        if (height < LeastBendBox)
        {
            (top, height) = (top - (LeastBendBox / 2), LeastBendBox);
        }

        if (!draws)
        {
            return new ConnectorRoute(left + (width / 2), top + (height / 2), width, height, 0, null);
        }

        var lines = new (double X, double Y)[points.Length - 1];
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = (points[i + 1].X - left, points[i + 1].Y - top);
        }

        return new ConnectorRoute(left + (width / 2), top + (height / 2), width, height, 0, Path(width, height, (points[0].X - left, points[0].Y - top), lines));
    }

    // Leaves out each point that is where the one before it is, and tells how many are left.
    private static int Distinct(Span<(double X, double Y)> points)
    {
        int count = 1;
        for (int i = 1; i < points.Length; i++)
        {
            if (Math.Abs(points[i].X - points[count - 1].X) > Straight || Math.Abs(points[i].Y - points[count - 1].Y) > Straight)
            {
                points[count++] = points[i];
            }
        }

        return count;
    }

    // The corners between the ends; none when the sides do not face each other, which gives a slanted line.
    private static int Corners(ConnectorLook look, ConnectorPoint from, ConnectorPoint to, Span<(double X, double Y)> corners)
    {
        double x = to.X - from.X;
        double y = to.Y - from.Y;
        bool leaves = Goes(from.Side, x, y);
        bool arrives = Goes(to.Side, -x, -y);
        if (!leaves || !arrives || Math.Abs(x) < Straight || Math.Abs(y) < Straight)
        {
            return 0;
        }

        bool startsAcross = from.Side is ConnectorSide.Left or ConnectorSide.Right;
        bool endsAcross = to.Side is ConnectorSide.Left or ConnectorSide.Right;
        if (startsAcross != endsAcross)
        {
            corners[0] = startsAcross ? (to.X, from.Y) : (from.X, to.Y);
            return 1;
        }

        double length = Math.Abs(startsAcross ? x : y);
        double at = look.BendPoint switch
        {
            DiagramBendPoint.Begin => look.BendDistance,
            DiagramBendPoint.End => length - look.BendDistance,
            _ => length / 2,
        };
        at = Math.Clamp(at, 0, length);
        double elbow = startsAcross ? from.X + (Math.Sign(x) * at) : from.Y + (Math.Sign(y) * at);
        (corners[0], corners[1]) = startsAcross ? ((elbow, from.Y), (elbow, to.Y)) : ((from.X, elbow), (to.X, elbow));
        return 2;
    }

    private static bool Goes(ConnectorSide side, double x, double y)
    {
        return side switch
        {
            ConnectorSide.Left => x < 0,
            ConnectorSide.Right => x > 0,
            ConnectorSide.Top => y < 0,
            ConnectorSide.Bottom => y > 0,
            _ => false,
        };
    }

    // Takes a length away from the begin of a path.
    private static Span<(double X, double Y)> Shorten(Span<(double X, double Y)> points, double length)
    {
        while (length > 0 && points.Length > 1)
        {
            (double x, double y) = (points[1].X - points[0].X, points[1].Y - points[0].Y);
            double part = Math.Sqrt((x * x) + (y * y));
            if (part > length)
            {
                points[0] = (points[0].X + (x / part * length), points[0].Y + (y / part * length));
                return points;
            }

            if (points.Length == 2)
            {
                points[0] = points[1];
                return points;
            }

            length -= part;
            points = points[1..];
        }

        return points;
    }

    private static CustomGeometry Path(double width, double height, (double X, double Y) start, (double X, double Y)[] lines, PathCommand? last = null)
    {
        List<PathCommand> commands = [new MoveToCommand(Point(start))];
        foreach ((double X, double Y) line in lines)
        {
            commands.Add(new LineToCommand(Point(line)));
        }

        if (last is not null)
        {
            commands.Add(last);
        }

        return new CustomGeometry([], [], [], [], null, [new OutlinePath(Emu(width), Emu(height), PathFillMode.None, stroke: true, extrusionOk: true, commands)]);

        static GeometryPoint Point((double X, double Y) point)
        {
            return new GeometryPoint(GeometryValue.Of(Emu(point.X)), GeometryValue.Of(Emu(point.Y)));
        }
    }

    private static PresetGeometry Adjust(PresetShape shape, params ReadOnlySpan<long> values)
    {
        var geometry = PresetGeometry.Create(shape);
        for (int i = 0; i < values.Length; i++)
        {
            geometry = geometry.WithAdjustment(string.Create(CultureInfo.InvariantCulture, $"adj{i + 1}"), values[i]);
        }

        return geometry;
    }

    private static double Turn(double degrees)
    {
        double turned = degrees % 360;
        return turned < 0 ? turned + 360 : turned;
    }

    private static long Emu(double millimeters)
    {
        return LayoutUnits.ToLength(millimeters).Emu;
    }

    private static long Angle(double degrees)
    {
        return (long)Math.Round(degrees * 60_000, MidpointRounding.AwayFromZero);
    }

    private static long Part(double fraction)
    {
        return (long)Math.Round(Math.Clamp(fraction, 0, 1000) * 100_000, MidpointRounding.AwayFromZero);
    }
}
