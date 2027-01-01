// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>
/// Filters the scanlines that the PNG encoder writes (W3C PNG Third Edition, section 9 for the filters and section 12.8 for the choice;
/// FR-IMG-232): the five filter types, and the adaptive heuristic that takes, for every scanline, the filter whose output has the smallest
/// sum of absolute values when its bytes are read as signed numbers. The fixed strategies force one filter type.
/// </summary>
/// <remarks>
/// When two filters have the same sum the lower filter type wins, so the choice is deterministic. The filters work on the bytes of the
/// scanline, with <c>unit</c> the number of bytes per pixel (at least 1), exactly as the decoder reverses them (<see cref="PngUnfilter"/>).
/// </remarks>
internal static class PngFilterSelector
{
    /// <summary>The number of filter types.</summary>
    internal const int FilterCount = 5;

    /// <summary>Filters one scanline and writes the filter type byte followed by the filtered bytes.</summary>
    /// <param name="strategy">The strategy; <see cref="PngFilterStrategy.Adaptive"/> compares the five filters.</param>
    /// <param name="unit">The bytes per pixel: the distance to the corresponding byte of the previous pixel; at least 1.</param>
    /// <param name="raw">The packed bytes of the scanline.</param>
    /// <param name="previous">The packed bytes of the scanline above, or zeros for the first scanline; as long as <paramref name="raw"/>.</param>
    /// <param name="line">Receives the filter type and the filtered bytes; <c>raw.Length + 1</c> bytes.</param>
    /// <returns>The filter type that was used.</returns>
    internal static byte Apply(PngFilterStrategy strategy, int unit, ReadOnlySpan<byte> raw, ReadOnlySpan<byte> previous, Span<byte> line)
    {
        byte best;
        if (strategy == PngFilterStrategy.Adaptive)
        {
            Span<long> sums = stackalloc long[FilterCount];
            AbsoluteSums(unit, raw, previous, sums);
            best = 0;
            for (byte type = 1; type < FilterCount; type++)
            {
                if (sums[type] < sums[best])
                {
                    best = type;
                }
            }
        }
        else
        {
            best = FixedType(strategy);
        }

        line[0] = best;
        Filter(best, unit, raw, previous, line[1..]);
        return best;
    }

    /// <summary>Gets the filter type that a fixed strategy forces.</summary>
    /// <param name="strategy">A strategy other than <see cref="PngFilterStrategy.Adaptive"/>.</param>
    /// <returns>The filter type 0 to 4.</returns>
    internal static byte FixedType(PngFilterStrategy strategy)
    {
        return strategy switch
        {
            PngFilterStrategy.Sub => 1,
            PngFilterStrategy.Up => 2,
            PngFilterStrategy.Average => 3,
            PngFilterStrategy.Paeth => 4,
            _ => 0,
        };
    }

    /// <summary>Applies one filter to a scanline (PNG section 9.2): each byte minus the prediction from the bytes before and above it.</summary>
    /// <param name="type">The filter type 0 to 4.</param>
    /// <param name="unit">The bytes per pixel; at least 1.</param>
    /// <param name="raw">The packed bytes of the scanline.</param>
    /// <param name="previous">The scanline above, or zeros.</param>
    /// <param name="output">Receives <c>raw.Length</c> filtered bytes.</param>
    internal static void Filter(byte type, int unit, ReadOnlySpan<byte> raw, ReadOnlySpan<byte> previous, Span<byte> output)
    {
        int length = raw.Length;
        previous = type is 2 or 3 or 4 ? previous[..length] : previous;
        output = output[..length];
        if (type == 0)
        {
            raw.CopyTo(output);
            return;
        }

        // The first pixel has no left neighbour. From the second on every predictor reads bytes that are known, so the bytes of a vector do not depend on each other.
        int head = Math.Min(unit, length);
        for (int index = 0; index < head; index++)
        {
            output[index] = (byte)(raw[index] - (type switch { 1 => 0, 3 => previous[index] >> 1, _ => previous[index] }));
        }

        int position = head;
        if (Vector.IsHardwareAccelerated)
        {
            for (; position <= length - Vector<byte>.Count; position += Vector<byte>.Count)
            {
                var value = new Vector<byte>(raw[position..]);
                Vector<byte> predicted = type switch
                {
                    1 => new Vector<byte>(raw[(position - unit)..]),
                    2 => new Vector<byte>(previous[position..]),
                    3 => Mean(new Vector<byte>(raw[(position - unit)..]), new Vector<byte>(previous[position..])),
                    _ => Paeth(new Vector<byte>(raw[(position - unit)..]), new Vector<byte>(previous[position..]), new Vector<byte>(previous[(position - unit)..])),
                };
                (value - predicted).CopyTo(output[position..]);
            }
        }

        for (; position < length; position++)
        {
            int left = raw[position - unit];
            output[position] = (byte)(raw[position] - (type switch
            {
                1 => left,
                2 => previous[position],
                3 => (left + previous[position]) >> 1,
                _ => Paeth(left, previous[position], previous[position - unit]),
            }));
        }
    }

