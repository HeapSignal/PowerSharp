// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// Recognizes the tile of a hatch: a sub-list of nothing but filled paths with horizontal and vertical edges, as the pattern fills of presentations and the hatch brushes of metafiles
/// have it. Its cells are to look alike, so they take whole pixels; any other tile keeps its size.
/// </summary>
internal static class TileHatch
{
    /// <summary>Tells whether a sub-list is a hatch.</summary>
    /// <param name="page">The page with the sub-list.</param>
    /// <param name="tile">The sub-list.</param>
    /// <returns><see langword="true"/> for a hatch.</returns>
    internal static bool Is(DisplayList page, SubListId tile)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!page.Resources.SubLists.TryGet(tile, out SubList? list) || list is null)
        {
            return false;
        }

        foreach (Command command in list.Commands)
        {
            if (command.Opcode != Opcode.FillPath || !page.Resources.Paths.TryGet(command.AsFillPath().Path, out Path? path) || !HasCells(path!))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The width and the height in pixels of the tile that a hatch is drawn in before it is scaled, 8 pixels for each cell.</summary>
    internal const int Side = 64;

    private const int Cells = 8;

    // The tile of a pattern fill of a presentation in points: 8 cells of 0.75.
    private const float PatternSize = 6;

    /// <summary>
    /// Tells whether a hatch of a size is scaled from a tile of <see cref="Side"/> pixels: it is the tile of a pattern fill of a presentation, 8 by 8 cells
    /// in 6 points, and its cells are larger than a pixel and smaller than 8. No other hatch was measured, so all others keep the coverage of their cells. Measured in PowerPoint with the 54 patterns at 300 dpi, where a tile has 25 pixels: a pixel on the border of two cells has
    /// 0.18, 0.5 and 0.82 of a cell that covers 0.375, 0.5 and 0.625 of it, and nothing of one that covers less, which is a bilinear sample of that tile.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="tile">The sub-list.</param>
    /// <param name="rect">The tile in the space of the sub-list.</param>
    /// <param name="width">The width of the tile in pixels.</param>
    /// <param name="height">The height of the tile in pixels.</param>
    internal static bool IsScaled(DisplayList page, SubListId tile, RectangleF rect, int width, int height)
    {
        if (rect != new RectangleF(0, 0, PatternSize, PatternSize) || width is <= Cells or >= Side || height is <= Cells or >= Side || !Is(page, tile) || !page.Resources.SubLists.TryGet(tile, out SubList? list))
        {
            return false;
        }

        foreach (Command command in list!.Commands)
        {
            if (!page.Resources.Paths.TryGet(command.AsFillPath().Path, out Path? path))
            {
                return false;
            }

            foreach (Vector2 point in path!.Points)
            {
                if (!IsWhole(point.X, rect.X, rect.Width) || !IsWhole(point.Y, rect.Y, rect.Height))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool IsWhole(float value, float from, float size)
    {
        double cells = ((double)value - from) * Cells / size;
        return Math.Abs(cells - Math.Round(cells)) < 1e-3;
    }

    private static bool HasCells(Path path)
    {
        ReadOnlySpan<Vector2> points = path.Points;
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    next++;
                    break;
                case PathVerb.LineTo:
                    if (points[next].X != points[next - 1].X && points[next].Y != points[next - 1].Y)
                    {
                        return false;
                    }

                    next++;
                    break;
                case PathVerb.Close:
                    break;
                default:
                    return false;
            }
        }

        return true;
    }
}
