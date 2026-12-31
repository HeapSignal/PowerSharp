// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>The constrained directional enhancement filter (AV1 specification, section 7.15).</summary>
internal static class Av1Cdef
{
    private const int Border = 2;

    // Marks samples outside the frame. As a signed number it is less than every sample.
    private const ushort Outside = 0x8000;

    private static ReadOnlySpan<short> Division => [0, 840, 420, 280, 210, 168, 140, 120, 105];

    private static ReadOnlySpan<byte> Directions422 => [7, 0, 2, 4, 5, 6, 6, 6];

    private static ReadOnlySpan<byte> Directions440 => [1, 2, 2, 2, 3, 4, 6, 0];

    /// <summary>The row and the column of two steps in each of eight directions.</summary>
    private static ReadOnlySpan<sbyte> Steps =>
    [
        -1, 1, -2, 2,
        0, 1, -1, 2,
        0, 1, 0, 2,
        0, 1, 1, 2,
        1, 1, 2, 2,
        1, 0, 2, 1,
        1, 0, 2, 0,
        1, 0, 2, -1,
    ];

    internal static void Apply(Av1Frame frame, CancellationToken cancellationToken)
    {
        Av1FrameHeader header = frame.Header;
        if (!header.CdefEnabled)
        {
            return;
        }

        int planes = frame.Planes.Length;
        ushort[][] sources = new ushort[planes][];
        Span<int> strides = stackalloc int[3];
        for (int plane = 0; plane < planes; plane++)
        {
            sources[plane] = Pad(frame, plane, out strides[plane]);
        }

        int depth = frame.Sequence.BitDepth - 8;
        for (int row = 0; row < header.MiRows; row += 2)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int column = 0; column < header.MiColumns; column += 2)
            {
                int index = frame.CdefIndex[((row >> 4) * frame.CdefColumns) + (column >> 4)];
                int at = (row * header.MiColumns) + column;
                if (index < 0 || (frame.Skips[at] && frame.Skips[at + 1] && frame.Skips[at + header.MiColumns] && frame.Skips[at + header.MiColumns + 1]))
                {
                    continue;
                }

                ReadOnlySpan<int> strengths = header.CdefStrengths.AsSpan(index * 4, 4);
                if ((strengths[0] | strengths[1] | strengths[2] | strengths[3]) == 0)
                {
                    continue;
                }

                int start = (((row * 4) + Border) * strides[0]) + (column * 4) + Border;
                int direction = FindDirection(sources[0].AsSpan(start), strides[0], depth, out int variance);
                int strength = variance >> 6 != 0 ? Math.Min(BitOperations.Log2((uint)variance >> 6), 12) : 0;
                int primary = variance != 0 ? (((strengths[0] << depth) * (4 + strength)) + 8) >> 4 : 0;
                FilterBlock(frame, 0, sources[0], strides[0], row, column, primary, strengths[1] << depth, header.CdefDamping + depth, strengths[0] == 0 ? 0 : direction);
                for (int plane = 1; plane < planes; plane++)
                {
                    int angle = strengths[2] == 0 ? 0
                        : frame.Sequence.SubsamplingX == frame.Sequence.SubsamplingY ? direction
                        : frame.Sequence.SubsamplingX != 0 ? Directions422[direction] : Directions440[direction];
                    FilterBlock(frame, plane, sources[plane], strides[plane], row, column, strengths[2] << depth, strengths[3] << depth, header.CdefDamping + depth - 1, angle);
                }
            }
        }
    }

    // A copy of a plane with a border of samples that do not count.
    private static ushort[] Pad(Av1Frame frame, int plane, out int stride)
    {
        Av1Plane source = frame.Planes[plane];
        int width = (frame.Header.MiColumns * 4) >> frame.SubX(plane);
        int height = (frame.Header.MiRows * 4) >> frame.SubY(plane);

        // Eight samples are loaded at once, also for blocks of four.
        stride = width + (2 * Border) + 4;
        ushort[] copy = new ushort[stride * (height + (2 * Border))];
        copy.AsSpan().Fill(Outside);
        for (int y = 0; y < height; y++)
        {
            source.Samples.AsSpan(y * source.Stride, width).CopyTo(copy.AsSpan(((y + Border) * stride) + Border));
        }

        return copy;
    }

    private static int FindDirection(ReadOnlySpan<ushort> samples, int stride, int depth, out int variance)
    {
        Span<int> partial = stackalloc int[8 * 16];
        partial.Clear();
        for (int i = 0; i < 8; i++)
        {
            ReadOnlySpan<ushort> row = samples.Slice(i * stride, 8);
            for (int j = 0; j < 8; j++)
            {
                int x = (row[j] >> depth) - 128;
                partial[i + j] += x;
                partial[16 + i + (j / 2)] += x;
                partial[32 + i] += x;
                partial[48 + 3 + i - (j / 2)] += x;
                partial[64 + 7 + i - j] += x;
                partial[80 + 3 - (i / 2) + j] += x;
                partial[96 + j] += x;
                partial[112 + (i / 2) + j] += x;
            }
        }

        Span<int> cost = stackalloc int[8];
        cost.Clear();
        for (int i = 0; i < 8; i++)
        {
            cost[2] += partial[32 + i] * partial[32 + i];
            cost[6] += partial[96 + i] * partial[96 + i];
        }

        cost[2] *= Division[8];
        cost[6] *= Division[8];
        for (int i = 0; i < 7; i++)
        {
            cost[0] += ((partial[i] * partial[i]) + (partial[14 - i] * partial[14 - i])) * Division[i + 1];
            cost[4] += ((partial[64 + i] * partial[64 + i]) + (partial[64 + 14 - i] * partial[64 + 14 - i])) * Division[i + 1];
        }

        cost[0] += partial[7] * partial[7] * Division[8];
        cost[4] += partial[64 + 7] * partial[64 + 7] * Division[8];
        for (int i = 1; i < 8; i += 2)
        {
            ReadOnlySpan<int> sums = partial.Slice(i * 16, 16);
            for (int j = 3; j < 8; j++)
            {
                cost[i] += sums[j] * sums[j];
            }

            cost[i] *= Division[8];
            for (int j = 0; j < 3; j++)
            {
                cost[i] += ((sums[j] * sums[j]) + (sums[10 - j] * sums[10 - j])) * Division[(2 * j) + 2];
            }
        }

        int best = 0;
        int direction = 0;
        for (int i = 0; i < 8; i++)
        {
            if (cost[i] > best)
            {
                best = cost[i];
                direction = i;
            }
        }

        variance = (best - cost[(direction + 4) & 7]) >> 10;
        return direction;
    }

    private static void FilterBlock(Av1Frame frame, int plane, ushort[] source, int stride, int row, int column, int primary, int secondary, int damping, int direction)
    {
        if (primary == 0 && secondary == 0)
        {
            return;
        }

        int x = (column * 4) >> frame.SubX(plane);
        int y = (row * 4) >> frame.SubY(plane);
        int width = 8 >> frame.SubX(plane);
        int height = 8 >> frame.SubY(plane);
        Av1Plane target = frame.Planes[plane];
        ref short samples = ref Unsafe.As<ushort, short>(ref MemoryMarshal.GetArrayDataReference(source));
        bool odd = ((primary >> (frame.Sequence.BitDepth - 8)) & 1) != 0;
        int primaryDamping = primary == 0 ? 0 : Math.Max(0, damping - BitOperations.Log2((uint)primary));
        int secondaryDamping = secondary == 0 ? 0 : Math.Max(0, damping - BitOperations.Log2((uint)secondary));
        Span<int> offsets = stackalloc int[6];
        for (int k = 0; k < 2; k++)
        {
            offsets[k * 3] = Offset(direction, k, stride);
            offsets[(k * 3) + 1] = Offset((direction + 2) & 7, k, stride);
            offsets[(k * 3) + 2] = Offset((direction + 6) & 7, k, stride);
        }

        Span<ushort> result = stackalloc ushort[8];
        for (int i = 0; i < height; i++)
        {
            nuint at = (nuint)(((y + i + Border) * stride) + x + Border);
            var value = Vector128.LoadUnsafe(ref samples, at);
            Vector128<short> sum = Vector128<short>.Zero;
            Vector128<short> most = value;
            Vector128<short> least = value;
            for (int k = 0; k < 2; k++)
            {
                short tap = (short)(odd ? 3 : 4 - (2 * k));
                AddPair(ref samples, at, offsets[k * 3], value, primary, primaryDamping, tap, ref sum, ref least, ref most);
                AddPair(ref samples, at, offsets[(k * 3) + 1], value, secondary, secondaryDamping, (short)(2 - k), ref sum, ref least, ref most);
                AddPair(ref samples, at, offsets[(k * 3) + 2], value, secondary, secondaryDamping, (short)(2 - k), ref sum, ref least, ref most);
            }

            // The comparison gives -1 for negative sums.
            Vector128<short> filtered = value + ((sum + Vector128.Create((short)8) + Vector128.LessThan(sum, Vector128<short>.Zero)) >> 4);
            Vector128.Min(Vector128.Max(filtered, least), most).AsUInt16().CopyTo(result);
            result[..width].CopyTo(target.Samples.AsSpan(((y + i) * target.Stride) + x));
        }
    }

    private static int Offset(int direction, int step, int stride)
    {
        int at = (direction * 4) + (step * 2);
        return (Steps[at] * stride) + Steps[at + 1];
    }

    private static void AddPair(
        ref short samples,
        nuint at,
        int offset,
        Vector128<short> value,
        int strength,
        int damping,
        short tap,
        ref Vector128<short> sum,
        ref Vector128<short> least,
        ref Vector128<short> most)
    {
        var outside = Vector128.Create(unchecked((short)Outside));
        var limit = Vector128.Create((short)strength);
        for (int sign = 0; sign < 2; sign++)
        {
            var other = Vector128.LoadUnsafe(ref samples, (nuint)((nint)at + (sign == 0 ? offset : -offset)));
            var missing = Vector128.Equals(other, outside);
            other = Vector128.ConditionalSelect(missing, value, other);
            most = Vector128.Max(most, other);
            least = Vector128.Min(least, other);
            Vector128<short> difference = other - value;
            var size = Vector128.Abs(difference);
            var weight = Vector128.Min(size, Vector128.Max(limit - (size >> damping), Vector128<short>.Zero));
            Vector128<short> negative = difference >> 15;
            sum += ((weight ^ negative) - negative) * tap;
        }
    }
}
