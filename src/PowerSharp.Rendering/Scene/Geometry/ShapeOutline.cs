// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>One path of a shape, in points of the local box.</summary>
/// <param name="Path">The path; it is filled with <see cref="ShapeOutline.FillRule"/>.</param>
/// <param name="Fill">How the fill of the shape is changed for this path; <see cref="PathFillMode.None"/> leaves the path empty.</param>
/// <param name="IsStroked">Whether the line of the shape is drawn along the path.</param>
internal sealed record ShapePath(Path Path, PathFillMode Fill, bool IsStroked)
{
    /// <summary>Gets a value indicating whether there is something to draw the line of the shape along.</summary>
    internal bool HasLine => IsStroked && !Path.IsEmpty;
}

/// <summary>The evaluated geometry of a shape in points of its local box (FR-SCN-091).</summary>
internal sealed class ShapeOutline
{
    private const double EmuPerPoint = Length.EmuPerPoint;

    private Path? _boundary;
    private Path? _whole;

    private ShapeOutline(SizeF size, IReadOnlyList<ShapePath> paths, RectangleF textRectangle)
    {
        Size = size;
        Paths = paths;
        HasLine = paths.Any(static path => path.HasLine);
        TextRectangle = textRectangle;
    }

    /// <summary>Gets the rule of every path of a geometry: where figures overlap there is a hole, as in PowerPoint (RR-SHP-004).</summary>
    internal static FillRule FillRule => FillRule.EvenOdd;

    /// <summary>Gets the size of the local box; its corner is the origin.</summary>
    internal SizeF Size { get; }

    /// <summary>Gets the paths in drawing order.</summary>
    internal IReadOnlyList<ShapePath> Paths { get; }

    /// <summary>Gets a value indicating whether the line of the shape is drawn along one of the paths at least.</summary>
    internal bool HasLine { get; }

    /// <summary>Gets the text rectangle of the geometry, before the insets.</summary>
    internal RectangleF TextRectangle { get; }

    /// <summary>Gets all filled paths as one, which bounds a gradient that follows the shape.</summary>
    internal Path Boundary => _boundary ??= Paths is [{ Fill: not PathFillMode.None } only] ? only.Path : Join(Paths.Where(static path => path.Fill != PathFillMode.None));

    /// <summary>Gets what a gradient of the kind "shape" looks like in this geometry.</summary>
    internal ShapeGradientForm GradientForm { get; private init; }

    /// <summary>Gets all paths as one, also those that are only stroked.</summary>
    internal Path Whole => _whole ??= Paths is [{ } only] ? only.Path : Join(Paths);

    /// <summary>Evaluates the geometry of a shape; one without geometry, a graphic frame for example, is its box.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="size">The size of its local box in points, after the scale of the groups around it.</param>
    /// <param name="cancellationToken">Stops the evaluation.</param>
    internal static ShapeOutline Of(Shape shape, SizeF size, CancellationToken cancellationToken = default)
    {
        ShapeGeometry geometry = SketchedGeometry.GetDrawn(shape);
        return Of(geometry, size, cancellationToken);
    }

    /// <summary>Gets the geometry of a shape from the cache of a session, or evaluates it.</summary>
    internal static ShapeOutline Of(Shape shape, SizeF size, BoundedCache<(ShapeGeometry Geometry, SizeF Size), ShapeOutline> cache, CancellationToken cancellationToken)
    {
        ShapeGeometry geometry = SketchedGeometry.GetDrawn(shape);
        return cache.GetOrAdd((geometry, size), (geometry, size, cancellationToken), static state => Of(state.geometry, state.size, state.cancellationToken));
    }

