// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// The 128-bit kernels of the JPEG encoder for Arm64 and x86 (FR-IMG-270, FR-IMG-273, NFR-IMG-003, NFR-IMG-010): the colour conversion and the
/// chroma average of <see cref="JpegBlockSource"/>, the transform and the quantization of <see cref="ForwardDct"/>, and the map of the
/// coefficients that are not zero. They use integer arithmetic only and give the values of the scalar forms, bit for bit.
/// </summary>
/// <remarks>
/// <para>
/// <b>Transform.</b> The samples and the results of both passes fit 16 bits (a pass multiplies the largest magnitude by at most 8, and the first one starts
/// from 128 and keeps 2 more bits), and every product is summed in 32 bits. The factorization of the scalar form is multiplied out: each odd output
/// is the sum of the four differences times one constant each, which is the same integer before the rounding.
/// </para>
/// <para>
/// <b>Quantization.</b> The division by <c>d = 8 × Q</c> is a multiplication by <c>⌈2^(15 + s) ÷ d⌉</c> and two shifts to the right, <c>s = ⌊log2 d⌋</c>
/// (for a power of two one less, so that the factor fits 15 bits). It is exact for dividends up to 16,383; here they are at most 8,192 and the half of <c>d</c>.
/// </para>
/// </remarks>
internal static class JpegEncodeSimd
{
    /// <summary>The values of a prepared quantization table (<see cref="PrepareQuantization"/>).</summary>
    internal const int PreparedLength = 3 * ForwardDct.BlockLength;

    private const int Half = 1 << 15;
    private const int ChromaOffset = (128 << 16) + Half - 1;

    /// <summary>Gets a value indicating whether this machine has the instructions of the kernels.</summary>
    internal static bool IsSupported => BitConverter.IsLittleEndian && (AdvSimd.Arm64.IsSupported || Ssse3.IsSupported);

    /// <summary>Converts pixels to YCbCr, sixteen at a time.</summary>
    /// <param name="pixels">The pixels, red, green and blue, and a fourth byte that is ignored when <paramref name="pixelBytes"/> is 4.</param>
    /// <param name="pixelBytes">The bytes of a pixel, 3 or 4.</param>
    /// <param name="swapped">Whether blue comes first.</param>
    /// <param name="width">The number of pixels.</param>
    /// <param name="luma">Receives the luminance.</param>
    /// <param name="cb">Receives the blue difference.</param>
    /// <param name="cr">Receives the red difference.</param>
    /// <returns>The number of pixels converted, a multiple of 16.</returns>
    internal static int ConvertRow(ReadOnlySpan<byte> pixels, int pixelBytes, bool swapped, int width, Span<byte> luma, Span<byte> cb, Span<byte> cr)
    {
        pixels = pixels[..(width * pixelBytes)];
        ref byte source = ref MemoryMarshal.GetReference(pixels);
        ref byte y = ref MemoryMarshal.GetReference(luma[..width]);
        ref byte u = ref MemoryMarshal.GetReference(cb[..width]);
        ref byte v = ref MemoryMarshal.GetReference(cr[..width]);
        int x = 0;
        for (; x <= width - 16; x += 16)
        {
            Vector128<byte> red;
            Vector128<byte> green;
            Vector128<byte> blue;
            if (pixelBytes == 3)
            {
                Split3(ref Unsafe.Add(ref source, x * 3), out red, out green, out blue);
            }
            else
            {
                Split4(ref Unsafe.Add(ref source, x * 4), out red, out green, out blue);
            }

            if (swapped)
            {
                (red, blue) = (blue, red);
            }

            Convert(Vector128.WidenLower(red), Vector128.WidenLower(green), Vector128.WidenLower(blue), out Vector128<ushort> y0, out Vector128<ushort> u0, out Vector128<ushort> v0);
            Convert(Vector128.WidenUpper(red), Vector128.WidenUpper(green), Vector128.WidenUpper(blue), out Vector128<ushort> y1, out Vector128<ushort> u1, out Vector128<ushort> v1);
            NarrowBytes(y0, y1).StoreUnsafe(ref y, (nuint)x);
            NarrowBytes(u0, u1).StoreUnsafe(ref u, (nuint)x);
            NarrowBytes(v0, v1).StoreUnsafe(ref v, (nuint)x);
        }

        return x;
    }

