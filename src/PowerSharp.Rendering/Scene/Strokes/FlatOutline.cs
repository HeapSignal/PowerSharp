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
            : (builder.ToPath(), new StrokeStyle(style.Width, GetCap(style.Join), style.Join, style.MiterLimit));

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

    // The corners at the ends of the outline reach as far as these.
    private static StrokeCap GetCap(StrokeJoin join)
    {
        return join switch
        {
            StrokeJoin.Round => StrokeCap.Round,
            StrokeJoin.Miter => StrokeCap.Square,
            _ => StrokeCap.Flat,
        };
    }
}
