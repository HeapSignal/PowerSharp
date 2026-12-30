// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Geometry;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// The table indices of a shape gradient whose focus is a point (spec 25 section 6.5, FR-RAS-134): t is the part of the way from the focus through a
/// pixel to where that ray leaves the shape, so the lines of equal color are smaller copies of the outline.
/// </summary>
/// <remarks>
/// <para>
/// Measured in PowerPoint with a hexagon and a focus in its center and in the four corners of its box: every pixel is within 3 of 255. In the triangle
/// of the focus and an edge, t grows evenly from the focus to the edge. Only an edge that the ray leaves the shape by counts; where there is more than
/// one, as in a shape with notches, it is the first one behind the pixel, which is the largest t of at most 1. Where no triangle lies, t is 1.
/// </para>
/// <para>
/// Neighbors share a corner and test it with the same products, so no pixel between them is left out. The native core has the same operations in the
/// same order.
/// </para>
/// </remarks>
internal static class ShapeGradientFan
{
    // No map takes more work than this many tests for each pixel of its box; a longer outline gets the distances.
    private const double MaxWorkPerPixel = 64;

    private const ushort None = ushort.MaxValue;

    /// <summary>Writes the indices of the pixels of a window.</summary>
    /// <param name="context">The context of the render, which can be cancelled.</param>
    /// <param name="edges">The closed outline in pixels of the box.</param>
    /// <param name="focusX">The column of the focus in the box.</param>
    /// <param name="focusY">The row of the focus in the box.</param>
    /// <param name="pixels">The number of pixels of the box.</param>
    /// <param name="left">The first column of the window in the box.</param>
    /// <param name="top">The first row of the window in the box.</param>
    /// <param name="width">The width of the window.</param>
    /// <param name="height">The height of the window.</param>
    /// <param name="indices">Receives the indices, row after row.</param>
    /// <returns><see langword="false"/> when the outline has no direction or too many edges; nothing is written then.</returns>
    internal static bool TryWrite(RenderContext context, ReadOnlySpan<DeviceEdge> edges, double focusX, double focusY, long pixels, int left, int top, int width, int height, Span<ushort> indices)
    {
        double direction = GetDirection(edges, focusX, focusY, pixels);
        if (direction == 0)
        {
            return false;
        }

        indices[..(width * height)].Fill(None);
        for (int i = 0; i < edges.Length; i++)
        {
            if (i % SpanCompositor.CancellationCheckRows == 0)
            {
                context.ThrowIfCancellationRequested();
            }

            DeviceEdge edge = edges[i];
            double ax = edge.X0 - focusX;
            double ay = edge.Y0 - focusY;
            double bx = edge.X1 - focusX;
            double by = edge.Y1 - focusY;
            double cross = (ax * by) - (ay * bx);
            if (!(cross * direction > 0))
            {
                continue;
            }

            double ex = bx - ax;
            double ey = by - ay;
            double lowest = Math.Max(Math.Ceiling(focusY + Math.Min(0, Math.Min(ay, by)) - 0.5), top);
            double highest = Math.Min(Math.Floor(focusY + Math.Max(0, Math.Max(ay, by)) - 0.5), top + height - 1.0);
            for (int y = (int)Math.Min(lowest, top + (double)height); y <= highest; y++)
            {
                double py = y + 0.5 - focusY;
                (double from, double to) = GetSpan(ax, ay, bx, by, py);
                double first = Math.Max(Math.Floor(focusX + from - 0.5) - 1, left);
                double last = Math.Min(Math.Ceiling(focusX + to - 0.5) + 1, left + width - 1.0);
                Span<ushort> row = indices.Slice((y - top) * width, width);
                for (int x = (int)Math.Min(first, left + (double)width); x <= last; x++)
                {
                    double px = x + 0.5 - focusX;
                    if (!(((ax * py) - (ay * px)) * direction >= 0 && ((px * by) - (py * bx)) * direction > 0))
                    {
                        continue;
                    }

                    double t = ((px * ey) - (py * ex)) / cross;
                    if (t <= 1)
                    {
                        ushort index = (ushort)GradientLut.IndexOf((float)t);
                        ref ushort entry = ref row[x - left];
                        entry = entry == None ? index : Math.Max(entry, index);
                    }
                }
            }
        }

        Finish(indices[..(width * height)], focusX, focusY, left, top, width);
        return true;
    }

    // 1 or -1 for the way around the shape, and 0 when it has none or the triangles are too many or too large.
    private static double GetDirection(ReadOnlySpan<DeviceEdge> edges, double focusX, double focusY, long pixels)
    {
        double area = 0;
        double work = 0;
        foreach (DeviceEdge edge in edges)
        {
            double ax = edge.X0 - focusX;
            double ay = edge.Y0 - focusY;
            double bx = edge.X1 - focusX;
            double by = edge.Y1 - focusY;
            double cross = (ax * by) - (ay * bx);
            area += cross;
            work += (Math.Abs(cross) / 2) + (4 * (Math.Max(0, Math.Max(ay, by)) - Math.Min(0, Math.Min(ay, by)))) + 1;
        }

        return !(work <= MaxWorkPerPixel * pixels) ? 0 : area > 0 ? 1 : area < 0 ? -1 : 0;
    }

    // Where a row crosses the triangle of the focus and an edge, from the focus on; a little more does no harm.
    private static (double From, double To) GetSpan(double ax, double ay, double bx, double by, double y)
    {
        double from = double.PositiveInfinity;
        double to = double.NegativeInfinity;
        Include(0, 0, ax, ay, y, ref from, ref to);
        Include(0, 0, bx, by, y, ref from, ref to);
        Include(ax, ay, bx, by, y, ref from, ref to);
        return (from, to);
    }

    private static void Include(double ax, double ay, double bx, double by, double y, ref double from, ref double to)
    {
        if (y < Math.Min(ay, by) || y > Math.Max(ay, by))
        {
            return;
        }

        double x = ay == by ? ax : ax + ((bx - ax) * ((y - ay) / (by - ay)));
        double other = ay == by ? bx : x;
        from = Math.Min(from, Math.Min(x, other));
        to = Math.Max(to, Math.Max(x, other));
    }

    // The pixel at the focus has no ray.
    private static void Finish(Span<ushort> indices, double focusX, double focusY, int left, int top, int width)
    {
        for (int i = 0; i < indices.Length; i++)
        {
            if (indices[i] == None)
            {
                bool isFocus = left + (i % width) + 0.5 == focusX && top + (i / width) + 0.5 == focusY;
                indices[i] = isFocus ? (ushort)0 : (ushort)GradientLut.LastIndex;
            }
        }
    }
}