    /// <summary>Averages pairs of samples of one row, or boxes of two by two samples of two rows, rounding half up.</summary>
    /// <param name="upper">The first row, two samples for each of the result.</param>
    /// <param name="lower">The second row, or nothing for pairs.</param>
    /// <param name="target">Receives the averages.</param>
    /// <returns>The number of averages written, a multiple of 16.</returns>
    internal static int Average(ReadOnlySpan<byte> upper, ReadOnlySpan<byte> lower, Span<byte> target)
    {
        bool box = !lower.IsEmpty;
        upper = upper[..(target.Length * 2)];
        ref byte first = ref MemoryMarshal.GetReference(upper);
        ref byte second = ref box ? ref MemoryMarshal.GetReference(lower[..upper.Length]) : ref first;
        ref byte output = ref MemoryMarshal.GetReference(target);
        int x = 0;
        for (; x <= target.Length - 16; x += 16)
        {
            Vector128<ushort> low = PairSums(Vector128.LoadUnsafe(ref first, (nuint)(2 * x)));
            Vector128<ushort> high = PairSums(Vector128.LoadUnsafe(ref first, (nuint)(2 * x) + 16));
            if (box)
            {
                low = (low + PairSums(Vector128.LoadUnsafe(ref second, (nuint)(2 * x))) + Vector128.Create((ushort)2)) >>> 2;
                high = (high + PairSums(Vector128.LoadUnsafe(ref second, (nuint)(2 * x) + 16)) + Vector128.Create((ushort)2)) >>> 2;
            }
            else
            {
                low = (low + Vector128<ushort>.One) >>> 1;
                high = (high + Vector128<ushort>.One) >>> 1;
            }

            NarrowBytes(low, high).StoreUnsafe(ref output, (nuint)x);
        }

        return x;
    }

    /// <summary>Prepares a quantization table for <see cref="TransformAndQuantize"/>.</summary>
    /// <param name="quantization">The 64 quantizer values in zigzag order, 1 to 255.</param>
    /// <returns>For the 64 coefficients in natural order the halves of the divisors, then the factors, then the second factors, which stand for the shifts.</returns>
    internal static short[] PrepareQuantization(ReadOnlySpan<ushort> quantization)
    {
        short[] prepared = new short[PreparedLength];
        for (int k = 0; k < ForwardDct.BlockLength; k++)
        {
            int at = JpegZigzag.ToNatural[k];
            int divisor = quantization[k] * 8;
            int shift = BitOperations.Log2((uint)divisor) - (BitOperations.IsPow2(divisor) ? 1 : 0);
            prepared[at] = (short)(divisor >> 1);
            prepared[ForwardDct.BlockLength + at] = (short)(((1 << (15 + shift)) + divisor - 1) / divisor);
            prepared[(2 * ForwardDct.BlockLength) + at] = (short)(1 << (15 - shift));
        }

        return prepared;
    }

