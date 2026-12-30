// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes.Geometry;

/// <summary>Takes the bent outline of a sketched shape (<see cref="SketchWalk{T}"/>).</summary>
internal interface ISketchPath
{
    /// <summary>Starts a figure.</summary>
    /// <param name="point">Its first point.</param>
    void MoveTo(Vector2 point);

    /// <summary>Adds a straight side.</summary>
    /// <param name="end">The end of the side.</param>
    void LineTo(Vector2 end);

    /// <summary>Adds a cubic curve.</summary>
    /// <param name="control1">The first control point.</param>
    /// <param name="control2">The second control point.</param>
    /// <param name="end">The end of the curve.</param>
    void CubicTo(Vector2 control1, Vector2 control2, Vector2 end);

    /// <summary>Closes the figure.</summary>
    void Close();
}

/// <summary>Walks along an outline in points and bends it as a sketched line has it (FR-SCN-107, RR-FMT-025, spec 24 section 6.5.6). The renderer and the file writer use the same walk.</summary>
/// <typeparam name="T">What takes the bent outline.</typeparam>
/// <remarks>
/// Every corner and every end stays where it is. A straight side becomes one curve or a chain of them that meet smoothly on the side; the control points of a curved side move. The order of the
/// random numbers, the ranges and the rounding are those of PowerPoint for Windows, so a seed gives the line that PowerPoint draws. It computes in EMU: a remainder of a number of 32 bits is another
/// one when the range is wrong by a hundredth of an EMU.
/// </remarks>
/// <param name="path">What takes the bent outline.</param>
/// <param name="profile">The profile of the style.</param>
/// <param name="noise">The random numbers.</param>
internal sealed class SketchWalk<T>(T path, SketchProfile profile, SketchNoise noise)
    where T : ISketchPath
{
    // The joints of a side with more than 200 curves would go back as often as forward. No side of a slide has more than 75.
    private const int MaxPieces = 100;
    private const int MaxCurves = 1_000;
    private const double EmuPerPoint = Length.EmuPerPoint;

    // A curve that is 0.03 pt high was a straight side in PowerPoint, and one of 2.9 pt was none.
    private const double StraightTolerance = 0.05 * EmuPerPoint;

    // Ends that are nearer than this are one point.
    private const float SamePoint = 0.001f;

    private Vector2 _start;
    private Vector2 _last;

    /// <summary>Starts a figure.</summary>
    /// <param name="point">Its first point.</param>
    internal void Move(Vector2 point)
    {
        _start = _last = point;
        path.MoveTo(point);
    }

    /// <summary>Closes the figure; a side that the closing would draw is bent like every other.</summary>
    internal void Close()
    {
        if (Vector2.Distance(_last, _start) > SamePoint)
        {
            Line(_start);
        }

        path.Close();
        _last = _start;
    }

    /// <summary>Bends a straight side.</summary>
    /// <param name="end">The end of the side.</param>
    internal void Line(Vector2 end)
    {
        EmuPoint start = ToEmu(_last);
        EmuPoint last = ToEmu(end);
        double length = Distance(start, last);
        _last = end;
        if (!(length > 0) || !double.IsFinite(length))
        {
            path.LineTo(end);
            return;
        }

        if (double.IsPositiveInfinity(profile.PieceLength))
        {
            var only = new Side(start, last, length);
            double height = Math.Min(profile.LineFactor * length, SketchProfiles.LargestHeight);
            EmuPoint first = At(only, NextAlong(length, profile.FirstControl, 0.5), noise.Next(2 * height) - height);
            path.CubicTo(ToPoint(first), ToPoint(At(only, NextAlong(length, 0.5, profile.LastControl), noise.Next(2 * height) - height)), end);
            return;
        }

        double pieces = Math.Clamp(Math.Ceiling(length / profile.PieceLength), 1, MaxPieces);
        double share = 0;
        EmuPoint from = start;
        EmuPoint leaving = default;
        for (int count = 1; from != last; count++)
        {
            // A joint leaves its place by up to 3 hundredths of the side; a rest that is shorter than most of a piece goes to the last one.
            share += (1 / pieces) + (((int)(noise.Next() % 6) - 3) / 100d);
            bool isLast = 1 - share < 0.85 / pieces || count == MaxCurves;
            EmuPoint to = isLast ? last : new EmuPoint(Round(start.X + (share * (last.X - start.X))), Round(start.Y + (share * (last.Y - start.Y))));
            var piece = new Side(from, to, Distance(from, to));
            double height = profile.LineFactor * piece.Length;
            double range = profile.IsWave ? height : 2 * height;
            if (count == 1)
            {
                leaving = At(piece, NextAlong(piece.Length, profile.FirstControl, 0.5), noise.Next(range) - height);
            }

            // The control points on both sides of a joint are mirrored at it, so that the curves meet smoothly.
            EmuPoint arriving = At(piece, NextAlong(piece.Length, 0.5, profile.LastControl), noise.Next(range) - (profile.IsWave ? 0 : height));
            path.CubicTo(ToPoint(leaving), ToPoint(arriving), isLast ? end : ToPoint(to));
            leaving = new EmuPoint((2 * to.X) - arriving.X, (2 * to.Y) - arriving.Y);
            from = to;
        }
    }

    /// <summary>Bends a quadratic curve, which becomes a cubic one.</summary>
    /// <param name="control">The control point.</param>
    /// <param name="end">The end of the curve.</param>
    internal void Quad(Vector2 control, Vector2 end)
    {
        Curve(Vector2.Lerp(_last, control, 2f / 3), Vector2.Lerp(end, control, 2f / 3), end);
    }

    /// <summary>Bends a cubic curve.</summary>
    /// <param name="control1">The first control point.</param>
    /// <param name="control2">The second control point.</param>
    /// <param name="end">The end of the curve.</param>
    internal void Curve(Vector2 control1, Vector2 control2, Vector2 end)
    {
        EmuPoint start = ToEmu(_last);
        EmuPoint first = ToEmu(control1);
        EmuPoint second = ToEmu(control2);
        EmuPoint last = ToEmu(end);
        if (IsStraight(start, first, second, last))
        {
            Line(end);
            return;
        }

        double farthest = (profile.CurveFactor * Math.Min(Distance(first, second), Distance(second, last))) + 1;
        _last = end;
        if (!double.IsFinite(farthest))
        {
            path.CubicTo(control1, control2, end);
            return;
        }

        first = Shift(first);
        path.CubicTo(ToPoint(first), ToPoint(Shift(second)), end);

        EmuPoint Shift(EmuPoint control)
        {
            double distance = (farthest * profile.SmallestShift) + noise.Next(farthest * (1 - profile.SmallestShift));
            (double sin, double cos) = DeterministicMath.SinCos(noise.Next(Math.Tau));
            return new EmuPoint(control.X + (distance * cos), control.Y + (distance * sin));
        }
    }

    // A curve with its control points on the straight line between its ends is a straight side.
    private static bool IsStraight(EmuPoint start, EmuPoint control1, EmuPoint control2, EmuPoint end)
    {
        double length = Distance(start, end);
        return length > 0 && IsOnLine(control1) && IsOnLine(control2);

        bool IsOnLine(EmuPoint point)
        {
            (double x, double y) = ((end.X - start.X) / length, (end.Y - start.Y) / length);
            double along = ((point.X - start.X) * x) + ((point.Y - start.Y) * y);
            return along >= 0 && along <= length && Math.Abs(((point.Y - start.Y) * x) - ((point.X - start.X) * y)) <= StraightTolerance;
        }
    }

    // A place on a curve of a straight side between two shares of its length.
    private double NextAlong(double length, double from, double to)
    {
        return (from * length) + noise.Next(((to - from) * length) + 1);
    }

    private static EmuPoint At(in Side side, double along, double across)
    {
        // Two joints of a very long side can be the same point.
        double length = side.Length > 0 ? side.Length : 1;
        double x = (side.To.X - side.From.X) / length;
        double y = (side.To.Y - side.From.Y) / length;
        return new EmuPoint(side.From.X + (along * x) - (across * y), side.From.Y + (along * y) + (across * x));
    }

    private static double Distance(EmuPoint from, EmuPoint to)
    {
        double x = to.X - from.X;
        double y = to.Y - from.Y;
        return Math.Sqrt((x * x) + (y * y));
    }

    private static double Round(double value)
    {
        return Math.Floor(value + 0.5);
    }

    private static EmuPoint ToEmu(Vector2 point)
    {
        return new EmuPoint(Round(point.X * EmuPerPoint), Round(point.Y * EmuPerPoint));
    }

    private static Vector2 ToPoint(EmuPoint point)
    {
        return new Vector2((float)(point.X / EmuPerPoint), (float)(point.Y / EmuPerPoint));
    }

    private readonly record struct EmuPoint(double X, double Y);

    private readonly record struct Side(EmuPoint From, EmuPoint To, double Length);
}
