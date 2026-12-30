// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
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
/// Every corner and every end stays where it is. A straight side becomes one curve or a chain of them that meet smoothly on the side; the control points of a curved side move. The numbers
/// of PowerPoint are not known, so the same seed gives another line of the same kind here, and the same one on every platform.
/// </remarks>
/// <param name="path">What takes the bent outline.</param>
/// <param name="profile">The profile of the style.</param>
/// <param name="noise">The random numbers.</param>
internal sealed class SketchWalk<T>(T path, SketchProfile profile, SketchNoise noise)
    where T : ISketchPath
{
    private const int MaxPieces = 10_000;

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
        Vector2 start = _last;
        _last = end;
        float length = Vector2.Distance(start, end);
        if (length <= SamePoint || !float.IsFinite(length))
        {
            path.LineTo(end);
            return;
        }

        Vector2 along = (end - start) / length;
        var across = new Vector2(-along.Y, along.X);
        int pieces = Math.Min((int)Math.Min(length / profile.PieceLength, MaxPieces), MaxPieces - 1) + 1;
        float piece = length / pieces;
        float height = profile.LineFactor * Math.Min(piece, SketchProfiles.LongestGrowingSide);
        float from = 0;
        Vector2 leaving = new(0, noise.Next(-height, height));
        for (int i = 1; i <= pieces; i++)
        {
            float to = i == pieces ? length : (i + noise.Next(-SketchProfiles.JointFactor, SketchProfiles.JointFactor)) * piece;
            float span = to - from;
            if (i == 1)
            {
                leaving.X = span * noise.Next(1 - profile.LastControl, 0.5f);
            }

            // The control points on both sides of a joint are mirrored at it, so that the curves meet smoothly.
            Vector2 arriving = new(to - (span * noise.Next(1 - profile.LastControl, 0.5f)), noise.Next(-height, height));
            path.CubicTo(At(leaving), At(arriving), i == pieces ? end : At(new Vector2(to, 0)));
            leaving = new Vector2((2 * to) - arriving.X, -arriving.Y);
            from = to;
        }

        Vector2 At(Vector2 place)
        {
            return start + (along * place.X) + (across * place.Y);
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
        float reach = profile.CurveFactor * Vector2.Distance(_last, end);
        path.CubicTo(Shift(control1), Shift(control2), end);
        _last = end;

        Vector2 Shift(Vector2 control)
        {
            float angle = noise.Next(0, MathF.Tau);
            float distance = noise.Next(0, reach);
            return control + (distance * new Vector2((float)DeterministicMath.Cos(angle), (float)DeterministicMath.Sin(angle)));
        }
    }
}
