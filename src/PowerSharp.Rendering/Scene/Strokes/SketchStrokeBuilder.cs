// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Bends an outline as a sketched line has it (FR-SCN-107, RR-FMT-025, spec 24 section 6.5.6), with the walk that the file writer uses too (<see cref="SketchWalk{T}"/>).</summary>
internal static class SketchStrokeBuilder
{
    /// <summary>Gets the outline of a sketched shape.</summary>
    /// <param name="path">The outline in points.</param>
    /// <param name="sketch">The style; its seed counts before <paramref name="shapeId"/>.</param>
    /// <param name="shapeId">The ID of the shape, the seed of a style without one.</param>
    /// <returns><paramref name="path"/> itself when the line is not sketched.</returns>
    internal static Path Build(Path path, LineSketch? sketch, uint shapeId)
    {
        return Build(path, sketch, new SketchNoise(sketch?.Seed ?? shapeId));
    }

    /// <summary>Gets the outline of a sketched shape with the next numbers of a sequence.</summary>
    /// <param name="path">The outline in points.</param>
    /// <param name="sketch">The style.</param>
    /// <param name="noise">The random numbers.</param>
    /// <returns><paramref name="path"/> itself when the line is not sketched.</returns>
    internal static Path Build(Path path, LineSketch? sketch, SketchNoise noise)
    {
        if (SketchProfiles.Get(sketch) is not { } profile || path.IsEmpty)
        {
            return path;
        }

        var bent = new BentPath(new PathBuilder());
        var walk = new SketchWalk<BentPath>(bent, profile, noise);
        ReadOnlySpan<Vector2> points = path.Points;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    walk.Move(points[0]);
                    break;
                case PathVerb.LineTo:
                    walk.Line(points[0]);
                    break;
                case PathVerb.QuadTo:
                    walk.Quad(points[0], points[1]);
                    break;
                case PathVerb.CubicTo:
                    walk.Curve(points[0], points[1], points[2]);
                    break;
                default:
                    walk.Close();
                    break;
            }

            points = points[verb.PointCount()..];
        }

        return bent.Builder.ToPath();
    }

    private readonly struct BentPath(PathBuilder builder) : ISketchPath
    {
        internal PathBuilder Builder { get; } = builder;

        public void MoveTo(Vector2 point)
        {
            _ = Builder.MoveTo(point);
        }

        public void LineTo(Vector2 end)
        {
            _ = Builder.LineTo(end);
        }

        public void CubicTo(Vector2 control1, Vector2 control2, Vector2 end)
        {
            _ = Builder.CubicTo(control1, control2, end);
        }

        public void Close()
        {
            _ = Builder.Close();
        }
    }
}
