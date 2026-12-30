// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>A place or a direction in the space of a 3D chart: X to the right, Y upwards, Z away from the front.</summary>
internal readonly record struct ScenePoint(double X, double Y, double Z)
{
    public static ScenePoint operator +(ScenePoint a, ScenePoint b)
    {
        return new ScenePoint(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    }

    public static ScenePoint operator -(ScenePoint a, ScenePoint b)
    {
        return new ScenePoint(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    }

    public static ScenePoint operator *(ScenePoint a, double factor)
    {
        return new ScenePoint(a.X * factor, a.Y * factor, a.Z * factor);
    }

    internal double Dot(ScenePoint other)
    {
        return (X * other.X) + (Y * other.Y) + (Z * other.Z);
    }

    internal ScenePoint Cross(ScenePoint other)
    {
        return new ScenePoint((Y * other.Z) - (Z * other.Y), (Z * other.X) - (X * other.Z), (X * other.Y) - (Y * other.X));
    }

    /// <summary>Gets the direction with the length 1, or the point itself when it has no length.</summary>
    internal ScenePoint Normalize()
    {
        double length = Math.Sqrt(Dot(this));
        return length > 0 && double.IsFinite(length) ? this * (1 / length) : this;
    }
}

/// <summary>The size of the box that a 3D chart fills.</summary>
/// <param name="Width">The size along X.</param>
/// <param name="Height">The size along Y.</param>
/// <param name="Depth">The size along Z.</param>
internal readonly record struct SceneBox(double Width, double Height, double Depth);

/// <summary>From where a 3D chart is seen (<c>c:view3D</c>).</summary>
/// <param name="RotationX">The elevation in degrees, from -90 to 90.</param>
/// <param name="RotationY">The rotation in degrees, from 0 to 360.</param>
/// <param name="Perspective">Twice the field of view in degrees, from 0 to 240.</param>
/// <param name="IsRightAngle">Whether the axes stay at right angles: the depth is drawn as a shift.</param>
/// <param name="IsClamped">Whether a declared number was out of its range (PS1711).</param>
internal sealed record ChartView(double RotationX, double RotationY, double Perspective, bool IsRightAngle, bool IsClamped = false)
{
    // The field of view is half of the number, and one of 180 degrees sees nothing.
    private const double MaxPerspective = 240;

    /// <summary>Gets the view from above that a contour chart is.</summary>
    internal static ChartView Above { get; } = new(90, 0, 0, false);

    /// <summary>Creates a view from the numbers of a file, with those out of range at the end of it.</summary>
    internal static ChartView Create(double rotationX, double rotationY, double perspective, bool isRightAngle)
    {
        (double x, double y, double p) = (Clamp(rotationX, -90, 90), Clamp(rotationY, 0, 360), Clamp(perspective, 0, MaxPerspective));
        return new ChartView(x, y, p, isRightAngle, x != rotationX || y != rotationY || p != perspective);

        static double Clamp(double value, double least, double most)
        {
            return double.IsNaN(value) ? 0 : Math.Clamp(value, least, most);
        }
    }

    /// <summary>Gets the sine and the cosine of the rotation; whole quarters are exact.</summary>
    internal (double Sin, double Cos) GetTurn()
    {
        return SinCos(RotationY);
    }

    /// <summary>Gets the sine and the cosine of the elevation.</summary>
    internal (double Sin, double Cos) GetElevation()
    {
        return SinCos(RotationX);
    }

    private static (double Sin, double Cos) SinCos(double degrees)
    {
        return degrees switch
        {
            0 or 360 => (0, 1),
            90 => (1, 0),
            180 => (0, -1),
            270 => (-1, 0),
            -90 => (-1, 0),
            _ => DeterministicMath.SinCos(degrees * Math.PI / 180),
        };
    }
}

/// <summary>
/// Projects a 3D chart onto its plot area (T17.14.01, RR-CHR-150). The formulas were fitted to the pictures of PowerPoint: the view fits what is drawn into the
/// field of view of the camera for the width and the height apart, and the farther of the two cameras is taken. Then the camera moves back a little.
/// </summary>
internal sealed class ChartProjection
{
    // The distance of the camera from the middle of a rotated scene, as a multiple of the one from which the scene fills the plot area. For a pie it is the distance from the points that touch
    // the edges of the area, which have 35/36 of it between them then.
    private const double StepBack = 36.0 / 35;

    // Without perspective, and with right angles, the camera is only very far away. Degrees.
    private const double LeastFieldOfView = 0.1;
    private readonly ScenePoint _right;
    private readonly ScenePoint _up;
    private readonly ScenePoint _away;
    private readonly double _scale;
    private readonly double _distance;
    private readonly double _shiftX;
    private readonly double _shiftY;
    private readonly double _centerX;
    private readonly double _centerY;
    private readonly ScenePoint _sight;

    private ChartProjection(ChartView view, ScenePoint right, ScenePoint up, ScenePoint away, double scale, double distance, double shiftX, double shiftY, ChartRect area)
    {
        View = view;
        // With right angles the depth is drawn as a shift, and that is the direction in which one looks.
        _sight = view.IsRightAngle ? new ScenePoint(-right.Z, -up.Z, 1).Normalize() : away;
        (_right, _up, _away) = (right, up, away);
        (_scale, _distance, _shiftX, _shiftY) = (scale, distance, shiftX, shiftY);
        (_centerX, _centerY) = (area.CenterX, area.CenterY);
    }

    internal ChartView View { get; }

    /// <summary>Gets the points that a unit of the space is long, where there is no perspective, and at the middle of the scene otherwise.</summary>
    internal double Scale => _scale / _distance;

    /// <summary>Finds the projection that fits points into an area.</summary>
    /// <param name="view">The view.</param>
    /// <param name="points">What has to be inside of the area.</param>
    /// <param name="area">The area.</param>
    /// <param name="width">The width of the box of the chart without its walls. It is the measure of the room around a scene with right angles.</param>
    /// <param name="room">The room around a scene with right angles, or <see langword="null"/> for that of a drawing without pixels.</param>
    /// <param name="isRound">Whether the scene is a pie.</param>
    internal static ChartProjection Fit(ChartView view, ReadOnlySpan<ScenePoint> points, ChartRect area, double width = 1, SceneRoom? room = null, bool isRound = false)
    {
        ArgumentNullException.ThrowIfNull(view);
        (double sinX, double cosX) = view.GetElevation();
        (double sinY, double cosY) = view.GetTurn();
        (ScenePoint low, ScenePoint high) = GetBox(points);
        double field = view.IsRightAngle ? LeastFieldOfView : Math.Max(LeastFieldOfView, view.Perspective / 2);
        (double sin, double cos) = DeterministicMath.SinCos(field / 2 * Math.PI / 180);
        double focus = area.Height / 2 * cos / sin;
        if (view.IsRightAngle)
        {
            (double around, double behind) = room ?? SceneRoom.Exact;
            double unit = area.Width > 0 ? width / area.Width : 0;
            (around, behind) = (around * unit, behind * unit);
            ScenePoint[] corners = new SceneCell(low.X - around, high.X + around, low.Y - around, high.Y + around, low.Z, high.Z + behind).GetCorners();
            return Fit(corners, new ScenePoint(1, 0, sinY), new ScenePoint(0, 1, sinX), new ScenePoint(0, 0, 1), 1);
        }

        return Fit(points, new ScenePoint(cosY, 0, sinY), new ScenePoint(-sinX * sinY, cosX, sinX * cosY), new ScenePoint(-cosX * sinY, -sinX, cosX * cosY), StepBack);

        ChartProjection Fit(ReadOnlySpan<ScenePoint> scene, ScenePoint x, ScenePoint y, ScenePoint z, double step)
        {
            (double shiftX, double distanceX, double depthX) = FitSide(scene, x, z, area.Width / 2 / focus);
            (double shiftY, double distanceY, double depthY) = FitSide(scene, y, z, area.Height / 2 / focus);
            double distance = Math.Max(distanceX, distanceY);
            double depth = !isRound ? z.Dot((low + high) * 0.5) : distanceX >= distanceY ? depthX : depthY;
            return new ChartProjection(view, x, y, z, focus, ((distance + depth) * step) - depth, shiftX, shiftY, area);
        }
    }

    /// <summary>Gets where a point is in the chart.</summary>
    internal ChartPlace Project(ScenePoint point)
    {
        // What is beside the camera is far out of the picture. Nothing of the scene is, and this keeps the numbers finite.
        double scale = _scale / Math.Max(_distance + _away.Dot(point), 1e-9 * _distance);
        return new ChartPlace(_centerX + ((_right.Dot(point) + _shiftX) * scale), _centerY - ((_up.Dot(point) + _shiftY) * scale));
    }

    /// <summary>Gets how far a point is from the camera; only differences count.</summary>
    internal double GetDepth(ScenePoint point)
    {
        return _sight.Dot(point);
    }

    /// <summary>Gets the direction from a point to the camera, with any length.</summary>
    internal ScenePoint ToCamera(ScenePoint from)
    {
        if (View.IsRightAngle)
        {
            return _sight * -1;
        }

        return (_right * (-_shiftX - _right.Dot(from))) + (_up * (-_shiftY - _up.Dot(from))) + (_away * (-_distance - _away.Dot(from)));
    }

    /// <summary>Tells whether the camera sees the outer side of a face.</summary>
    internal bool IsFacing(ScenePoint onFace, ScenePoint normal)
    {
        return ToCamera(onFace).Normalize().Dot(normal) > 1e-9;
    }

    /// <summary>Turns a direction into the space of the camera: right, up and away. Without perspective, a view with right angles turns nothing.</summary>
    internal ScenePoint Turn(ScenePoint direction)
    {
        return View.IsRightAngle ? direction : new ScenePoint(_right.Dot(direction), _up.Dot(direction), _away.Dot(direction));
    }

    private static (ScenePoint Low, ScenePoint High) GetBox(ReadOnlySpan<ScenePoint> points)
    {
        if (points.IsEmpty)
        {
            return default;
        }

        (ScenePoint low, ScenePoint high) = (points[0], points[0]);
        foreach (ScenePoint point in points)
        {
            low = new ScenePoint(Math.Min(low.X, point.X), Math.Min(low.Y, point.Y), Math.Min(low.Z, point.Z));
            high = new ScenePoint(Math.Max(high.X, point.X), Math.Max(high.Y, point.Y), Math.Max(high.Z, point.Z));
        }

        return (low, high);
    }

    // The nearest camera that has all points inside of its field of view, whose half is an angle with the given tangent, and the mean depth of the two points that touch its edges.
    private static (double Shift, double Distance, double Depth) FitSide(ReadOnlySpan<ScenePoint> points, ScenePoint side, ScenePoint away, double tangent)
    {
        (double high, double highDepth) = (double.NegativeInfinity, 0);
        (double low, double lowDepth) = (double.NegativeInfinity, 0);
        foreach (ScenePoint point in points)
        {
            (double place, double depth) = (side.Dot(point), away.Dot(point));
            (high, highDepth) = place - (depth * tangent) > high ? (place - (depth * tangent), depth) : (high, highDepth);
            (low, lowDepth) = -place - (depth * tangent) > low ? (-place - (depth * tangent), depth) : (low, lowDepth);
        }

        return points.IsEmpty || !(tangent > 0) ? (0, 1, 0) : ((low - high) / 2, (high + low) / 2 / tangent, (highDepth + lowDepth) / 2);
    }
}

/// <summary>The points around a scene with right angles, at the size at which the box of the chart without its walls is as wide as the plot area. Nothing is before it.</summary>
/// <param name="Around">The points at each side.</param>
/// <param name="Behind">The points behind it.</param>
internal readonly record struct SceneRoom(double Around, double Behind)
{
    /// <summary>Gets the room in a drawing without pixels, as measured in PDF files of PowerPoint for macOS.</summary>
    internal static SceneRoom Exact { get; } = new(1.875, 3.75);

    /// <summary>Gets the room in an image, where the plot area is on whole pixels, as measured in pictures of PowerPoint for Windows.</summary>
    internal static SceneRoom Image { get; } = new(2.175, 6);
}
