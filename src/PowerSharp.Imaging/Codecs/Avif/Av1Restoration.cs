// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>Super resolution and loop restoration (AV1 specification, sections 7.16 and 7.17).</summary>
internal static class Av1Restoration
{
    private const int Border = 3;
    private const int StripeHeight = 64;
    private const int StripeOffset = 8;

    /// <summary>Widens a plane by super resolution.</summary>
    internal static Av1Plane Upscale(Av1Frame frame, Av1Plane source, int plane)
    {
        const int ScaleBits = 14;
        const int Mask = (1 << ScaleBits) - 1;
        const int ExtraBits = 8;
        int subX = frame.SubX(plane);
        int width = (frame.Header.UpscaledWidth + subX) >> subX;
        int step = ((source.Width << ScaleBits) + (width / 2)) / width;
        int error = (width * step) - (source.Width << ScaleBits);
        int start = ((-((width - source.Width) << (ScaleBits - 1)) + (width / 2)) / width) + (1 << (ExtraBits - 1)) - (error / 2);
        start &= Mask;

        // The filter also reads what was decoded behind the last column, up to the end of the last unit of 8 luma samples.
        int last = ((frame.Header.MiColumns * 4) >> subX) - 1;
        int peak = (1 << frame.Sequence.BitDepth) - 1;
        var target = new Av1Plane(new ushort[width * source.Height], width, width, source.Height);
        for (int y = 0; y < source.Height; y++)
        {
            ReadOnlySpan<ushort> from = source.Samples.AsSpan(y * source.Stride, last + 1);
            Span<ushort> to = target.GetRow(y);
            for (int x = 0; x < to.Length; x++)
            {
                int position = start + (x * step) - (1 << ScaleBits);
                int first = (position >> ScaleBits) - 3;
                ReadOnlySpan<short> filter = Av1Tables.UpscaleFilter.Slice(((position & Mask) >> ExtraBits) * 8, 8);
                int sum = 64;
                for (int k = 0; k < 8; k++)
                {
                    sum += from[Math.Clamp(first + k, 0, last)] * filter[k];
                }

                to[x] = (ushort)Math.Clamp(sum >> 7, 0, peak);
            }
        }

        return target;
    }

    /// <summary>Restores a plane.</summary>
    /// <param name="frame">The frame, whose plane is changed.</param>
    /// <param name="plane">The plane.</param>
    /// <param name="deblocked">The plane as it was before CDEF.</param>
    /// <param name="cancellationToken">Checked at each stripe.</param>
    internal static void Apply(Av1Frame frame, int plane, Av1Plane deblocked, CancellationToken cancellationToken)
    {
        if (frame.Restoration[plane] is not { } units)
        {
            return;
        }

        int subY = frame.SubY(plane);
        Av1Plane target = frame.Planes[plane];
        Av1Plane source = target.CopyTo(target.Width);
        int width = target.Width;
        int stride = width + (2 * Border);
        int[] window = new int[stride * (StripeHeight + (2 * Border))];
        var worker = new Worker(frame.Sequence.BitDepth, stride);
        for (int stripe = 0; ; stripe++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int start = ((stripe * StripeHeight) - StripeOffset) >> subY;
            int end = start + (StripeHeight >> subY);
            int top = Math.Max(start, 0);
            int bottom = Math.Min(end, target.Height);
            if (top >= target.Height)
            {
                return;
            }

            int unitRow = Math.Min(units.Rows - 1, ((stripe * StripeHeight) >> subY) / units.Size);
            for (int y = top - Border; y < bottom + Border; y++)
            {
                int line = Math.Clamp(y, 0, target.Height - 1);
                Av1Plane from = source;
                if (line < start)
                {
                    from = deblocked;
                    line = Math.Max(start - 2, line);
                }
                else if (line >= end)
                {
                    from = deblocked;
                    line = Math.Min(end + 1, line);
                }

                Span<int> row = window.AsSpan((y - top + Border) * stride, stride);
                ReadOnlySpan<ushort> samples = from.GetRow(line);
                for (int x = 0; x < width; x++)
                {
                    row[x + Border] = samples[x];
                }

                row[..Border].Fill(samples[0]);
                row[(width + Border)..].Fill(samples[^1]);
            }

            for (int column = 0; column < units.Columns; column++)
            {
                int unit = (unitRow * units.Columns) + column;
                int left = column * units.Size;
                int right = column == units.Columns - 1 ? width : left + units.Size;
                ReadOnlySpan<sbyte> coefficients = units.Coefficients.AsSpan(unit * 6, 6);
                Span<ushort> output = target.Samples.AsSpan((top * target.Stride) + left);
                switch (units.Types[unit])
                {
                    case Av1FrameHeader.RestoreWiener:
                        worker.FilterWiener(window, left, right - left, bottom - top, coefficients, output, target.Stride);
                        break;
                    case Av1FrameHeader.RestoreSelfGuided:
                        worker.FilterSelfGuided(window, left, right - left, bottom - top, units.Sets[unit], coefficients, output, target.Stride);
                        break;
                    default:
                        break;
                }
            }
        }
    }

