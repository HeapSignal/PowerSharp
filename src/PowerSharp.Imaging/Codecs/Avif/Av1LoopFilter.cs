// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>The deblocking filter (AV1 specification, section 7.14), for frames whose blocks are all intra.</summary>
internal static class Av1LoopFilter
{
    internal static void Apply(Av1Frame frame, CancellationToken cancellationToken)
    {
        Av1FrameHeader header = frame.Header;
        if (header.LoopFilterLevel[0] == 0 && header.LoopFilterLevel[1] == 0)
        {
            return;
        }

        for (int plane = 0; plane < frame.Planes.Length; plane++)
        {
            if (plane > 0 && header.LoopFilterLevel[plane + 1] == 0)
            {
                continue;
            }

            for (int pass = 0; pass < 2; pass++)
            {
                FilterPlane(frame, plane, pass, cancellationToken);
            }
        }
    }

    private static void FilterPlane(Av1Frame frame, int plane, int pass, CancellationToken cancellationToken)
    {
        Av1FrameHeader header = frame.Header;
        int subX = frame.SubX(plane);
        int subY = frame.SubY(plane);
        int columns = header.MiColumns >> subX;
        int rows = Math.Min(header.MiRows >> subY, (((header.FrameHeight + 3) >> 2) + subY) >> subY);
        int visible = Math.Min(columns, (((header.FrameWidth + 3) >> 2) + subX) >> subX);
        int kind = plane == 0 ? pass : plane + 1;
        byte[] sizes = frame.TransformSizes[plane];
        Av1Plane target = frame.Planes[plane];
        int common = Math.Clamp(header.LoopFilterLevel[kind] + (header.LoopFilterIntraDelta << (header.LoopFilterLevel[kind] >> 5)), 0, 63);
        ReadOnlySpan<byte> log2 = pass == 0 ? Av1Sizes.TxWidthLog2 : Av1Sizes.TxHeightLog2;
        int across = pass == 0 ? 1 : target.Stride;
        int along = pass == 0 ? target.Stride : 1;
        int back = pass == 0 ? 1 : columns;
        for (int row = pass; row < rows; row++)
        {
            if ((row & 15) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            for (int column = 1 - pass; column < visible; column++)
            {
                int at = (row * columns) + column;
                int size = log2[sizes[at]];
                if ((((pass == 0 ? column : row) * 4) & ((1 << size) - 1)) != 0)
                {
                    continue;
                }

                int level = common;
                if (frame.VariableFilterLevels)
                {
                    int unit = (((row << subY) | subY) * header.MiColumns) + ((column << subX) | subX);
                    level = frame.FilterLevels[(unit * 4) + kind];
                    if (level == 0)
                    {
                        unit -= pass == 0 ? 1 << subX : header.MiColumns << subY;
                        level = frame.FilterLevels[(unit * 4) + kind];
                    }
                }

                if (level == 0)
                {
                    continue;
                }

                int filter = Math.Min(Math.Min(size, (int)log2[sizes[at - back]]), plane == 0 ? 4 : 3);
                FilterEdge(target.Samples, (row * 4 * target.Stride) + (column * 4), across, along, filter, plane > 0, level, header.LoopFilterSharpness, frame.Sequence.BitDepth - 8);
            }
        }
    }

    // Filters the four samples along an edge.
    private static void FilterEdge(ushort[] samples, int at, int across, int along, int sizeLog2, bool chroma, int level, int sharpness, int depth)
    {
        int limit = level >> (sharpness > 4 ? 2 : sharpness > 0 ? 1 : 0);
        limit = Math.Max(1, sharpness > 0 ? Math.Min(9 - sharpness, limit) : limit);
        int blockLimit = ((2 * (level + 2)) + limit) << depth;
        int threshold = (level >> 4) << depth;
        limit <<= depth;
        int flatLimit = 1 << depth;
        for (int i = 0; i < 4; i++, at += along)
        {
            int p0 = samples[at - across];
            int p1 = samples[at - (2 * across)];
            int q0 = samples[at];
            int q1 = samples[at + across];
            if (Math.Abs(p1 - p0) > limit || Math.Abs(q1 - q0) > limit || (Math.Abs(p0 - q0) * 2) + (Math.Abs(p1 - q1) / 2) > blockLimit)
            {
                continue;
            }

            bool flat = false;
            if (sizeLog2 > 2)
            {
                int p2 = samples[at - (3 * across)];
                int q2 = samples[at + (2 * across)];
                if (Math.Abs(p2 - p1) > limit || Math.Abs(q2 - q1) > limit)
                {
                    continue;
                }

                flat = Math.Abs(p1 - p0) <= flatLimit && Math.Abs(q1 - q0) <= flatLimit && Math.Abs(p2 - p0) <= flatLimit && Math.Abs(q2 - q0) <= flatLimit;
                if (!chroma)
                {
                    int p3 = samples[at - (4 * across)];
                    int q3 = samples[at + (3 * across)];
                    if (Math.Abs(p3 - p2) > limit || Math.Abs(q3 - q2) > limit)
                    {
                        continue;
                    }

                    flat = flat && Math.Abs(p3 - p0) <= flatLimit && Math.Abs(q3 - q0) <= flatLimit;
                }
            }

            if (!flat)
            {
                FilterNarrow(samples, at, across, Math.Abs(p1 - p0) > threshold || Math.Abs(q1 - q0) > threshold, depth);
                continue;
            }

            bool wide = sizeLog2 > 3;
            for (int j = 4; wide && j < 7; j++)
            {
                wide = Math.Abs(samples[at - ((j + 1) * across)] - p0) <= flatLimit && Math.Abs(samples[at + (j * across)] - q0) <= flatLimit;
            }

            FilterWide(samples, at, across, wide ? 6 : chroma ? 2 : 3, wide || chroma ? 1 : 0, wide ? 4 : 3);
        }
    }

    private static void FilterNarrow(ushort[] samples, int at, int across, bool highVariance, int depth)
    {
        int middle = 0x80 << depth;
        int least = -middle;
        int most = middle - 1;
        int p1 = samples[at - (2 * across)] - middle;
        int p0 = samples[at - across] - middle;
        int q0 = samples[at] - middle;
        int q1 = samples[at + across] - middle;
        int filter = highVariance ? Math.Clamp(p1 - q1, least, most) : 0;
        filter = Math.Clamp(filter + (3 * (q0 - p0)), least, most);
        int first = Math.Clamp(filter + 4, least, most) >> 3;
        int second = Math.Clamp(filter + 3, least, most) >> 3;
        samples[at] = (ushort)(Math.Clamp(q0 - first, least, most) + middle);
        samples[at - across] = (ushort)(Math.Clamp(p0 + second, least, most) + middle);
        if (!highVariance)
        {
            filter = (first + 1) >> 1;
            samples[at + across] = (ushort)(Math.Clamp(q1 - filter, least, most) + middle);
            samples[at - (2 * across)] = (ushort)(Math.Clamp(p1 + filter, least, most) + middle);
        }
    }

    private static void FilterWide(ushort[] samples, int at, int across, int n, int doubled, int log2)
    {
        Span<int> source = stackalloc int[14];
        source = source[..((2 * n) + 2)];
        for (int i = 0; i < source.Length; i++)
        {
            source[i] = samples[at + ((i - n - 1) * across)];
        }

        for (int i = -n; i < n; i++)
        {
            int sum = (1 << log2) >> 1;
            for (int j = -n; j <= n; j++)
            {
                int sample = source[Math.Clamp(i + j, -(n + 1), n) + n + 1];
                sum += Math.Abs(j) <= doubled ? 2 * sample : sample;
            }

            samples[at + (i * across)] = (ushort)(sum >> log2);
        }
    }
}