    /// <summary>Evaluates a geometry.</summary>
    internal static ShapeOutline Of(ShapeGeometry geometry, SizeF size, CancellationToken cancellationToken = default)
    {
        // The diagnostics of a geometry (PS0907, PS0910) belong to reading and editing the shape and are reported there.
        Size2D extent = new(Length.FromPoints(size.Width), Length.FromPoints(size.Height));
        Size2D whole = SketchedGeometry.GetOutlineSize(geometry, extent);
        bool isFlat = whole != extent;
        Vector2 scale = isFlat ? new Vector2(size.Width == 0 ? 0 : 1, size.Height == 0 ? 0 : 1) : Vector2.One;
        EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(geometry, whole.Width, whole.Height, cancellationToken: cancellationToken);
        var paths = new List<ShapePath>(evaluated.Paths.Count);
        foreach (EvaluatedPath path in evaluated.Paths)
        {
            var builder = new PathBuilder();
            foreach (EvaluatedSegment segment in path.Segments)
            {
                _ = Append(builder, segment);
            }

            var outline = builder.ToPath();
            paths.Add(new ShapePath(isFlat ? Press(outline, scale, Points(whole.Width.Emu)) : outline, path.Fill, path.Stroke));
        }

        EvaluatedRect text = evaluated.TextRect;
        return new ShapeOutline(size, paths, RectangleF.FromEdges(Points(text.Left) * scale.X, Points(text.Top) * scale.Y, Points(text.Right) * scale.X, Points(text.Bottom) * scale.Y))
        {
            GradientForm = ShapeGradientForms.Of(geometry),
        };
    }

    /// <summary>Presses a preset of the given side flat. Of the edges that become a point, PowerPoint keeps the corners of the long ones: those of 0.48 of the side and more show at the ends of the line
    /// (leftRightArrowCallout), those of 0.24 do not (mathPlus).</summary>
    private static Path Press(Path path, Vector2 scale, float side)
    {
        var builder = new PathBuilder();
        ReadOnlySpan<Vector2> points = path.Points;
        Vector2 start = default;
        Vector2 current = default;
        for (int i = 0; i < path.Verbs.Length; i++)
        {
            PathVerb verb = path.Verbs[i];
            switch (verb)
            {
                case PathVerb.MoveTo:
                    start = points[0];
                    _ = builder.MoveTo(start * scale);
                    break;
                case PathVerb.LineTo:
                    // A figure keeps its only edge.
                    bool isOnly = path.Verbs[i - 1] == PathVerb.MoveTo && (i + 1 == path.Verbs.Length || path.Verbs[i + 1] is PathVerb.MoveTo or PathVerb.Close);
                    if (isOnly || !IsPoint(current, points[0]) || IsLong(current, points[0]))
                    {
                        _ = builder.LineTo(points[0] * scale);
                    }

                    break;
                case PathVerb.QuadTo:
                    _ = builder.QuadTo(points[0] * scale, points[1] * scale);
                    break;
                case PathVerb.CubicTo:
                    _ = builder.CubicTo(points[0] * scale, points[1] * scale, points[2] * scale);
                    break;
                default:
                    if (IsPoint(current, start) && IsLong(current, start))
                    {
                        _ = builder.LineTo(start * scale);
                    }

                    _ = builder.Close();
                    break;
            }

            int count = verb.PointCount();
            current = count == 0 ? start : points[count - 1];
            points = points[count..];
        }

        return builder.ToPath();

        bool IsPoint(Vector2 from, Vector2 to)
        {
            return from * scale == to * scale;
        }

        bool IsLong(Vector2 from, Vector2 to)
        {
            return Vector2.Distance(from, to) > side / 3;
        }
    }