    private sealed class Worker(int bitDepth, int stride)
    {
        private readonly int[] _intermediate = new int[stride * (StripeHeight + (2 * Border))];
        private readonly int[] _a = new int[stride * (StripeHeight + 2)];
        private readonly int[] _b = new int[stride * (StripeHeight + 2)];
        private readonly int[][] _filtered = [new int[stride * StripeHeight], new int[stride * StripeHeight]];

        internal void FilterWiener(int[] window, int left, int width, int height, ReadOnlySpan<sbyte> coefficients, Span<ushort> output, int outputStride)
        {
            int firstShift = bitDepth == 12 ? 5 : 3;
            int secondShift = bitDepth == 12 ? 9 : 11;
            int offset = 1 << (bitDepth + 7 - firstShift - 1);
            int most = (1 << (bitDepth + 8 - firstShift)) - 1 - offset;
            int peak = (1 << bitDepth) - 1;
            int c0 = coefficients[3];
            int c1 = coefficients[4];
            int c2 = coefficients[5];
            int c3 = 128 - (2 * (c0 + c1 + c2));
            int round = 1 << (firstShift - 1);
            for (int y = 0; y < height + 6; y++)
            {
                ReadOnlySpan<int> source = window.AsSpan((y * stride) + left, width + 6);
                Span<int> target = _intermediate.AsSpan(y * stride, width);
                for (int x = 0; x < target.Length; x++)
                {
                    int sum = (c0 * (source[x] + source[x + 6])) + (c1 * (source[x + 1] + source[x + 5])) + (c2 * (source[x + 2] + source[x + 4])) + (c3 * source[x + 3]);
                    target[x] = Math.Clamp((sum + round) >> firstShift, -offset, most);
                }
            }

            c0 = coefficients[0];
            c1 = coefficients[1];
            c2 = coefficients[2];
            c3 = 128 - (2 * (c0 + c1 + c2));
            round = 1 << (secondShift - 1);
            for (int y = 0; y < height; y++)
            {
                Span<ushort> target = output.Slice(y * outputStride, width);
                ReadOnlySpan<int> source = _intermediate.AsSpan(y * stride, (6 * stride) + width);
                for (int x = 0; x < target.Length; x++)
                {
                    int sum = (c0 * (source[x] + source[x + (6 * stride)])) + (c1 * (source[x + stride] + source[x + (5 * stride)]))
                        + (c2 * (source[x + (2 * stride)] + source[x + (4 * stride)])) + (c3 * source[x + (3 * stride)]);
                    target[x] = (ushort)Math.Clamp((sum + round) >> secondShift, 0, peak);
                }
            }
        }

        internal void FilterSelfGuided(int[] window, int left, int width, int height, int set, ReadOnlySpan<sbyte> weights, Span<ushort> output, int outputStride)
        {
            int firstRadius = Av1Tables.SgrParams[set * 4];
            int secondRadius = Av1Tables.SgrParams[(set * 4) + 2];
            if (firstRadius != 0)
            {
                FilterBox(window, left, width, height, firstRadius, Av1Tables.SgrParams[(set * 4) + 1], false, _filtered[0]);
            }

            if (secondRadius != 0)
            {
                FilterBox(window, left, width, height, secondRadius, Av1Tables.SgrParams[(set * 4) + 3], true, _filtered[1]);
            }

            int w0 = weights[0];
            int w1 = weights[1];
            int w2 = 128 - w0 - w1;
            int peak = (1 << bitDepth) - 1;
            for (int y = 0; y < height; y++)
            {
                Span<ushort> target = output.Slice(y * outputStride, width);
                ReadOnlySpan<int> source = window.AsSpan(((y + Border) * stride) + left + Border, width);
                ReadOnlySpan<int> first = _filtered[0].AsSpan(y * stride, width);
                ReadOnlySpan<int> second = _filtered[1].AsSpan(y * stride, width);
                for (int x = 0; x < target.Length; x++)
                {
                    int u = source[x] << 4;
                    int v = (w1 * u) + (w0 * (firstRadius != 0 ? first[x] : u)) + (w2 * (secondRadius != 0 ? second[x] : u));
                    target[x] = (ushort)Math.Clamp((v + (1 << 10)) >> 11, 0, peak);
                }
            }
        }

