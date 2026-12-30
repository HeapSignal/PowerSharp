// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The line of a shape without width or height (RR-SHP-007). Its outline runs over itself, so the pixels at the sides of its stroke would be covered twice, which draws the line too wide. The stroke of the
/// parts that the outline covers, each once, is the same area.
/// </summary>
internal static class FlatOutline
{
    private const float Tolerance = 0.05f;

    /// <summary>Joins the outlines of a shape into one when they lie over each other on one upright or level line, as the frame and the bar of a callout without width do.</summary>
    /// <param name="paths">The outlines in points.</param>
    /// <param name="style">Their stroke.</param>
    /// <returns><paramref name="paths"/> when nothing is drawn twice.</returns>
    internal static List<Path> Unite(List<Path> paths, StrokeStyle style)
    {
        if (paths.Count < 2)
        {
            return paths;
        }

        Path all = ShapeOutline.JoinPaths(paths);
        return ReferenceEquals(Simplify(all, style).Path, all) ? paths : [all];
    }

    /// <summary>Gets the parts of a flat outline as lines with their stroke.</summary>
    /// <param name="path">The outline in points.</param>
    /// <param name="style">The stroke of the outline.</param>
    /// <returns><paramref name="path"/> and <paramref name="style"/> when the outline is not flat, does not run over itself or is dashed.</returns>
    internal static (Path Path, StrokeStyle Style) Simplify(Path path, StrokeStyle style)
    {
        // One line, as of most connectors, has nothing to lie over.
        if (path.Verbs.Length <= 2 || !style.DashArray.IsEmpty)
        {
            return (path, style);
        }

        RectangleF bounds = path.Bounds;
        bool isUpright = bounds.Width == 0;
        if (isUpright == (bounds.Height == 0))
        {
            return (path, style);
        }

        var points = new ArrayBufferWriter<Vector2>();
        var figures = new ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(path, Tolerance, points, figures);
        var parts = new List<(float From, float To)>();
        float length = 0;
        bool turnsBack = false;
        foreach (FlatSubpath figure in figures.WrittenSpan)
        {
            ReadOnlySpan<Vector2> line = points.WrittenSpan.Slice(figure.Start, figure.Count);
            float low = float.PositiveInfinity;
            float high = float.NegativeInfinity;
            for (int i = 0; i < line.Length; i++)
            {
                float place = Place(line[i]);
                low = Math.Min(low, place);
                high = Math.Max(high, place);
                length += i > 0 ? Math.Abs(place - Place(line[i - 1])) : figure.IsClosed ? Math.Abs(place - Place(line[^1])) : 0;
            }

            if (high > low)
            {
                parts.Add((low, high));
                turnsBack |= figure.IsClosed || TurnsBack(line, low, high);
            }
        }

        Unite(parts);
        float covered = 0;
        var builder = new PathBuilder();
        foreach ((float from, float to) in parts)
        {
            covered += to - from;
            _ = builder.MoveTo(At(from)).LineTo(At(to));
        }

        // A connector whose parts follow each other keeps its corners.
        return parts.Count == 0 || length <= covered * 1.001f
            ? (path, style)
            : (builder.ToPath(), new StrokeStyle(style.Width, turnsBack ? GetCap(path, style.Join) : style.Cap, style.Join, style.MiterLimit));

        // An open figure ends there with its cap, unless it goes that far on its way.
        bool TurnsBack(ReadOnlySpan<Vector2> line, float low, float high)
        {
            foreach (Vector2 point in line[1..^1])
            {
                if (Place(point) == low || Place(point) == high)
                {
                    return true;
                }
            }

            return false;
        }

        float Place(Vector2 point)
        {
            return isUpright ? point.Y : point.X;
        }

        Vector2 At(float place)
        {
            return isUpright ? new Vector2(bounds.X, place) : new Vector2(place, bounds.Y);
        }
    }

    private static void Unite(List<(float From, float To)> parts)
    {
        parts.Sort();
        int last = 0;
        for (int i = 1; i < parts.Count; i++)
        {
            if (parts[i].From <= parts[last].To)
            {
                parts[last] = (parts[last].From, Math.Max(parts[last].To, parts[i].To));
            }
            else
            {
                parts[++last] = parts[i];
            }
        }

        if (parts.Count > 0)
        {
            parts.RemoveRange(last + 1, parts.Count - last - 1);
        }
    }

    // The outline turns back at its ends. A round join is half a disk there; a pointed one is over every limit, so it is cut off at the end. Only a box, the one of mathMinus for example, keeps
    // its pointed corners. Measured in PowerPoint 16.0 build 20729.
    private static StrokeCap GetCap(Path path, StrokeJoin join)
    {
        return join switch
        {
            StrokeJoin.Round => StrokeCap.Round,
            StrokeJoin.Miter when IsBox(path) => StrokeCap.Square,
            _ => StrokeCap.Flat,
        };
    }

    // Two of the four sides of a box have no length when it is pressed flat.
    private static bool IsBox(Path path)
    {
        ReadOnlySpan<Vector2> points = path.Points;
        return path.Verbs.SequenceEqual([PathVerb.MoveTo, PathVerb.LineTo, PathVerb.LineTo, PathVerb.LineTo, PathVerb.Close])
            && ((points[0] == points[1] && points[2] == points[3]) || (points[1] == points[2] && points[3] == points[0]));
    }
}
