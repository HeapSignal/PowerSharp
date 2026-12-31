// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>Predicts a block from the samples around it (clause 8.4.4.2).</summary>
/// <remarks>
/// The samples around a block of N columns stand in one row of 4N + 1 numbers: from the lowest one at the left up to the corner, which is
/// number 2N, and on to the last one at the top. Filling gaps and smoothing are then the same for both sides.
/// </remarks>
internal sealed class HevcIntraPredictor
{
    internal const int Planar = 0;
    internal const int Average = 1;
    internal const int Horizontal = 10;
    internal const int Vertical = 26;

    private const int MaxSize = 32;
    private const int FirstVerticalMode = 18;

    private readonly ushort[] _border = new ushort[(4 * MaxSize) + 1];
    private readonly ushort[] _smoothed = new ushort[(4 * MaxSize) + 1];
    private readonly ushort[] _reference = new ushort[(3 * MaxSize) + 1];
    private readonly ushort[] _turned = new ushort[MaxSize * MaxSize];

    /// <summary>Gets the row that takes the samples around the block.</summary>
    internal Span<ushort> Border => _border;

    /// <summary>Predicts the block from <see cref="Border"/>.</summary>
    /// <param name="target">The plane from the first sample of the block on.</param>
    /// <param name="stride">The samples from one row to the next.</param>
    /// <param name="log2Size">The binary logarithm of the block's size.</param>
    /// <param name="mode">predModeIntra.</param>
    /// <param name="depth">The bits of a sample.</param>
    /// <param name="smooth">Whether the samples around the block may be smoothed.</param>
    /// <param name="strong">Whether smoothing may replace them by a straight line.</param>
    /// <param name="filterEdges">Whether the first row and column of some modes are blended with the samples beside them.</param>
    internal void Predict(Span<ushort> target, int stride, int log2Size, int mode, int depth, bool smooth, bool strong, bool filterEdges)
    {
        int size = 1 << log2Size;
        ReadOnlySpan<ushort> border = _border.AsSpan(0, (4 * size) + 1);
        if (smooth && NeedsSmoothing(size, mode))
        {
            Smooth(border, _smoothed, size, strong && size == MaxSize, depth);
            border = _smoothed.AsSpan(0, border.Length);
        }

        filterEdges &= size < MaxSize;
        if (mode == Planar)
        {
            PredictPlanar(target, stride, border, log2Size);
        }
        else if (mode == Average)
        {
            PredictAverage(target, stride, border, log2Size, filterEdges);
        }
        else
        {
            PredictAngle(target, stride, border, size, mode, depth, filterEdges);
        }
    }

    // Table 8-4 and the conditions around it.
    private static bool NeedsSmoothing(int size, int mode)
    {
        if (mode == Average || size == 4)
        {
            return false;
        }

        int distance = Math.Min(Math.Abs(mode - Vertical), Math.Abs(mode - Horizontal));
        return distance > (size == 8 ? 7 : size == 16 ? 1 : 0);
    }

    private static void Smooth(ReadOnlySpan<ushort> border, Span<ushort> target, int size, bool strong, int depth)
    {
        int last = 4 * size;
        int corner = 2 * size;
        target[0] = border[0];
        target[last] = border[last];
        if (strong)
        {
            int limit = 1 << (depth - 5);
            if (Math.Abs(border[corner] + border[last] - (2 * border[corner + size])) < limit
                && Math.Abs(border[corner] + border[0] - (2 * border[corner - size])) < limit)
            {
                target[corner] = border[corner];
                for (int i = 1; i < corner; i++)
                {
                    target[corner + i] = (ushort)((((64 - i) * border[corner]) + (i * border[last]) + 32) >> 6);
                    target[corner - i] = (ushort)((((64 - i) * border[corner]) + (i * border[0]) + 32) >> 6);
                }

                return;
            }
        }

        for (int i = 1; i < last; i++)
        {
            target[i] = (ushort)((border[i - 1] + (2 * border[i]) + border[i + 1] + 2) >> 2);
        }
    }

