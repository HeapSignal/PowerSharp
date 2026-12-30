// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// The pixels of the image that a page is drawn for (RR-CHR-183). PowerPoint draws the straight lines and the boxes of flat charts on whole pixels, so that they are sharp, but
/// not those of the extended kinds, and it fits the scene of a 3D chart into the whole pixels that hold its plot area; the layout, and what is reported of it, does not change.
/// </summary>
internal sealed class ChartPixelGrid
{
    // Places are computed as float, so an edge on a pixel can be a little beside it.
    private const double Tolerance = 1e-3;

    // The edges of a plot area follow from the sizes of texts, which PowerPoint rounds.
    private const double AreaTolerance = 0.02;
    private readonly double _scaleX;
    private readonly double _scaleY;
    private readonly Vector2 _origin;

    private ChartPixelGrid(double scaleX, double scaleY, Vector2 origin)
    {
        (_scaleX, _scaleY, _origin) = (scaleX, scaleY, origin);
    }

    /// <summary>Gets the grid of a page, or <see langword="null"/> when the page is not drawn for an image, or not as large as the slide.</summary>
    internal static ChartPixelGrid? Create(PageBuildState page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.Request.Page.Kind == ScenePageKind.Slide && page.Options.ChartImage is { } image ? Create(page.Builder.PageSize, image) : null;
    }

    /// <summary>Gets the grid of an image of a page.</summary>
    /// <param name="page">The size of the page in points.</param>
    /// <param name="options">The options of the image, or <see langword="null"/> when the page is not drawn for one.</param>
    internal static ChartPixelGrid? Create(SizeF page, RasterOptions? options)
    {
        if (options is null)
        {
            return null;
        }

        RectangleF region = options.Region ?? new RectangleF(0, 0, page.Width, page.Height);
        if (!(region.Width > 0 && region.Height > 0))
        {
            return null;
        }

        (double width, double height) = RasterSizing.GetSides(region.Width, region.Height, options);
        (width, height) = (Math.Round(width, MidpointRounding.AwayFromZero), Math.Round(height, MidpointRounding.AwayFromZero));
        return width >= 1 && height >= 1 && double.IsFinite(width) && double.IsFinite(height) ? new ChartPixelGrid(width / region.Width, height / region.Height, new Vector2(region.X, region.Y)) : null;
    }

    /// <summary>Gets the whole pixels that hold an area.</summary>
    /// <param name="area">The area.</param>
    /// <param name="corner">The place of the space of the area on the page.</param>
    internal ChartRect Enclose(ChartRect area, Vector2 corner)
    {
        (double x, double y) = ((double)corner.X - _origin.X, (double)corner.Y - _origin.Y);
        return ChartRect.FromEdges(First(area.X, x, _scaleX), First(area.Y, y, _scaleY), Last(area.Right, x, _scaleX), Last(area.Bottom, y, _scaleY));

        static double First(double place, double corner, double scale)
        {
            return (Math.Floor(((place + corner) * scale) + AreaTolerance) / scale) - corner;
        }

        static double Last(double place, double corner, double scale)
        {
            return (Math.Ceiling(((place + corner) * scale) - AreaTolerance) / scale) - corner;
        }
    }

    /// <summary>Moves the upright and level lines of a path so that they cover whole pixels. The ends of a line stay where they are along it.</summary>
    /// <param name="path">The lines.</param>
    /// <param name="width">Their width in points.</param>
    /// <param name="corner">The place of the space of the path on the page.</param>
    internal Path AlignLines(Path path, double width, Vector2 corner)
    {
        ArgumentNullException.ThrowIfNull(path);
        ReadOnlySpan<Vector2> points = path.Points;
        Vector2[] moved = points.ToArray();
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            if (verb == PathVerb.Close)
            {
                continue;
            }

            if (verb is not (PathVerb.MoveTo or PathVerb.LineTo))
            {
                return path;
            }

            if (verb == PathVerb.LineTo)
            {
                (Vector2 from, Vector2 to) = (points[next - 1], points[next]);
                if (from.X == to.X && from.Y != to.Y)
                {
                    moved[next - 1].X = moved[next].X = Line(from.X, width, corner.X - _origin.X, _scaleX);
                }
                else if (from.Y == to.Y && from.X != to.X)
                {
                    moved[next - 1].Y = moved[next].Y = Line(from.Y, width, corner.Y - _origin.Y, _scaleY);
                }
            }

            next++;
        }

        return Rebuild(path, moved);
    }

    /// <summary>Moves the edges of the boxes of a path to the nearest edges of pixels, or the lines around them as <see cref="AlignLines"/> does. What would vanish stays as it is.</summary>
    /// <param name="path">The boxes, each with four corners.</param>
    /// <param name="width">The width of the lines around them in points, or <see langword="null"/> for none.</param>
    /// <param name="corner">The place of the space of the path on the page.</param>
    internal Path AlignBoxes(Path path, double? width, Vector2 corner)
    {
        ArgumentNullException.ThrowIfNull(path);
        ReadOnlySpan<Vector2> points = path.Points;
        if (points.Length % 4 != 0 || path.Verbs.Length != points.Length / 4 * 5)
        {
            return path;
        }

        Vector2[] moved = points.ToArray();
        for (int i = 0; i < points.Length; i += 4)
        {
            // The corners run from the upper left to the right, as ChartAreaLayout.GetOutline has them.
            (Vector2 first, Vector2 third) = (points[i], points[i + 2]);
            if (points[i + 1] != new Vector2(third.X, first.Y) || points[i + 3] != new Vector2(first.X, third.Y) || first.X > third.X || first.Y > third.Y)
            {
                return path;
            }

            (float left, float right) = Box(first.X, third.X, width, corner.X - _origin.X, _scaleX);
            (float top, float bottom) = Box(first.Y, third.Y, width, corner.Y - _origin.Y, _scaleY);
            (moved[i], moved[i + 1], moved[i + 2], moved[i + 3]) = (new(left, top), new(right, top), new(right, bottom), new(left, bottom));
        }

        return Rebuild(path, moved);
    }

    private static float Line(double place, double width, double corner, double scale)
    {
        // A line of one pixel, or thinner, lies on the pixel in which its middle is.
        double half = Math.Max(1, Math.Round(width * scale, MidpointRounding.AwayFromZero)) / 2;
        return (float)(((Math.Floor(((place + corner) * scale) - half + 0.5 + Tolerance) + half) / scale) - corner);
    }

    private static (float From, float To) Box(double from, double to, double? width, double corner, double scale)
    {
        if (width is { } line)
        {
            return (Line(from, line, corner, scale), Line(to, line, corner, scale));
        }

        double first = Math.Floor(((from + corner) * scale) + 0.5 + Tolerance);
        double last = Math.Floor(((to + corner) * scale) + 0.5 + Tolerance);
        return last - first >= 1 ? ((float)((first / scale) - corner), (float)((last / scale) - corner)) : ((float)from, (float)to);
    }

    private static Path Rebuild(Path path, Vector2[] points)
    {
        var builder = new PathBuilder();
        builder.EnsureCapacity(path.Verbs.Length, points.Length);
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            _ = verb switch
            {
                PathVerb.MoveTo => builder.MoveTo(points[next++]),
                PathVerb.LineTo => builder.LineTo(points[next++]),
                _ => builder.Close(),
            };
        }

        return builder.ToPath();
    }
}