    /// <summary>Level-shifts, transforms and quantizes one block: the values of <see cref="ForwardDct.Transform"/> and <see cref="ForwardDct.Quantize"/>.</summary>
    /// <param name="samples">The samples; the block is the first 8 of each of 8 rows.</param>
    /// <param name="stride">The distance between two rows.</param>
    /// <param name="prepared">The table of <see cref="PrepareQuantization"/>.</param>
    /// <param name="zigzag">Receives the 64 quantized coefficients in zigzag order.</param>
    internal static void TransformAndQuantize(ReadOnlySpan<byte> samples, int stride, ReadOnlySpan<short> prepared, Span<short> zigzag)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, 8);
        ArgumentOutOfRangeException.ThrowIfLessThan(samples.Length, (7 * stride) + 8);
        ArgumentOutOfRangeException.ThrowIfLessThan(prepared.Length, PreparedLength);
        ArgumentOutOfRangeException.ThrowIfLessThan(zigzag.Length, ForwardDct.BlockLength);
        ref byte source = ref MemoryMarshal.GetReference(samples);
        Vector128<short> r0 = LoadRow(ref source);
        Vector128<short> r1 = LoadRow(ref Unsafe.Add(ref source, stride));
        Vector128<short> r2 = LoadRow(ref Unsafe.Add(ref source, 2 * stride));
        Vector128<short> r3 = LoadRow(ref Unsafe.Add(ref source, 3 * stride));
        Vector128<short> r4 = LoadRow(ref Unsafe.Add(ref source, 4 * stride));
        Vector128<short> r5 = LoadRow(ref Unsafe.Add(ref source, 5 * stride));
        Vector128<short> r6 = LoadRow(ref Unsafe.Add(ref source, 6 * stride));
        Vector128<short> r7 = LoadRow(ref Unsafe.Add(ref source, 7 * stride));

        // The rows, then the columns; each pass works on all eight lines at once.
        Transpose(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
        Pass(rows: true, ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
        Transpose(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
        Pass(rows: false, ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);

        // The DC coefficient keeps its full range, the others are bounded to size 10.
        ref short table = ref MemoryMarshal.GetReference(prepared);
        var bound = Vector128.Create((short)ForwardDct.MaxCoefficient);
        Span<short> natural = stackalloc short[ForwardDct.BlockLength];
        ref short values = ref MemoryMarshal.GetReference(natural);
        Quantize(r0, ref table, bound.WithElement(0, short.MaxValue)).StoreUnsafe(ref values);
        Quantize(r1, ref Unsafe.Add(ref table, 8), bound).StoreUnsafe(ref values, 8);
        Quantize(r2, ref Unsafe.Add(ref table, 16), bound).StoreUnsafe(ref values, 16);
        Quantize(r3, ref Unsafe.Add(ref table, 24), bound).StoreUnsafe(ref values, 24);
        Quantize(r4, ref Unsafe.Add(ref table, 32), bound).StoreUnsafe(ref values, 32);
        Quantize(r5, ref Unsafe.Add(ref table, 40), bound).StoreUnsafe(ref values, 40);
        Quantize(r6, ref Unsafe.Add(ref table, 48), bound).StoreUnsafe(ref values, 48);
        Quantize(r7, ref Unsafe.Add(ref table, 56), bound).StoreUnsafe(ref values, 56);

        // The order has 64 entries below 64 and both blocks 64 values, so the references stay inside.
        ref byte order = ref MemoryMarshal.GetReference(JpegZigzag.ToNatural);
        ref short output = ref MemoryMarshal.GetReference(zigzag);
        for (int k = 0; k < ForwardDct.BlockLength; k += 4)
        {
            Unsafe.Add(ref output, k) = Unsafe.Add(ref values, (int)Unsafe.Add(ref order, k));
            Unsafe.Add(ref output, k + 1) = Unsafe.Add(ref values, (int)Unsafe.Add(ref order, k + 1));
            Unsafe.Add(ref output, k + 2) = Unsafe.Add(ref values, (int)Unsafe.Add(ref order, k + 2));
            Unsafe.Add(ref output, k + 3) = Unsafe.Add(ref values, (int)Unsafe.Add(ref order, k + 3));
        }
    }

    /// <summary>Gets a map of the coefficients that are not zero.</summary>
    /// <param name="block">The 64 coefficients.</param>
    /// <returns>Bit k is set when coefficient k is not zero.</returns>
    internal static ulong NonZero(ReadOnlySpan<short> block)
    {
        ref short first = ref MemoryMarshal.GetReference(block[..ForwardDct.BlockLength]);
        if (AdvSimd.Arm64.IsSupported)
        {
            Vector128<byte> weights = Vector128.Create(0x8040_2010_0804_0201ul).AsByte();
            Vector128<byte> a = AdvSimd.Arm64.AddPairwise(ZeroBytes(ref first, 0) & weights, ZeroBytes(ref first, 16) & weights);
            Vector128<byte> b = AdvSimd.Arm64.AddPairwise(ZeroBytes(ref first, 32) & weights, ZeroBytes(ref first, 48) & weights);
            Vector128<byte> sum = AdvSimd.Arm64.AddPairwise(a, b);
            return ~AdvSimd.Arm64.AddPairwise(sum, sum).AsUInt64().ToScalar();
        }

        if (Vector128.IsHardwareAccelerated)
        {
            ulong zeros = ZeroBytes(ref first, 0).ExtractMostSignificantBits()
                | ((ulong)ZeroBytes(ref first, 16).ExtractMostSignificantBits() << 16)
                | ((ulong)ZeroBytes(ref first, 32).ExtractMostSignificantBits() << 32)
                | ((ulong)ZeroBytes(ref first, 48).ExtractMostSignificantBits() << 48);
            return ~zeros;
        }

        ulong map = 0;
        for (int k = 0; k < ForwardDct.BlockLength; k++)
        {
            map |= block[k] != 0 ? 1ul << k : 0;
        }

        return map;
    }

    // 255 for each of sixteen coefficients that is zero, else 0.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> ZeroBytes(ref short first, nuint at)
    {
        var low = Vector128.Equals(Vector128.LoadUnsafe(ref first, at), Vector128<short>.Zero);
        var high = Vector128.Equals(Vector128.LoadUnsafe(ref first, at + 8), Vector128<short>.Zero);
        return Sse2.IsSupported ? Sse2.PackSignedSaturate(low, high).AsByte() : Vector128.Narrow(low, high).AsByte();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> LoadRow(ref byte row)
    {
        Vector128<byte> samples = Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(ref row)).AsByte();
        return Vector128.WidenLower(samples).AsInt16() - Vector128.Create((short)128);
    }

    // The 8-point transform of ForwardDct.Transform on eight lines at once.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Pass(
        bool rows,
        ref Vector128<short> s0,
        ref Vector128<short> s1,
        ref Vector128<short> s2,
        ref Vector128<short> s3,
        ref Vector128<short> s4,
        ref Vector128<short> s5,
        ref Vector128<short> s6,
        ref Vector128<short> s7)
    {
        Vector128<short> tmp0 = s0 + s7;
        Vector128<short> tmp7 = s0 - s7;
        Vector128<short> tmp1 = s1 + s6;
        Vector128<short> tmp6 = s1 - s6;
        Vector128<short> tmp2 = s2 + s5;
        Vector128<short> tmp5 = s2 - s5;
        Vector128<short> tmp3 = s3 + s4;
        Vector128<short> tmp4 = s3 - s4;
        Vector128<short> tmp10 = tmp0 + tmp3;
        Vector128<short> tmp13 = tmp0 - tmp3;
        Vector128<short> tmp11 = tmp1 + tmp2;
        Vector128<short> tmp12 = tmp1 - tmp2;
        if (rows)
        {
            s0 = (tmp10 + tmp11) << 2;
            s4 = (tmp10 - tmp11) << 2;
        }
        else
        {
            var two = Vector128.Create((short)2);
            s0 = (tmp10 + tmp11 + two) >> 2;
            s4 = (tmp10 - tmp11 + two) >> 2;
        }

        s2 = Weigh(rows, tmp12, tmp13, 4433, 10703);
        s6 = Weigh(rows, tmp12, tmp13, -10704, 4433);
        s7 = Weigh(rows, tmp4, tmp5, tmp6, tmp7, -11363, 9633, -6436, 2260);
        s5 = Weigh(rows, tmp4, tmp5, tmp6, tmp7, 9633, 2261, -11362, 6437);
        s3 = Weigh(rows, tmp4, tmp5, tmp6, tmp7, -6436, -11362, -2259, 9633);
        s1 = Weigh(rows, tmp4, tmp5, tmp6, tmp7, 2260, 6437, 9633, 11363);
    }

    // a × x + b × y in 32 bits, rounded and shifted back to 16: by 11 bits after the rows and by 15 after the columns.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Weigh(bool rows, Vector128<short> a, Vector128<short> b, short x, short y)
    {
        if (AdvSimd.IsSupported)
        {
            var factors = Vector64.Create(x, y, x, y);
            Vector128<int> low = AdvSimd.MultiplyBySelectedScalarWideningLower(a.GetLower(), factors, 0);
            Vector128<int> high = AdvSimd.MultiplyBySelectedScalarWideningUpper(a, factors, 0);
            low = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(low, b.GetLower(), factors, 1);
            high = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(high, b, factors, 1);
            return Descale(rows, low, high);
        }

        Vector128<short> pair = Vector128.Create((y << 16) | (ushort)x).AsInt16();
        return Descale(rows, Sse2.MultiplyAddAdjacent(Sse2.UnpackLow(a, b), pair), Sse2.MultiplyAddAdjacent(Sse2.UnpackHigh(a, b), pair));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Weigh(bool rows, Vector128<short> a, Vector128<short> b, Vector128<short> c, Vector128<short> d, short x, short y, short z, short w)
    {
        if (AdvSimd.IsSupported)
        {
            var factors = Vector64.Create(x, y, z, w);
            Vector128<int> low = AdvSimd.MultiplyBySelectedScalarWideningLower(a.GetLower(), factors, 0);
            Vector128<int> high = AdvSimd.MultiplyBySelectedScalarWideningUpper(a, factors, 0);
            low = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(low, b.GetLower(), factors, 1);
            high = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(high, b, factors, 1);
            low = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(low, c.GetLower(), factors, 2);
            high = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(high, c, factors, 2);
            low = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(low, d.GetLower(), factors, 3);
            high = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(high, d, factors, 3);
            return Descale(rows, low, high);
        }

        Vector128<short> first = Vector128.Create((y << 16) | (ushort)x).AsInt16();
        Vector128<short> second = Vector128.Create((w << 16) | (ushort)z).AsInt16();
        return Descale(
            rows,
            Sse2.MultiplyAddAdjacent(Sse2.UnpackLow(a, b), first) + Sse2.MultiplyAddAdjacent(Sse2.UnpackLow(c, d), second),
            Sse2.MultiplyAddAdjacent(Sse2.UnpackHigh(a, b), first) + Sse2.MultiplyAddAdjacent(Sse2.UnpackHigh(c, d), second));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Descale(bool rows, Vector128<int> low, Vector128<int> high)
    {
        if (AdvSimd.IsSupported)
        {
            return rows
                ? AdvSimd.ShiftRightLogicalRoundedNarrowingUpper(AdvSimd.ShiftRightLogicalRoundedNarrowingLower(low, 11), high, 11)
                : AdvSimd.ShiftRightLogicalRoundedNarrowingUpper(AdvSimd.ShiftRightLogicalRoundedNarrowingLower(low, 15), high, 15);
        }

        return rows
            ? Sse2.PackSignedSaturate((low + Vector128.Create(1 << 10)) >> 11, (high + Vector128.Create(1 << 10)) >> 11)
            : Sse2.PackSignedSaturate((low + Vector128.Create(1 << 14)) >> 15, (high + Vector128.Create(1 << 14)) >> 15);
    }

    // Three times the same shuffle, which interleaves line i with line i + 4, exchanges rows and columns.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transpose(
        ref Vector128<short> r0,
        ref Vector128<short> r1,
        ref Vector128<short> r2,
        ref Vector128<short> r3,
        ref Vector128<short> r4,
        ref Vector128<short> r5,
        ref Vector128<short> r6,
        ref Vector128<short> r7)
    {
        Vector128<short> a0 = ZipLow(r0, r4);
        Vector128<short> a1 = ZipHigh(r0, r4);
        Vector128<short> a2 = ZipLow(r1, r5);
        Vector128<short> a3 = ZipHigh(r1, r5);
        Vector128<short> a4 = ZipLow(r2, r6);
        Vector128<short> a5 = ZipHigh(r2, r6);
        Vector128<short> a6 = ZipLow(r3, r7);
        Vector128<short> a7 = ZipHigh(r3, r7);
        Vector128<short> b0 = ZipLow(a0, a4);
        Vector128<short> b1 = ZipHigh(a0, a4);
        Vector128<short> b2 = ZipLow(a1, a5);
        Vector128<short> b3 = ZipHigh(a1, a5);
        Vector128<short> b4 = ZipLow(a2, a6);
        Vector128<short> b5 = ZipHigh(a2, a6);
        Vector128<short> b6 = ZipLow(a3, a7);
        Vector128<short> b7 = ZipHigh(a3, a7);
        r0 = ZipLow(b0, b4);
        r1 = ZipHigh(b0, b4);
        r2 = ZipLow(b1, b5);
        r3 = ZipHigh(b1, b5);
        r4 = ZipLow(b2, b6);
        r5 = ZipHigh(b2, b6);
        r6 = ZipLow(b3, b7);
        r7 = ZipHigh(b3, b7);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> ZipLow(Vector128<short> left, Vector128<short> right)
    {
        return AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipLow(left, right) : Sse2.UnpackLow(left, right);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> ZipHigh(Vector128<short> left, Vector128<short> right)
    {
        return AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipHigh(left, right) : Sse2.UnpackHigh(left, right);
    }

    // The magnitude and the half of the divisor, divided by it, bounded, with the sign of the value.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Quantize(Vector128<short> value, ref short table, Vector128<short> bound)
    {
        Vector128<short> sign = value >> 15;
        Vector128<short> dividend = (value ^ sign) - sign + Vector128.LoadUnsafe(ref table);
        Vector128<short> quotient = Scale(Scale(dividend, Vector128.LoadUnsafe(ref table, ForwardDct.BlockLength)), Vector128.LoadUnsafe(ref table, 2 * ForwardDct.BlockLength));
        return (Vector128.Min(quotient, bound) ^ sign) - sign;
    }

    // value × factor ÷ 2^15, rounded down, for values of 0 to 16,383.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Scale(Vector128<short> value, Vector128<short> factor)
    {
        return AdvSimd.IsSupported ? AdvSimd.MultiplyDoublingSaturateHigh(value, factor) : Sse2.MultiplyHigh(value + value, factor);
    }

    // The conversion of JpegBlockSource on eight pixels.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Convert(Vector128<ushort> red, Vector128<ushort> green, Vector128<ushort> blue, out Vector128<ushort> y, out Vector128<ushort> cb, out Vector128<ushort> cr)
    {
        if (AdvSimd.IsSupported)
        {
            var luma = Vector64.Create((ushort)19_595, 38_470, 7_471, 32_768);
            var chroma = Vector64.Create((ushort)11_059, 21_709, 27_439, 5_329);
            Vector128<uint> low = AdvSimd.MultiplyBySelectedScalarWideningLower(red.GetLower(), luma, 0);
            Vector128<uint> high = AdvSimd.MultiplyBySelectedScalarWideningUpper(red, luma, 0);
            low = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(low, green.GetLower(), luma, 1);
            high = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(high, green, luma, 1);
            low = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(low, blue.GetLower(), luma, 2);
            high = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(high, blue, luma, 2);
            y = AdvSimd.ShiftRightLogicalRoundedNarrowingUpper(AdvSimd.ShiftRightLogicalRoundedNarrowingLower(low, 16), high, 16);

            var offset = Vector128.Create((uint)ChromaOffset);
            low = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(offset, blue.GetLower(), luma, 3);
            high = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(offset, blue, luma, 3);
            low = AdvSimd.MultiplyBySelectedScalarWideningLowerAndSubtract(low, red.GetLower(), chroma, 0);
            high = AdvSimd.MultiplyBySelectedScalarWideningUpperAndSubtract(high, red, chroma, 0);
            low = AdvSimd.MultiplyBySelectedScalarWideningLowerAndSubtract(low, green.GetLower(), chroma, 1);
            high = AdvSimd.MultiplyBySelectedScalarWideningUpperAndSubtract(high, green, chroma, 1);
            cb = AdvSimd.ShiftRightLogicalNarrowingUpper(AdvSimd.ShiftRightLogicalNarrowingLower(low, 16), high, 16);

            low = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(offset, red.GetLower(), luma, 3);
            high = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(offset, red, luma, 3);
            low = AdvSimd.MultiplyBySelectedScalarWideningLowerAndSubtract(low, green.GetLower(), chroma, 2);
            high = AdvSimd.MultiplyBySelectedScalarWideningUpperAndSubtract(high, green, chroma, 2);
            low = AdvSimd.MultiplyBySelectedScalarWideningLowerAndSubtract(low, blue.GetLower(), chroma, 3);
            high = AdvSimd.MultiplyBySelectedScalarWideningUpperAndSubtract(high, blue, chroma, 3);
            cr = AdvSimd.ShiftRightLogicalNarrowingUpper(AdvSimd.ShiftRightLogicalNarrowingLower(low, 16), high, 16);
            return;
        }

        // The factors have to fit 16 bits with a sign: that of green for the luminance is split in two halves, and the chroma is subtracted, so that one half is -32,768.
        Vector128<short> redGreenLow = Sse2.UnpackLow(red, green).AsInt16();
        Vector128<short> redGreenHigh = Sse2.UnpackHigh(red, green).AsInt16();
        Vector128<short> blueGreenLow = Sse2.UnpackLow(blue, green).AsInt16();
        Vector128<short> blueGreenHigh = Sse2.UnpackHigh(blue, green).AsInt16();
        y = Sums(redGreenLow, redGreenHigh, blueGreenLow, blueGreenHigh, 19_595, 19_235, 7_471, 19_235, Half, negate: false);
        cb = Sums(redGreenLow, redGreenHigh, blueGreenLow, blueGreenHigh, 11_059, 21_709, -32_768, 0, ChromaOffset, negate: true);
        cr = Sums(redGreenLow, redGreenHigh, blueGreenLow, blueGreenHigh, -32_768, 27_439, 5_329, 0, ChromaOffset, negate: true);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> Sums(
        Vector128<short> redGreenLow,
        Vector128<short> redGreenHigh,
        Vector128<short> blueGreenLow,
        Vector128<short> blueGreenHigh,
        short red,
        short green,
        short blue,
        short rest,
        int constant,
        bool negate)
    {
        Vector128<short> first = Vector128.Create((green << 16) | (ushort)red).AsInt16();
        Vector128<short> second = Vector128.Create((rest << 16) | (ushort)blue).AsInt16();
        var offset = Vector128.Create(constant);
        Vector128<int> low = Sse2.MultiplyAddAdjacent(redGreenLow, first) + Sse2.MultiplyAddAdjacent(blueGreenLow, second);
        Vector128<int> high = Sse2.MultiplyAddAdjacent(redGreenHigh, first) + Sse2.MultiplyAddAdjacent(blueGreenHigh, second);
        low = negate ? offset - low : offset + low;
        high = negate ? offset - high : offset + high;
        return Sse2.PackSignedSaturate(low >> 16, high >> 16).AsUInt16();
    }

    // The sums of neighbouring bytes.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> PairSums(Vector128<byte> value)
    {
        return AdvSimd.IsSupported
            ? AdvSimd.AddPairwiseWidening(value)
            : (value.AsUInt16() & Vector128.Create((ushort)0xFF)) + (value.AsUInt16() >>> 8);
    }

    // Values of at most 255 as bytes.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> NarrowBytes(Vector128<ushort> low, Vector128<ushort> high)
    {
        return Sse2.IsSupported ? Sse2.PackUnsignedSaturate(low.AsInt16(), high.AsInt16()) : Vector128.Narrow(low, high);
    }

    // Sixteen pixels of three bytes as their three channels.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Split3(ref byte source, out Vector128<byte> first, out Vector128<byte> second, out Vector128<byte> third)
    {
        var a = Vector128.LoadUnsafe(ref source);
        var b = Vector128.LoadUnsafe(ref source, 16);
        var c = Vector128.LoadUnsafe(ref source, 32);
        if (AdvSimd.Arm64.IsSupported)
        {
            var indices = Vector128.Create((byte)0, 3, 6, 9, 12, 15, 18, 21, 24, 27, 30, 33, 36, 39, 42, 45);
            first = AdvSimd.Arm64.VectorTableLookup((a, b, c), indices);
            second = AdvSimd.Arm64.VectorTableLookup((a, b, c), indices + Vector128<byte>.One);
            third = AdvSimd.Arm64.VectorTableLookup((a, b, c), indices + Vector128.Create((byte)2));
            return;
        }

        const byte None = 0x80;
        first = Ssse3.Shuffle(a, Vector128.Create(0, 3, 6, 9, 12, 15, None, None, None, None, None, None, None, None, None, None))
            | Ssse3.Shuffle(b, Vector128.Create(None, None, None, None, None, None, 2, 5, 8, 11, 14, None, None, None, None, None))
            | Ssse3.Shuffle(c, Vector128.Create(None, None, None, None, None, None, None, None, None, None, None, 1, 4, 7, 10, 13));
        second = Ssse3.Shuffle(a, Vector128.Create(1, 4, 7, 10, 13, None, None, None, None, None, None, None, None, None, None, None))
            | Ssse3.Shuffle(b, Vector128.Create(None, None, None, None, None, 0, 3, 6, 9, 12, 15, None, None, None, None, None))
            | Ssse3.Shuffle(c, Vector128.Create(None, None, None, None, None, None, None, None, None, None, None, 2, 5, 8, 11, 14));
        third = Ssse3.Shuffle(a, Vector128.Create(2, 5, 8, 11, 14, None, None, None, None, None, None, None, None, None, None, None))
            | Ssse3.Shuffle(b, Vector128.Create(None, None, None, None, None, 1, 4, 7, 10, 13, None, None, None, None, None, None))
            | Ssse3.Shuffle(c, Vector128.Create(None, None, None, None, None, None, None, None, None, None, 0, 3, 6, 9, 12, 15));
    }

    // Sixteen pixels of four bytes as their first three channels.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Split4(ref byte source, out Vector128<byte> first, out Vector128<byte> second, out Vector128<byte> third)
    {
        var a = Vector128.LoadUnsafe(ref source);
        var b = Vector128.LoadUnsafe(ref source, 16);
        var c = Vector128.LoadUnsafe(ref source, 32);
        var d = Vector128.LoadUnsafe(ref source, 48);
        if (AdvSimd.Arm64.IsSupported)
        {
            Vector128<byte> evenLow = AdvSimd.Arm64.UnzipEven(a, b);
            Vector128<byte> evenHigh = AdvSimd.Arm64.UnzipEven(c, d);
            first = AdvSimd.Arm64.UnzipEven(evenLow, evenHigh);
            second = AdvSimd.Arm64.UnzipEven(AdvSimd.Arm64.UnzipOdd(a, b), AdvSimd.Arm64.UnzipOdd(c, d));
            third = AdvSimd.Arm64.UnzipOdd(evenLow, evenHigh);
            return;
        }

        first = LowBytes(a, b, c, d, 0);
        second = LowBytes(a, b, c, d, 8);
        third = LowBytes(a, b, c, d, 16);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> LowBytes(Vector128<byte> a, Vector128<byte> b, Vector128<byte> c, Vector128<byte> d, int shift)
    {
        var mask = Vector128.Create(0xFF);
        return Sse2.PackUnsignedSaturate(
            Sse2.PackSignedSaturate((a.AsInt32() >> shift) & mask, (b.AsInt32() >> shift) & mask),
            Sse2.PackSignedSaturate((c.AsInt32() >> shift) & mask, (d.AsInt32() >> shift) & mask));
    }
}