        // Section 7.17.3. The first pass uses only every second row of the box sums.
        private void FilterBox(int[] window, int left, int width, int height, int radius, int eps, bool everyRow, int[] output)
        {
            int side = (2 * radius) + 1;
            int n = side * side;
            uint scale = (uint)(((1 << 20) + (n * n * eps / 2)) / (n * n * eps));
            uint inverse = (uint)(((1 << 12) + (n / 2)) / n);
            int depth = bitDepth - 8;
            for (int i = -1; i <= height; i++)
            {
                if (!everyRow && (i & 1) == 0)
                {
                    continue;
                }

                Span<int> rowA = _a.AsSpan((i + 1) * stride, width + 2);
                Span<int> rowB = _b.AsSpan((i + 1) * stride, width + 2);
                for (int j = -1; j <= width; j++)
                {
                    uint a = 0;
                    uint b = 0;
                    for (int y = -radius; y <= radius; y++)
                    {
                        foreach (int sample in window.AsSpan(((i + y + Border) * stride) + left + j + Border - radius, side))
                        {
                            a += (uint)(sample * sample);
                            b += (uint)sample;
                        }
                    }

                    if (depth > 0)
                    {
                        a = (a + (1u << ((2 * depth) - 1))) >> (2 * depth);
                    }

                    uint d = depth > 0 ? (b + (1u << (depth - 1))) >> depth : b;
                    uint p = (uint)Math.Max(0, (int)((a * (uint)n) - (d * d)));
                    uint z = (uint)((((ulong)p * scale) + (1 << 19)) >> 20);
                    uint a2 = z >= 255 ? 256 : z == 0 ? 1 : ((z << 8) + (z / 2)) / (z + 1);
                    rowA[j + 1] = (int)a2;
                    rowB[j + 1] = (int)((((256 - a2) * b * inverse) + (1 << 11)) >> 12);
                }
            }

            for (int i = 0; i < height; i++)
            {
                ReadOnlySpan<int> source = window.AsSpan(((i + Border) * stride) + left + Border, width);
                Span<int> target = output.AsSpan(i * stride, width);
                ReadOnlySpan<int> a = _a.AsSpan(i * stride, (2 * stride) + width + 2);
                ReadOnlySpan<int> b = _b.AsSpan(i * stride, (2 * stride) + width + 2);
                if (everyRow)
                {
                    for (int j = 0; j < target.Length; j++)
                    {
                        int v = (Weigh(a, j) * source[j]) + Weigh(b, j);
                        target[j] = (v + (1 << 8)) >> 9;
                    }
                }
                else if ((i & 1) != 0)
                {
                    a = a[stride..];
                    b = b[stride..];
                    for (int j = 0; j < target.Length; j++)
                    {
                        int v = (WeighRow(a, j) * source[j]) + WeighRow(b, j);
                        target[j] = (v + (1 << 7)) >> 8;
                    }
                }
                else
                {
                    ReadOnlySpan<int> a2 = a[(2 * stride)..];
                    ReadOnlySpan<int> b2 = b[(2 * stride)..];
                    for (int j = 0; j < target.Length; j++)
                    {
                        int v = ((WeighRow(a, j) + WeighRow(a2, j)) * source[j]) + WeighRow(b, j) + WeighRow(b2, j);
                        target[j] = (v + (1 << 8)) >> 9;
                    }
                }
            }
        }

        private static int WeighRow(ReadOnlySpan<int> row, int at)
        {
            return (5 * (row[at] + row[at + 2])) + (6 * row[at + 1]);
        }

        private int Weigh(ReadOnlySpan<int> rows, int at)
        {
            int corners = rows[at] + rows[at + 2] + rows[at + (2 * stride)] + rows[at + (2 * stride) + 2];
            int sides = rows[at + 1] + rows[at + stride] + rows[at + stride + 1] + rows[at + stride + 2] + rows[at + (2 * stride) + 1];
            return (3 * corners) + (4 * sides);
        }
    }
}
