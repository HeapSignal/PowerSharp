// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;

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
