// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging.Codecs.IsoBmff;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>
/// The deblocking filter (clause 8.7.2) for pictures of intra blocks only: every edge that the slice decoder marked has the strength 2.
/// All vertical edges of the picture come first, then the horizontal ones.
/// </summary>
internal sealed class HevcDeblockingFilter
{
    private readonly HevcFrame _frame;
    private readonly HevcSequenceParameters _sequence;
    private readonly byte[] _blocks;

    private HevcDeblockingFilter(HevcFrame frame)
    {
        _frame = frame;
        _sequence = frame.Sequence;
        _blocks = frame.Blocks;
    }

    /// <summary>Filters the picture in place.</summary>
    internal static void Apply(HevcFrame frame, CancellationToken cancellationToken)
    {
        var filter = new HevcDeblockingFilter(frame);
        filter.FilterLuma(vertical: true, cancellationToken);
        filter.FilterLuma(vertical: false, cancellationToken);
        for (int component = 1; component < frame.Planes.Length; component++)
        {
            filter.FilterChroma(component, vertical: true, cancellationToken);
            filter.FilterChroma(component, vertical: false, cancellationToken);
        }
    }

    private void FilterLuma(bool vertical, CancellationToken cancellationToken)
    {
        HeifPlane plane = _frame.Planes[0];
        ushort[] samples = plane.Samples;
        int stride = plane.Stride;
        int edge = vertical ? HevcFrame.LeftEdge : HevcFrame.TopEdge;
        int across = vertical ? 1 : stride;
        int along = vertical ? stride : 1;
        int stepX = vertical ? 2 : 1;
        int stepY = vertical ? 1 : 2;
        for (int y = vertical ? 0 : 2; y < _sequence.Height >> 2; y += stepY)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int x = vertical ? 2 : 0; x < _frame.BlockStride; x += stepX)
            {
                if ((_blocks[(y * _frame.BlockStride) + x] & edge) != 0)
                {
                    int lumaX = x << 2;
                    int lumaY = y << 2;
                    GetSides(lumaX, lumaY, vertical, out int quantizer, out bool before, out bool behind);
                    HevcSliceHeader slice = GetSlice(lumaX, lumaY);
                    int scale = 1 << (_sequence.LumaDepth - 8);
                    int beta = HevcTables.DeblockingBeta[Math.Clamp(quantizer + slice.BetaOffset, 0, 51)] * scale;
                    int clip = HevcTables.DeblockingClip[Math.Clamp(quantizer + 2 + slice.ClipOffset, 0, 53)] * scale;
                    FilterLumaEdge(samples, (lumaY * stride) + lumaX, across, along, beta, clip, before, behind);
                }
            }
        }
    }

    private void FilterChroma(int component, bool vertical, CancellationToken cancellationToken)
    {
        HeifPlane plane = _frame.Planes[component];
        ushort[] samples = plane.Samples;
        int stride = plane.Stride;
        int shiftX = _sequence.ChromaShiftX;
        int shiftY = _sequence.ChromaShiftY;
        int edge = vertical ? HevcFrame.LeftEdge : HevcFrame.TopEdge;
        int across = vertical ? 1 : stride;
        int along = vertical ? stride : 1;
        int offset = component == 1 ? _frame.Picture.CbOffset : _frame.Picture.CrOffset;
        int peak = (1 << _sequence.ChromaDepth) - 1;
        for (int y = vertical ? 0 : 8; y < plane.Height; y += vertical ? 4 : 8)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int x = vertical ? 8 : 0; x < plane.Width; x += vertical ? 8 : 4)
            {
                int lumaX = x << shiftX;
                int lumaY = y << shiftY;
                if ((_blocks[((lumaY >> 2) * _frame.BlockStride) + (lumaX >> 2)] & edge) == 0)
                {
                    continue;
                }

                GetSides(lumaX, lumaY, vertical, out int quantizer, out bool before, out bool behind);
                int parameter = HevcTables.GetChromaParameter(quantizer + offset, _sequence.ChromaFormat);
                int clip = HevcTables.DeblockingClip[Math.Clamp(parameter + 2 + GetSlice(lumaX, lumaY).ClipOffset, 0, 53)] << (_sequence.ChromaDepth - 8);
                int at = (y * stride) + x;
                for (int i = 0; i < 4 && clip != 0; i++, at += along)
                {
                    int p0 = samples[at - across];
                    int q0 = samples[at];
                    int delta = Math.Clamp((((q0 - p0) << 2) + samples[at - (2 * across)] - samples[at + across] + 4) >> 3, -clip, clip);
                    if (before)
                    {
                        samples[at - across] = (ushort)Math.Clamp(p0 + delta, 0, peak);
                    }

                    if (behind)
                    {
                        samples[at] = (ushort)Math.Clamp(q0 - delta, 0, peak);
                    }
                }
            }
        }
    }

    // The mean parameter of the coding units at an edge, and whether their samples may change.
    private void GetSides(int x, int y, bool vertical, out int quantizer, out bool before, out bool behind)
    {
        int shift = _sequence.Log2MinCodingBlock;
        int stride = _frame.CodingBlockStride;
        int q = ((y >> shift) * stride) + (x >> shift);
        int p = vertical ? ((y >> shift) * stride) + ((x - 1) >> shift) : (((y - 1) >> shift) * stride) + (x >> shift);
        quantizer = (_frame.Quantizers[q] + _frame.Quantizers[p] + 1) >> 1;
        before = (_frame.CodingBlocks[p] & HevcFrame.Unfiltered) == 0;
        behind = (_frame.CodingBlocks[q] & HevcFrame.Unfiltered) == 0;
    }

    private HevcSliceHeader GetSlice(int x, int y)
    {
        int shift = _sequence.Log2CodingTree;
        return _frame.Slices[Math.Max(_frame.SliceOf[((y >> shift) * _frame.Layout.Columns) + (x >> shift)], 0)];
    }

    // The clauses 8.7.2.5.3, 8.7.2.5.4, 8.7.2.5.6 and 8.7.2.5.7 for four rows or columns.
    private void FilterLumaEdge(ushort[] samples, int at, int across, int along, int beta, int clip, bool before, bool behind)
    {
        int end = at + (3 * along);
        int p0 = Bend(samples, at - across, -across);
        int p3 = Bend(samples, end - across, -across);
        int q0 = Bend(samples, at, across);
        int q3 = Bend(samples, end, across);
        if (p0 + q0 + p3 + q3 >= beta)
        {
            return;
        }

        if (IsFlat(samples, at, across, 2 * (p0 + q0), beta, clip) && IsFlat(samples, end, across, 2 * (p3 + q3), beta, clip))
        {
            for (int i = 0; i < 4; i++, at += along)
            {
                FilterStrong(samples, at, across, 2 * clip, before, behind);
            }

            return;
        }

        int limit = (beta + (beta >> 1)) >> 3;
        bool moreBefore = p0 + p3 < limit;
        bool moreBehind = q0 + q3 < limit;
        int peak = (1 << _sequence.LumaDepth) - 1;
        for (int i = 0; i < 4; i++, at += along)
        {
            FilterWeak(samples, at, across, clip, peak, before, behind, moreBefore, moreBehind);
        }
    }

    // How much three samples in a line differ from a slope.
    private static int Bend(ushort[] samples, int at, int step)
    {
        return Math.Abs(samples[at + (2 * step)] - (2 * samples[at + step]) + samples[at]);
    }

    private static bool IsFlat(ushort[] samples, int at, int across, int bend, int beta, int clip)
    {
        int p0 = samples[at - across];
        int q0 = samples[at];
        return bend < beta >> 2
            && Math.Abs(samples[at - (4 * across)] - p0) + Math.Abs(q0 - samples[at + (3 * across)]) < beta >> 3
            && Math.Abs(p0 - q0) < ((5 * clip) + 1) >> 1;
    }

    private static void FilterStrong(ushort[] samples, int at, int across, int limit, bool before, bool behind)
    {
        int p3 = samples[at - (4 * across)];
        int p2 = samples[at - (3 * across)];
        int p1 = samples[at - (2 * across)];
        int p0 = samples[at - across];
        int q0 = samples[at];
        int q1 = samples[at + across];
        int q2 = samples[at + (2 * across)];
        int q3 = samples[at + (3 * across)];
        if (before)
        {
            samples[at - across] = Near((p2 + (2 * p1) + (2 * p0) + (2 * q0) + q1 + 4) >> 3, p0, limit);
            samples[at - (2 * across)] = Near((p2 + p1 + p0 + q0 + 2) >> 2, p1, limit);
            samples[at - (3 * across)] = Near(((2 * p3) + (3 * p2) + p1 + p0 + q0 + 4) >> 3, p2, limit);
        }

        if (behind)
        {
            samples[at] = Near((p1 + (2 * p0) + (2 * q0) + (2 * q1) + q2 + 4) >> 3, q0, limit);
            samples[at + across] = Near((p0 + q0 + q1 + q2 + 2) >> 2, q1, limit);
            samples[at + (2 * across)] = Near((p0 + q0 + q1 + (3 * q2) + (2 * q3) + 4) >> 3, q2, limit);
        }
    }

    // A mean of samples is a sample, so nothing has to be cut off at the ends of the range.
    private static ushort Near(int value, int old, int limit)
    {
        return (ushort)Math.Clamp(value, old - limit, old + limit);
    }

    private static void FilterWeak(ushort[] samples, int at, int across, int clip, int peak, bool before, bool behind, bool moreBefore, bool moreBehind)
    {
        int p2 = samples[at - (3 * across)];
        int p1 = samples[at - (2 * across)];
        int p0 = samples[at - across];
        int q0 = samples[at];
        int q1 = samples[at + across];
        int q2 = samples[at + (2 * across)];
        int delta = ((9 * (q0 - p0)) - (3 * (q1 - p1)) + 8) >> 4;
        if (Math.Abs(delta) >= clip * 10)
        {
            return;
        }

        delta = Math.Clamp(delta, -clip, clip);
        int half = clip >> 1;
        if (before)
        {
            samples[at - across] = (ushort)Math.Clamp(p0 + delta, 0, peak);
            if (moreBefore)
            {
                int change = Math.Clamp((((p2 + p0 + 1) >> 1) - p1 + delta) >> 1, -half, half);
                samples[at - (2 * across)] = (ushort)Math.Clamp(p1 + change, 0, peak);
            }
        }

        if (behind)
        {
            samples[at] = (ushort)Math.Clamp(q0 - delta, 0, peak);
            if (moreBehind)
            {
                int change = Math.Clamp((((q2 + q0 + 1) >> 1) - q1 - delta) >> 1, -half, half);
                samples[at + across] = (ushort)Math.Clamp(q1 + change, 0, peak);
            }
        }
    }
}
