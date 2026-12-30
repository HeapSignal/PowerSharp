// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;

namespace PowerSharp.Imaging.Svg.Filters;

/// <summary>The pixel operations of <c>feConvolveMatrix</c> and <c>feDisplacementMap</c> (FR-IMG-520, Filter Effects Module Level 1 sections 9.9 and 9.11) on premultiplied images.</summary>
/// <remarks>
/// <para>
/// <b>Convolution.</b> The elements of the matrix lie one kernel unit apart, which may be more than a pixel of the grid; between pixels the input is taken bilinearly. For a unit of two
/// pixels the mean of four neighbouring results is the result of a grid of half the resolution, so a picture looks the same at every resolution.
/// </para>
/// <para>
/// The bias shifts the colours and leaves the alpha: a gradient that fades to transparent still does with a bias (test filters-conv-04-f of the suite).
/// </para>
/// <para>
/// <b>Displacement.</b> The input is taken bilinearly between pixels, and is transparent beyond the grid.
/// </para>
/// </remarks>
internal static class ConvolutionDisplacement
{
    /// <summary>Applies a convolution matrix to the pixels of a rectangle.</summary>
    /// <param name="source">The input.</param>
    /// <param name="area">The rectangle that is written, and at whose edges <paramref name="edge"/> applies.</param>
    /// <param name="kernel">The matrix with its size, target, divisor and bias.</param>
    /// <param name="edge">What lies beyond the edges.</param>
    /// <param name="unitX">The distance of the columns of the matrix in pixels.</param>
    /// <param name="unitY">The distance of its rows in pixels.</param>
    /// <param name="ct">The token that cancels the work.</param>
    /// <returns>A new image.</returns>
    internal static FilterImage Convolve(FilterImage source, PixelRect area, FilterKernel kernel, FilterEdgeMode edge, double unitX, double unitY, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(kernel);
        var result = new FilterImage(source.Width, source.Height);
        if (area.Width <= 0 || area.Height <= 0)
        {
            return result;
        }

        ReadOnlySpan<Vector4> input = System.Runtime.InteropServices.MemoryMarshal.Cast<float, Vector4>(source.Pixels);
        Span<Vector4> output = System.Runtime.InteropServices.MemoryMarshal.Cast<float, Vector4>(result.Pixels.AsSpan());
        Tap[] columns = Taps(kernel.Columns, kernel.TargetX, unitX);
        Tap[] rows = Taps(kernel.Rows, kernel.TargetY, unitY);

        // The pixels of every column of the matrix for each x, or -1 beyond an edge.
        int[] across = Indices(columns, area.X, area.Width, edge);
        int[] down = new int[2];
        float scale = (float)(1 / kernel.Divisor);
        float bias = (float)kernel.Bias;
        var sums = new Vector4[area.Width];
        for (int y = area.Y; y < area.Y + area.Height; y++)
        {
            ct.ThrowIfCancellationRequested();
            Array.Clear(sums);
            for (int row = 0; row < rows.Length; row++)
            {
                Tap tap = rows[row];
                down[0] = Map(y + tap.Offset, area.Y, area.Height, edge);
                down[1] = Map(y + tap.Offset + 1, area.Y, area.Height, edge);
                for (int part = 0; part < 2; part++)
                {
                    float weightY = part == 0 ? 1 - tap.Fraction : tap.Fraction;
                    if (weightY == 0 || down[part] < 0)
                    {
                        continue;
                    }

                    ReadOnlySpan<Vector4> line = input.Slice(down[part] * source.Width, source.Width);
                    for (int column = 0; column < columns.Length; column++)
                    {
                        // The matrix is turned by half a turn against the input.
                        float weight = (float)kernel.Values[(((kernel.Rows - row - 1) * kernel.Columns) + kernel.Columns) - column - 1] * weightY;
                        if (weight == 0)
                        {
                            continue;
                        }

                        float fraction = columns[column].Fraction;
                        AddLine(line, across.AsSpan(column * 2 * area.Width, area.Width), weight * (1 - fraction), kernel.PreserveAlpha, sums);
                        if (fraction != 0)
                        {
                            AddLine(line, across.AsSpan(((column * 2) + 1) * area.Width, area.Width), weight * fraction, kernel.PreserveAlpha, sums);
                        }
                    }
                }
            }

            int at = (y * source.Width) + area.X;
            for (int x = 0; x < sums.Length; x++)
            {
                float alpha = input[at + x].W;
                Vector4 value = (sums[x] * scale) + new Vector4(bias * alpha, bias * alpha, bias * alpha, 0);
                if (kernel.PreserveAlpha)
                {
                    value = Vector4.Clamp(value, Vector4.Zero, Vector4.One) * alpha;
                    value.W = alpha;
                }
                else
                {
                    value.W = Math.Clamp(value.W, 0, 1);
                    value = Vector4.Clamp(value, Vector4.Zero, new Vector4(value.W));
                }

                // A matrix with infinite sums gives transparent pixels and no NaN.
                output[at + x] = float.IsFinite(value.X + value.Y + value.Z + value.W) ? value : Vector4.Zero;
            }
        }

        return result;
    }

