// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Islands;

/// <summary>
/// The surface on which an island is drawn. The backdrop of an island must look as it does on the page, so when it has effects, whose content outside
/// the island can reach into it, the surface stands for the whole page and keeps the pixels of the island only.
/// </summary>
/// <param name="Left">The device column of the page at which the surface starts.</param>
/// <param name="Top">The device row of the page at which the surface starts.</param>
/// <param name="Width">The width of the surface in pixels.</param>
/// <param name="Height">The height of the surface in pixels.</param>
/// <param name="Island">The place of the island on the surface.</param>
/// <param name="KeepsAll">Whether the pixels around the island are needed too, because an effect reads all of its layer.</param>
internal readonly record struct IslandArea(long Left, long Top, int Width, int Height, LayerRect Island, bool KeepsAll)
{
    /// <summary>Gets the surface that is the island itself.</summary>
    internal static IslandArea OfIsland(IslandGrid grid)
    {
        return new IslandArea(grid.Left, grid.Top, grid.Width, grid.Height, new LayerRect(0, 0, grid.Width, grid.Height), KeepsAll: false);
    }

    /// <summary>Gets the surface for an island with its backdrop.</summary>
    /// <param name="page">The page.</param>
    /// <param name="spans">The commands that are drawn.</param>
    /// <param name="grid">The pixels of the island.</param>
    /// <param name="limits">The limits of the backend; a page with more pixels than an island may have is not kept as a whole.</param>
    /// <returns>The surface.</returns>
    internal static IslandArea OfBackdrop(DisplayList page, ReadOnlySpan<(int First, int End)> spans, IslandGrid grid, RasterLimits limits)
    {
        double reach = 0.0;
        foreach ((int first, int end) in spans)
        {
            if (end == first + 1 && page.Commands[first].Opcode == Opcode.PushLayer)
            {
                // A layer around the island, of which only the box counts.
                continue;
            }

            foreach (Command command in page.Commands[first..end])
            {
                reach = Math.Max(reach, Reach(page, command, limits.MaxEffectRadiusPoints));
            }
        }

        if (reach == 0.0)
        {
            return OfIsland(grid);
        }

        long left = Math.Min(grid.Left, 0L);
        long top = Math.Min(grid.Top, 0L);
        long right = Math.Max(grid.Right, (long)Math.Min(Math.Ceiling(IslandGrid.ToDevice(page.PageSize.Width, grid.Dpi)), IslandGrid.MaxDeviceOffset));
        long bottom = Math.Max(grid.Bottom, (long)Math.Min(Math.Ceiling(IslandGrid.ToDevice(page.PageSize.Height, grid.Dpi)), IslandGrid.MaxDeviceOffset));
        var island = new LayerRect((int)(grid.Left - left), (int)(grid.Top - top), (int)(grid.Right - left), (int)(grid.Bottom - top));
        bool keepsAll = double.IsInfinity(reach) && (right - left) * (bottom - top) <= limits.MaxRasterIslandPixels;
        return new IslandArea(left, top, (int)(right - left), (int)(bottom - top), island, keepsAll);
    }

    /// <summary>Gets the matrix from page points to the pixels of the surface.</summary>
    internal Matrix3x2 Transform(IslandGrid grid)
    {
        return new Matrix3x2(grid.Scale, 0f, 0f, grid.Scale, -(float)Left, -(float)Top);
    }

    // 0 for a command without effects, infinity for one whose effects need the whole layer, and any other number for effects that find their
    // surroundings themselves (LayerSurfaceAllocator).
    private static double Reach(DisplayList page, Command command, float maxRadius)
    {
        switch (command.Opcode)
        {
            case Opcode.PushLayer:
                {
                    LayerParams layer = command.AsPushLayer(page.Payloads).Parameters;
                    double mask = layer.Mask is { } soft ? TileReach.Of(page, soft.SubList.Index, Matrix3x2.Identity, maxRadius) : 0.0;
                    if (layer.Effects is not { IsEmpty: false })
                    {
                        return mask;
                    }

                    return layer.Isolated && EffectReach.IsLocal(in layer) ? Math.Max(mask, 1.0) : double.PositiveInfinity;
                }

            case Opcode.DrawList:
                return TileReach.Of(page, command.AsDrawList(page.Payloads).SubList.Index, Matrix3x2.Identity, maxRadius);
            case Opcode.DrawImage:
                return page.Resources.Images.TryGet(command.AsDrawImage(page.Payloads).Image, out object? image) && image is ImageResource { VectorContent: { } content }
                    && TileReach.Of(page, content.Index, Matrix3x2.Identity, maxRadius) > 0.0
                    ? double.PositiveInfinity
                    : 0.0;
            default:
                return 0.0;
        }
    }
}
