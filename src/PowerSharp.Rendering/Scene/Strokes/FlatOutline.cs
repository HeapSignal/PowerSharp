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
/// parts that the outline covers, each once, is the same area. How far it reaches at its ends was measured in pictures that PowerPoint 16.0 build 20729 exported; its PDF files cut most pointed ends off.
/// </summary>
internal static class FlatOutline
{
    private const float Tolerance = 0.05f;

    /// <summary>How far a level end reaches that covers as much as a round one, as a share of half the width.</summary>
    private const float RoundReach = MathF.PI / 4;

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
        HashSet<float> corners = GetCorners(path, isUpright);
        var parts = new List<Part>();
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
                parts.Add(new Part(low, high, GetEnd(line, figure.IsClosed, low), GetEnd(line, figure.IsClosed, high)));
            }
        }

        Unite(parts);
        float covered = 0;
        bool isOwn = true;
        bool isRound = true;
        foreach (Part part in parts)
        {
            covered += part.To - part.From;
            isOwn &= part.Start == style.Cap && part.End == style.Cap;
            isRound &= part.Start == StrokeCap.Round && part.End == StrokeCap.Round;
        }

        // A connector whose parts follow each other keeps its corners.
        if (parts.Count == 0 || (isOwn && length <= covered * 1.001f))
        {
            return (path, style);
        }

        var builder = new PathBuilder();
        foreach (Part part in parts)
        {
            _ = builder.MoveTo(At(part.From - Reach(part.Start))).LineTo(At(part.To + Reach(part.End)));
        }

        return (builder.ToPath(), new StrokeStyle(style.Width, isRound ? StrokeCap.Round : StrokeCap.Flat, StrokeJoin.Round));

        // A stroke has one cap for all its ends, so ends that are not alike are level.
        float Reach(StrokeCap end)
        {
            return isRound || end == StrokeCap.Flat ? 0 : (end == StrokeCap.Round ? RoundReach : 1) * style.Width / 2;
        }

        // A closed outline turns back at its ends, and an open one where it goes on from there. A round join is half a disk then. A pointed one is over every limit and is cut off, unless an edge lies
        // there, whose corners are right angles. Where an open line only ends, it has its cap.
        StrokeCap GetEnd(ReadOnlySpan<Vector2> line, bool isClosed, float place)
        {
            bool turns = isClosed;
            foreach (Vector2 point in line[1..^1])
            {
                turns |= Place(point) == place;
            }

            return !turns ? style.Cap
                : style.Join == StrokeJoin.Round ? StrokeCap.Round
                : style.Join == StrokeJoin.Miter && corners.Contains(place) ? StrokeCap.Square
                : StrokeCap.Flat;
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

    /// <summary>Gets the places where an edge of the outline is pressed to a point.</summary>
    private static HashSet<float> GetCorners(Path path, bool isUpright)
    {
        var corners = new HashSet<float>();
        ReadOnlySpan<Vector2> points = path.Points;
        Vector2 current = default;
        foreach (PathVerb verb in path.Verbs)
        {
            int count = verb.PointCount();
            if (verb == PathVerb.LineTo && points[0] == current)
            {
                _ = corners.Add(isUpright ? current.Y : current.X);
            }

            current = count == 0 ? current : points[count - 1];
            points = points[count..];
        }

        return corners;
    }

    private static void Unite(List<Part> parts)
    {
        parts.Sort(static (a, b) => (a.From, a.To).CompareTo((b.From, b.To)));
        int last = 0;
        for (int i = 1; i < parts.Count; i++)
        {
            Part part = parts[i];
            Part whole = parts[last];
            if (part.From > whole.To)
            {
                parts[++last] = part;
                continue;
            }

            // Where two parts end at one place, the end that reaches farther is seen.
            parts[last] = new Part(
                whole.From,
                Math.Max(whole.To, part.To),
                part.From == whole.From ? Farther(whole.Start, part.Start) : whole.Start,
                part.To == whole.To ? Farther(whole.End, part.End) : part.To > whole.To ? part.End : whole.End);
        }

        if (parts.Count > 0)
        {
            parts.RemoveRange(last + 1, parts.Count - last - 1);
        }
    }

    private static StrokeCap Farther(StrokeCap a, StrokeCap b)
    {
        return a == StrokeCap.Square || b == StrokeCap.Square ? StrokeCap.Square
            : a == StrokeCap.Round || b == StrokeCap.Round ? StrokeCap.Round
            : StrokeCap.Flat;
    }

    /// <summary>A part of the line and how its ends look.</summary>
    private readonly record struct Part(float From, float To, StrokeCap Start, StrokeCap End);
}