    /// <summary>Moves the pixels of an input by the colours of a map: P'(x, y) = P(x + scaleX × (X(x, y) − 0.5), y + scaleY × (Y(x, y) − 0.5)).</summary>
    /// <param name="source">The input.</param>
    /// <param name="map">The map in the colour space of the primitive.</param>
    /// <param name="area">The rectangle that is written.</param>
    /// <param name="scaleX">The <c>scale</c> in pixels along x.</param>
    /// <param name="scaleY">The <c>scale</c> in pixels along y.</param>
    /// <param name="channelX">The component of the map that moves along x: 0 red, 1 green, 2 blue, 3 alpha.</param>
    /// <param name="channelY">The component of the map that moves along y.</param>
    /// <param name="ct">The token that cancels the work.</param>
    /// <returns>A new image.</returns>
    internal static FilterImage Displace(FilterImage source, FilterImage map, PixelRect area, double scaleX, double scaleY, int channelX, int channelY, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(map);
        var result = new FilterImage(source.Width, source.Height);
        ReadOnlySpan<Vector4> input = System.Runtime.InteropServices.MemoryMarshal.Cast<float, Vector4>(source.Pixels);
        Span<Vector4> output = System.Runtime.InteropServices.MemoryMarshal.Cast<float, Vector4>(result.Pixels.AsSpan());
        for (int y = area.Y; y < area.Y + area.Height; y++)
        {
            ct.ThrowIfCancellationRequested();
            for (int x = area.X; x < area.X + area.Width; x++)
            {
                int at = (y * source.Width) + x;
                double fromX = x + (scaleX * (Component(map.Pixels, at * 4, channelX) - 0.5));
                double fromY = y + (scaleY * (Component(map.Pixels, at * 4, channelY) - 0.5));
                output[at] = Sample(input, source.Width, source.Height, fromX, fromY);
            }
        }

        return result;
    }

    // A component without the alpha in it; that of a transparent pixel is 0.
    private static double Component(float[] pixels, int at, int channel)
    {
        float alpha = pixels[at + 3];
        return channel == 3 ? alpha : alpha > 0 ? Math.Min(pixels[at + channel] / alpha, 1) : 0;
    }

    private static Vector4 Sample(ReadOnlySpan<Vector4> pixels, int width, int height, double x, double y)
    {
        if (!(x > -1) || !(y > -1) || !(x < width) || !(y < height))
        {
            return Vector4.Zero;
        }

        int left = (int)Math.Floor(x);
        int top = (int)Math.Floor(y);
        float fx = (float)(x - left);
        float fy = (float)(y - top);
        var above = Vector4.Lerp(At(pixels, width, height, left, top), At(pixels, width, height, left + 1, top), fx);
        var below = Vector4.Lerp(At(pixels, width, height, left, top + 1), At(pixels, width, height, left + 1, top + 1), fx);
        return Vector4.Lerp(above, below, fy);
    }

    private static Vector4 At(ReadOnlySpan<Vector4> pixels, int width, int height, int x, int y)
    {
        return (uint)x < (uint)width && (uint)y < (uint)height ? pixels[(y * width) + x] : Vector4.Zero;
    }

    private static void AddLine(ReadOnlySpan<Vector4> line, ReadOnlySpan<int> from, float weight, bool withoutAlpha, Span<Vector4> sums)
    {
        for (int x = 0; x < sums.Length; x++)
        {
            int at = from[x];
            if (at < 0)
            {
                continue;
            }

            Vector4 value = line[at];
            if (withoutAlpha)
            {
                value = value.W > 0 ? value / value.W : Vector4.Zero;
            }

            sums[x] += value * weight;
        }
    }

    private static Tap[] Taps(int count, int target, double unit)
    {
        var taps = new Tap[count];
        for (int i = 0; i < count; i++)
        {
            double offset = Math.Clamp((i - target) * unit, -1e6, 1e6);
            double whole = Math.Floor(offset + 1e-6);
            double fraction = Math.Max(offset - whole, 0);
            taps[i] = new Tap((int)whole, fraction < 1e-3 ? 0 : (float)fraction);
        }

        return taps;
    }

    private static int[] Indices(Tap[] taps, int start, int length, FilterEdgeMode edge)
    {
        int[] indices = new int[taps.Length * 2 * length];
        for (int i = 0; i < indices.Length; i++)
        {
            int tap = i / length;
            indices[i] = Map(start + (i % length) + taps[tap / 2].Offset + (tap % 2), start, length, edge);
        }

        return indices;
    }

    // A coordinate inside of the edges, or -1 for transparent black.
    private static int Map(int at, int start, int length, FilterEdgeMode edge)
    {
        int inside = at - start;
        if ((uint)inside < (uint)length)
        {
            return at;
        }

        return edge switch
        {
            FilterEdgeMode.Duplicate => start + Math.Clamp(inside, 0, length - 1),
            FilterEdgeMode.Wrap => start + ((inside % length) + length) % length,
            _ => -1,
        };
    }

    /// <summary>The place of a row or column of the matrix from the target pixel: whole pixels and the part of the next one.</summary>
    private readonly record struct Tap(int Offset, float Fraction);
}

/// <summary>The matrix of an <c>feConvolveMatrix</c> primitive.</summary>
/// <param name="Columns">The number of columns (<c>order</c> along x).</param>
/// <param name="Rows">The number of rows.</param>
/// <param name="Values">The elements, row by row.</param>
/// <param name="TargetX">The column that lies on the pixel that is computed.</param>
/// <param name="TargetY">The row that lies on it.</param>
/// <param name="Divisor">What the sum is divided by, not 0.</param>
/// <param name="Bias">What is added, times the alpha of the pixel.</param>
/// <param name="PreserveAlpha">Whether the alpha of the input stays as it is.</param>
internal sealed record FilterKernel(int Columns, int Rows, double[] Values, int TargetX, int TargetY, double Divisor, double Bias, bool PreserveAlpha);