    /// <summary>Computes, in one pass over a scanline, what <see cref="AbsoluteSum"/> gives for the output of each of the five filters.</summary>
    /// <param name="unit">The bytes per pixel; at least 1.</param>
    /// <param name="raw">The packed bytes of the scanline.</param>
    /// <param name="previous">The scanline above, or zeros; as long as <paramref name="raw"/>.</param>
    /// <param name="sums">Receives the sums by filter type.</param>
    internal static void AbsoluteSums(int unit, ReadOnlySpan<byte> raw, ReadOnlySpan<byte> previous, Span<long> sums)
    {
        int length = raw.Length;
        previous = previous[..length];
        sums = sums[..FilterCount];
        sums.Clear();
        int position = 0;
        for (; position < Math.Min(unit, length); position++)
        {
            AddScalar(raw[position], 0, previous[position], 0, sums);
        }

        // Every read starts at the position or one pixel before it, which is not before the start, and ends before the end of both lines.
        ref byte current = ref MemoryMarshal.GetReference(raw);
        ref byte above = ref MemoryMarshal.GetReference(previous);
        while (Vector.IsHardwareAccelerated && length - position >= Vector<byte>.Count)
        {
            // A lane of 16 bits holds the sum of 128 vectors of two values of at most 128 each.
            Vector<ushort> none = Vector<ushort>.Zero;
            Vector<ushort> sub = Vector<ushort>.Zero;
            Vector<ushort> up = Vector<ushort>.Zero;
            Vector<ushort> average = Vector<ushort>.Zero;
            Vector<ushort> paeth = Vector<ushort>.Zero;
            for (int count = 0; count < 128 && length - position >= Vector<byte>.Count; count++, position += Vector<byte>.Count)
            {
                var value = Vector.LoadUnsafe(ref current, (nuint)position);
                var a = Vector.LoadUnsafe(ref current, (nuint)(position - unit));
                var b = Vector.LoadUnsafe(ref above, (nuint)position);
                var c = Vector.LoadUnsafe(ref above, (nuint)(position - unit));
                none = AddMagnitudes(none, value);
                sub = AddMagnitudes(sub, value - a);
                up = AddMagnitudes(up, value - b);
                average = AddMagnitudes(average, value - Mean(a, b));
                paeth = AddMagnitudes(paeth, value - Paeth(a, b, c));
            }

            sums[0] += Total(none);
            sums[1] += Total(sub);
            sums[2] += Total(up);
            sums[3] += Total(average);
            sums[4] += Total(paeth);
        }

        for (; position < length; position++)
        {
            AddScalar(raw[position], raw[position - unit], previous[position], previous[position - unit], sums);
        }
    }

    /// <summary>Sums the absolute values of the bytes read as signed numbers (PNG section 12.8): the lower the sum, the nearer the bytes are to zero.</summary>
    /// <param name="bytes">The filtered bytes.</param>
    /// <returns>The sum.</returns>
    internal static long AbsoluteSum(ReadOnlySpan<byte> bytes)
    {
        long sum = 0;
        int position = 0;
        while (Vector.IsHardwareAccelerated && bytes.Length - position >= Vector<byte>.Count)
        {
            // A lane of 16 bits holds the sum of 128 vectors of two values of at most 128 each.
            Vector<ushort> partial = Vector<ushort>.Zero;
            for (int count = 0; count < 128 && bytes.Length - position >= Vector<byte>.Count; count++, position += Vector<byte>.Count)
            {
                var value = new Vector<byte>(bytes[position..]);
                Vector.Widen(Vector.Min(value, Vector<byte>.Zero - value), out Vector<ushort> low, out Vector<ushort> high);
                partial += low + high;
            }

            Vector.Widen(partial, out Vector<uint> first, out Vector<uint> second);
            sum += Vector.Sum(first + second);
        }

        foreach (byte value in bytes[position..])
        {
            int signed = (sbyte)value;
            sum += signed < 0 ? -signed : signed;
        }

        return sum;
    }