    private static void PredictPlanar(Span<ushort> target, int stride, ReadOnlySpan<ushort> border, int log2Size)
    {
        int size = 1 << log2Size;
        int corner = 2 * size;
        ReadOnlySpan<ushort> top = border.Slice(corner + 1, size + 1);
        int right = top[size];
        int bottom = border[corner - 1 - size];
        for (int y = 0; y < size; y++)
        {
            Span<ushort> row = target.Slice(y * stride, size);
            int left = border[corner - 1 - y];
            for (int x = 0; x < row.Length; x++)
            {
                int across = ((size - 1 - x) * left) + ((x + 1) * right);
                int down = ((size - 1 - y) * top[x]) + ((y + 1) * bottom);
                row[x] = (ushort)((across + down + size) >> (log2Size + 1));
            }
        }
    }

    private static void PredictAverage(Span<ushort> target, int stride, ReadOnlySpan<ushort> border, int log2Size, bool filterEdges)
    {
        int size = 1 << log2Size;
        int corner = 2 * size;
        int sum = size;
        for (int i = 1; i <= size; i++)
        {
            sum += border[corner + i] + border[corner - i];
        }

        int average = sum >> (log2Size + 1);
        for (int y = 0; y < size; y++)
        {
            target.Slice(y * stride, size).Fill((ushort)average);
        }

        if (!filterEdges)
        {
            return;
        }

        target[0] = (ushort)((border[corner - 1] + (2 * average) + border[corner + 1] + 2) >> 2);
        for (int i = 1; i < size; i++)
        {
            target[i] = (ushort)((border[corner + 1 + i] + (3 * average) + 2) >> 2);
            target[i * stride] = (ushort)((border[corner - 1 - i] + (3 * average) + 2) >> 2);
        }
    }

    private void PredictAngle(Span<ushort> target, int stride, ReadOnlySpan<ushort> border, int size, int mode, int depth, bool filterEdges)
    {
        bool vertical = mode >= FirstVerticalMode;
        int corner = 2 * size;
        int side = vertical ? 1 : -1;
        int angle = HevcTables.PredictionAngle[mode - 2];

        // The number 0 of the clause is number "size" here, because the row goes on to the left.
        Span<ushort> reference = _reference;
        for (int i = 0; i <= size; i++)
        {
            reference[size + i] = border[corner + (side * i)];
        }

        int last = (size * angle) >> 5;
        if (angle < 0)
        {
            if (last < -1)
            {
                int inverse = HevcTables.InverseAngle[mode - 11];
                for (int i = -1; i >= last; i--)
                {
                    reference[size + i] = border[corner - (side * (((i * inverse) + 128) >> 8))];
                }
            }
        }
        else
        {
            for (int i = size + 1; i <= 2 * size; i++)
            {
                reference[size + i] = border[corner + (side * i)];
            }
        }

        Span<ushort> lines = vertical ? target : _turned;
        int lineStride = vertical ? stride : size;
        for (int line = 0; line < size; line++)
        {
            int offset = (line + 1) * angle;
            Interpolate(reference.Slice(size + (offset >> 5) + 1), lines.Slice(line * lineStride, size), offset & 31);
        }

        if (filterEdges && angle == 0)
        {
            int peak = (1 << depth) - 1;
            for (int line = 0; line < size; line++)
            {
                int blended = reference[size + 1] + ((border[corner - (side * (line + 1))] - border[corner]) >> 1);
                lines[line * lineStride] = (ushort)Math.Clamp(blended, 0, peak);
            }
        }

        if (!vertical)
        {
            Turn(lines, target, stride, size);
        }
    }

    private static void Interpolate(ReadOnlySpan<ushort> reference, Span<ushort> target, int fraction)
    {
        if (fraction == 0)
        {
            reference[..target.Length].CopyTo(target);
            return;
        }

        reference = reference[..(target.Length + 1)];
        for (int x = 0; x < target.Length; x++)
        {
            target[x] = (ushort)((((32 - fraction) * reference[x]) + (fraction * reference[x + 1]) + 16) >> 5);
        }
    }

    private static void Turn(ReadOnlySpan<ushort> source, Span<ushort> target, int stride, int size)
    {
        for (int y = 0; y < size; y++)
        {
            Span<ushort> row = target.Slice(y * stride, size);
            for (int x = 0; x < row.Length; x++)
            {
                row[x] = source[(x * size) + y];
            }
        }
    }
}