    /// <summary>Gets the outline of a box that belongs to no shape, for example of a page.</summary>
    internal static ShapeOutline OfBox(SizeF size)
    {
        var path = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new(size.Width, 0)).LineTo(new(size.Width, size.Height)).LineTo(new(0, size.Height)).Close().ToPath();
        return new ShapeOutline(size, [new ShapePath(path, PathFillMode.Normal, true)], new RectangleF(0, 0, size.Width, size.Height));
    }

    /// <summary>Gets the outline of a shape with a sketched line, whose fill has the bent sides too.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="sketch">The style of its line.</param>
    /// <returns>This outline when nothing bends it, or when the geometry of the file is the bent one already.</returns>
    internal ShapeOutline Sketch(Shape shape, LineSketch? sketch)
    {
        if (SketchProfiles.Get(sketch) is null || SketchedGeometry.FindBent(shape) is not null || Paths.Count == 0)
        {
            return this;
        }

        // The bends are those of the size that the shape declares, and they grow with the groups around it. Without width or height they are pressed flat with the shape.
        Size2D declared = shape.GetEffectiveFrame().Value.Extent;
        ShapeGeometry geometry = EffectiveGeometryResolver.Default.Get(shape).Value;
        if (new SizeF(Points(declared.Width.Emu), Points(declared.Height.Emu)) == Size && SketchedGeometry.GetOutlineSize(geometry, declared) == declared)
        {
            return Bend(sketch!, shape.Id);
        }

        return SketchedGeometry.Bend(geometry, declared, sketch!, shape.Id) is { } bent ? new ShapeOutline(Size, Of(bent, Size).Paths, TextRectangle) { GradientForm = GradientForm } : Bend(sketch!, shape.Id);
    }

    private ShapeOutline Bend(LineSketch sketch, uint shapeId)
    {
        var paths = new List<ShapePath>(2 * Paths.Count);
        foreach (ShapePath path in Paths)
        {
            // The line takes the first numbers and the fill the next ones, so the two leave each other here and there, as those of PowerPoint do.
            var noise = new SketchNoise(sketch.Seed ?? shapeId);
            if (path.IsStroked && path.Fill != PathFillMode.None)
            {
                paths.Add(new ShapePath(SketchStrokeBuilder.Build(path.Path, sketch, noise), PathFillMode.None, true));
                paths.Add(new ShapePath(SketchStrokeBuilder.Build(path.Path, sketch, noise), path.Fill, false));
            }
            else
            {
                paths.Add(path with { Path = SketchStrokeBuilder.Build(path.Path, sketch, noise) });
            }
        }

        return new ShapeOutline(Size, paths, TextRectangle) { GradientForm = GradientForm };
    }

    private static PathBuilder Append(PathBuilder builder, in EvaluatedSegment segment)
    {
        return segment.Kind switch
        {
            SegmentKind.MoveTo => builder.MoveTo(Point(segment.X1, segment.Y1)),
            SegmentKind.LineTo => builder.LineTo(Point(segment.X1, segment.Y1)),
            SegmentKind.QuadTo => builder.QuadTo(Point(segment.X1, segment.Y1), Point(segment.X2, segment.Y2)),
            SegmentKind.CubicTo => builder.CubicTo(Point(segment.X1, segment.Y1), Point(segment.X2, segment.Y2), Point(segment.X3, segment.Y3)),
            _ => builder.Close(),
        };
    }

    private static Path Join(IEnumerable<ShapePath> paths)
    {
        List<Path> filled = [.. paths.Select(static path => path.Path)];
        if (filled.Count == 1)
        {
            return filled[0];
        }

        return JoinPaths(filled);
    }

    /// <summary>Puts the figures of several paths into one.</summary>
    internal static Path JoinPaths(IEnumerable<Path> paths)
    {
        var builder = new PathBuilder();
        foreach (Path path in paths)
        {
            AppendPath(builder, path);
        }

        return builder.ToPath();
    }

    private static void AppendPath(PathBuilder builder, Path path)
    {
        ReadOnlySpan<Vector2> points = path.Points;
        foreach (PathVerb verb in path.Verbs)
        {
            _ = verb switch
            {
                PathVerb.MoveTo => builder.MoveTo(points[0]),
                PathVerb.LineTo => builder.LineTo(points[0]),
                PathVerb.QuadTo => builder.QuadTo(points[0], points[1]),
                PathVerb.CubicTo => builder.CubicTo(points[0], points[1], points[2]),
                _ => builder.Close(),
            };
            points = points[verb.PointCount()..];
        }
    }

    private static Vector2 Point(double x, double y)
    {
        return new Vector2(Points(x), Points(y));
    }

    private static float Points(double emu)
    {
        return (float)(emu / EmuPerPoint);
    }
}