    private static void AddScalar(int value, int left, int above, int upperLeft, Span<long> sums)
    {
        sums[0] += Math.Abs((int)(sbyte)value);
        sums[1] += Math.Abs((int)(sbyte)(value - left));
        sums[2] += Math.Abs((int)(sbyte)(value - above));
        sums[3] += Math.Abs((int)(sbyte)(value - ((left + above) >> 1)));
        sums[4] += Math.Abs((int)(sbyte)(value - Paeth(left, above, upperLeft)));
    }

    // Adds the magnitudes of the signed bytes in pairs; that of -128 is the unsigned byte 128.
    private static Vector<ushort> AddMagnitudes(Vector<ushort> sums, Vector<byte> value)
    {
        Vector<byte> magnitude = Vector.Abs(value.As<byte, sbyte>()).As<sbyte, byte>();
        if (AdvSimd.IsSupported && Vector<byte>.Count == Vector128<byte>.Count)
        {
            return AdvSimd.AddPairwiseWideningAndAdd(sums.AsVector128(), magnitude.AsVector128()).AsVector();
        }

        Vector<ushort> pairs = magnitude.As<byte, ushort>();
        return sums + (pairs & new Vector<ushort>(0xFF)) + Vector.ShiftRightLogical(pairs, 8);
    }

    private static long Total(Vector<ushort> sums)
    {
        Vector.Widen(sums, out Vector<uint> first, out Vector<uint> second);
        return Vector.Sum(first + second);
    }

    // The mean of two bytes, rounded down, without a carry into the next byte.
    private static Vector<byte> Mean(Vector<byte> left, Vector<byte> above)
    {
        return (left & above) + (Vector.ShiftRightLogical(left ^ above, 1) & new Vector<byte>(0x7F));
    }

    // The Paeth predictor in bytes. The distances of the estimate a + b - c are |b - c| from a, |a - c| from b, and from c the difference of the two when b and a lie on
    // different sides of c. On the same side the distance from c is their sum, which is never the smallest, so that any value that is not smaller stands for it.
    private static Vector<byte> Paeth(Vector<byte> left, Vector<byte> above, Vector<byte> upperLeft)
    {
        var higherAbove = Vector.Max(above, upperLeft);
        var higherLeft = Vector.Max(left, upperLeft);
        Vector<byte> distanceLeft = higherAbove - Vector.Min(above, upperLeft);
        Vector<byte> distanceAbove = higherLeft - Vector.Min(left, upperLeft);
        var sameSide = Vector.Equals(Vector.Equals(higherAbove, above), Vector.Equals(higherLeft, left));
        var nearer = Vector.Min(distanceLeft, distanceAbove);
        Vector<byte> distanceUpperLeft = sameSide | (Vector.Max(distanceLeft, distanceAbove) - nearer);
        var takeLeft = Vector.Equals(Vector.Min(nearer, distanceUpperLeft), distanceLeft);
        var takeAbove = Vector.Equals(Vector.Min(distanceAbove, distanceUpperLeft), distanceAbove);
        return Vector.ConditionalSelect(takeLeft, left, Vector.ConditionalSelect(takeAbove, above, upperLeft));
    }
    // The Paeth predictor (PNG section 9.4): the neighbour nearest to a + b - c, ties in the order left, above, upper left.
    private static int Paeth(int left, int above, int upperLeft)
    {
        int estimate = left + above - upperLeft;
        int distanceLeft = Math.Abs(estimate - left);
        int distanceAbove = Math.Abs(estimate - above);
        int distanceUpperLeft = Math.Abs(estimate - upperLeft);
        if (distanceLeft <= distanceAbove && distanceLeft <= distanceUpperLeft)
        {
            return left;
        }

        return distanceAbove <= distanceUpperLeft ? above : upperLeft;
    }
}
