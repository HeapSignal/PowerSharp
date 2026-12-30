// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using PowerSharp.Imaging.Processing.Simd;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// The vector kernels of the last steps of the JPEG decoder, on rows of 8-bit samples: the triangular upsampling of <see cref="JpegUpsampler"/> and the
/// YCbCr conversion of <see cref="JpegColorConverter"/> (spec 14 FR-IMG-252, FR-IMG-256, TR-IMG-018).
/// </summary>
/// <remarks>
/// Every kernel computes the integers of the scalar loop of its caller, in lanes that hold them without overflow, and returns how many samples or
/// pixels it did, always from the start of the row; the caller does the rest. <see cref="SimdLevel.Vector512"/> uses the 256-bit vectors.
/// </remarks>
internal static class JpegRowKernels
{
    private const int CrToRed = JpegColorConverter.CrToRed;
    private const int CbToGreen = JpegColorConverter.CbToGreen;
    private const int CrToGreen = JpegColorConverter.CrToGreen;
    private const int CbToBlue = JpegColorConverter.CbToBlue;
    private const int Half = JpegColorConverter.Half;
    private const short Offset = JpegColorConverter.Offset;

    /// <summary>Copies all bytes of a row to 16-bit samples.</summary>
    internal static void Widen(ReadOnlySpan<byte> source, Span<ushort> destination, SimdLevel level)
    {
        destination = destination[..source.Length];
        ref byte input = ref MemoryMarshal.GetReference(source);
        ref ushort output = ref MemoryMarshal.GetReference(destination);
        int i = 0;
        if (level != SimdLevel.Scalar)
        {
            for (; i <= source.Length - 16; i += 16)
            {
                (Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(Vector128.LoadUnsafe(ref input, (nuint)i));
                low.StoreUnsafe(ref output, (nuint)i);
                high.StoreUnsafe(ref output, (nuint)i + 8);
            }
        }

        for (; i < source.Length; i++)
        {
            destination[i] = source[i];
        }
    }

    /// <summary><c>3 near + far</c> for each sample; returns the number of samples done.</summary>
    internal static int Sum(ReadOnlySpan<byte> near, ReadOnlySpan<byte> far, Span<ushort> sums, SimdLevel level)
    {
        int length = near.Length;
        ref byte first = ref MemoryMarshal.GetReference(near);
        ref byte second = ref MemoryMarshal.GetReference(far[..length]);
        ref ushort output = ref MemoryMarshal.GetReference(sums[..length]);
        int i = 0;
        if (level >= SimdLevel.Vector256)
        {
            for (; i <= length - 32; i += 32)
            {
                (Vector256<ushort> nearLow, Vector256<ushort> nearHigh) = Vector256.Widen(Vector256.LoadUnsafe(ref first, (nuint)i));
                (Vector256<ushort> farLow, Vector256<ushort> farHigh) = Vector256.Widen(Vector256.LoadUnsafe(ref second, (nuint)i));
                (nearLow + nearLow + nearLow + farLow).StoreUnsafe(ref output, (nuint)i);
                (nearHigh + nearHigh + nearHigh + farHigh).StoreUnsafe(ref output, (nuint)i + 16);
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            for (; i <= length - 16; i += 16)
            {
                (Vector128<ushort> nearLow, Vector128<ushort> nearHigh) = Vector128.Widen(Vector128.LoadUnsafe(ref first, (nuint)i));
                (Vector128<ushort> farLow, Vector128<ushort> farHigh) = Vector128.Widen(Vector128.LoadUnsafe(ref second, (nuint)i));
                (nearLow + nearLow + nearLow + farLow).StoreUnsafe(ref output, (nuint)i);
                (nearHigh + nearHigh + nearHigh + farHigh).StoreUnsafe(ref output, (nuint)i + 8);
            }
        }

        return i;
    }

    /// <summary><c>(3 near + far + bias) >> 2</c> for each sample; returns the number of samples done.</summary>
    internal static int Mix(ReadOnlySpan<byte> near, ReadOnlySpan<byte> far, Span<byte> destination, int bias, SimdLevel level)
    {
        int length = near.Length;
        ref byte first = ref MemoryMarshal.GetReference(near);
        ref byte second = ref MemoryMarshal.GetReference(far[..length]);
        ref byte output = ref MemoryMarshal.GetReference(destination[..length]);
        int i = 0;
        if (level >= SimdLevel.Vector256)
        {
            var add = Vector256.Create((ushort)bias);
            for (; i <= length - 32; i += 32)
            {
                (Vector256<ushort> nearLow, Vector256<ushort> nearHigh) = Vector256.Widen(Vector256.LoadUnsafe(ref first, (nuint)i));
                (Vector256<ushort> farLow, Vector256<ushort> farHigh) = Vector256.Widen(Vector256.LoadUnsafe(ref second, (nuint)i));
                Vector256.Narrow((nearLow + nearLow + nearLow + farLow + add) >>> 2, (nearHigh + nearHigh + nearHigh + farHigh + add) >>> 2).StoreUnsafe(ref output, (nuint)i);
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            var add = Vector128.Create((ushort)bias);
            for (; i <= length - 16; i += 16)
            {
                (Vector128<ushort> nearLow, Vector128<ushort> nearHigh) = Vector128.Widen(Vector128.LoadUnsafe(ref first, (nuint)i));
                (Vector128<ushort> farLow, Vector128<ushort> farHigh) = Vector128.Widen(Vector128.LoadUnsafe(ref second, (nuint)i));
                Vector128.Narrow((nearLow + nearLow + nearLow + farLow + add) >>> 2, (nearHigh + nearHigh + nearHigh + farHigh + add) >>> 2).StoreUnsafe(ref output, (nuint)i);
            }
        }

        return i;
    }

    /// <summary>
    /// Two samples for each sum: <c>(3 s[i] + s[i-1] + even) >> shift</c> and <c>(3 s[i] + s[i+1] + odd) >> shift</c>, whose results are below 256.
    /// Returns the number of samples done.
    /// </summary>
    /// <param name="sums">The sums, with one more at each end; sum <c>i</c> is at <c>i + 1</c>.</param>
    /// <param name="destination">Receives at most two samples for each sum.</param>
    /// <param name="even">The rounding of the first sample of a pair.</param>
    /// <param name="odd">The rounding of the second one.</param>
    /// <param name="shift">The shift.</param>
    /// <param name="level">The widest vector width to use.</param>
    internal static int Spread(ReadOnlySpan<ushort> sums, Span<byte> destination, int even, int odd, int shift, SimdLevel level)
    {
        // Whole pairs whose sums exist; both ends of a vector of sums and its neighbours stay inside the row.
        int pairs = Math.Min(sums.Length - 2, destination.Length / 2);
        ref ushort source = ref MemoryMarshal.GetReference(sums);
        ref byte output = ref MemoryMarshal.GetReference(destination);
        int i = 0;
        if (level >= SimdLevel.Vector256)
        {
            var addEven = Vector256.Create((ushort)even);
            var addOdd = Vector256.Create((ushort)odd);
            for (; i <= pairs - 16; i += 16)
            {
                var near = Vector256.LoadUnsafe(ref source, (nuint)i + 1);
                Vector256<ushort> three = near + near + near;
                Vector256<ushort> first = (three + Vector256.LoadUnsafe(ref source, (nuint)i) + addEven) >>> shift;
                Vector256<ushort> second = (three + Vector256.LoadUnsafe(ref source, (nuint)i + 2) + addOdd) >>> shift;

                // The vector paths run on little-endian machines only, so the low byte of a pair is the first sample.
                (first | (second << 8)).AsByte().StoreUnsafe(ref output, (nuint)i * 2);
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            var addEven = Vector128.Create((ushort)even);
            var addOdd = Vector128.Create((ushort)odd);
            for (; i <= pairs - 8; i += 8)
            {
                var near = Vector128.LoadUnsafe(ref source, (nuint)i + 1);
                Vector128<ushort> three = near + near + near;
                Vector128<ushort> first = (three + Vector128.LoadUnsafe(ref source, (nuint)i) + addEven) >>> shift;
                Vector128<ushort> second = (three + Vector128.LoadUnsafe(ref source, (nuint)i + 2) + addOdd) >>> shift;
                (first | (second << 8)).AsByte().StoreUnsafe(ref output, (nuint)i * 2);
            }
        }

        return i * 2;
    }

    /// <summary>
    /// Converts YCbCr samples to opaque <c>R, G, B, A</c> or to <c>R, G, B</c> pixels with the fixed-point formulas of spec 14 section 6.4.6; returns the
    /// number of pixels done.
    /// </summary>
    internal static int ConvertYCbCr(ReadOnlySpan<byte> luma, ReadOnlySpan<byte> blueChroma, ReadOnlySpan<byte> redChroma, bool hasAlpha, Span<byte> destination, SimdLevel level)
    {
        int width = luma.Length;
        ref byte y = ref MemoryMarshal.GetReference(luma);
        ref byte cb = ref MemoryMarshal.GetReference(blueChroma[..width]);
        ref byte cr = ref MemoryMarshal.GetReference(redChroma[..width]);
        ref byte output = ref MemoryMarshal.GetReference(destination[..(width * (hasAlpha ? 4 : 3))]);
        int x = 0;
        if (level >= SimdLevel.Vector256)
        {
            for (; x <= width - 16; x += 16)
            {
                (Vector256<uint> low, Vector256<uint> high) = ToPixels(
                    Vector256.WidenLower(Vector128.LoadUnsafe(ref y, (nuint)x).ToVector256Unsafe()).AsInt16(),
                    Vector256.WidenLower(Vector128.LoadUnsafe(ref cb, (nuint)x).ToVector256Unsafe()).AsInt16() - Vector256.Create(Offset),
                    Vector256.WidenLower(Vector128.LoadUnsafe(ref cr, (nuint)x).ToVector256Unsafe()).AsInt16() - Vector256.Create(Offset));
                if (hasAlpha)
                {
                    low.AsByte().StoreUnsafe(ref output, (nuint)x * 4);
                    high.AsByte().StoreUnsafe(ref output, ((nuint)x * 4) + 32);
                }
                else
                {
                    StoreRgb(low.GetLower(), low.GetUpper(), high.GetLower(), high.GetUpper(), ref Unsafe.Add(ref output, x * 3));
                }
            }
        }

        if (level >= SimdLevel.Vector128)
        {
            for (; x <= width - 16; x += 16)
            {
                (Vector128<ushort> lumaLow, Vector128<ushort> lumaHigh) = Vector128.Widen(Vector128.LoadUnsafe(ref y, (nuint)x));
                (Vector128<ushort> blueLow, Vector128<ushort> blueHigh) = Vector128.Widen(Vector128.LoadUnsafe(ref cb, (nuint)x));
                (Vector128<ushort> redLow, Vector128<ushort> redHigh) = Vector128.Widen(Vector128.LoadUnsafe(ref cr, (nuint)x));
                var offset = Vector128.Create(Offset);
                (Vector128<uint> p0, Vector128<uint> p1) = ToPixels(lumaLow.AsInt16(), blueLow.AsInt16() - offset, redLow.AsInt16() - offset);
                (Vector128<uint> p2, Vector128<uint> p3) = ToPixels(lumaHigh.AsInt16(), blueHigh.AsInt16() - offset, redHigh.AsInt16() - offset);
                if (hasAlpha)
                {
                    p0.AsByte().StoreUnsafe(ref output, (nuint)x * 4);
                    p1.AsByte().StoreUnsafe(ref output, ((nuint)x * 4) + 16);
                    p2.AsByte().StoreUnsafe(ref output, ((nuint)x * 4) + 32);
                    p3.AsByte().StoreUnsafe(ref output, ((nuint)x * 4) + 48);
                }
                else
                {
                    StoreRgb(p0, p1, p2, p3, ref Unsafe.Add(ref output, x * 3));
                }
            }
        }

        return x;
    }

    // Sixteen pixels as 48 bytes: the alpha of each is dropped, and the three parts of a group of four are put together from two groups.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreRgb(Vector128<uint> p0, Vector128<uint> p1, Vector128<uint> p2, Vector128<uint> p3, ref byte destination)
    {
        // An index of 255 gives zero. The twelve bytes of a group start at byte 0.
        var pack = Vector128.Create((byte)0, 1, 2, 4, 5, 6, 8, 9, 10, 12, 13, 14, 255, 255, 255, 255);
        Vector128<uint> a = Vector128.Shuffle(p0.AsByte(), pack).AsUInt32();
        Vector128<uint> b = Vector128.Shuffle(p1.AsByte(), pack).AsUInt32();
        Vector128<uint> c = Vector128.Shuffle(p2.AsByte(), pack).AsUInt32();
        Vector128<uint> d = Vector128.Shuffle(p3.AsByte(), pack).AsUInt32();
        (a | Vector128.Shuffle(b, Vector128.Create(3u, 3, 3, 0))).AsByte().StoreUnsafe(ref destination);
        (Vector128.Shuffle(b, Vector128.Create(1u, 2, 3, 3)) | Vector128.Shuffle(c, Vector128.Create(3u, 3, 0, 1))).AsByte().StoreUnsafe(ref destination, 16);
        (Vector128.Shuffle(c, Vector128.Create(2u, 3, 3, 3)) | Vector128.Shuffle(d, Vector128.Create(3u, 0, 1, 2))).AsByte().StoreUnsafe(ref destination, 32);
    }

    // The products need 32 bits; what is added to the luma, and the sums, fit 16 bits.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector128<uint> Low, Vector128<uint> High) ToPixels(Vector128<short> luma, Vector128<short> blueChroma, Vector128<short> redChroma)
    {
        (Vector128<int> blueLow, Vector128<int> blueHigh) = Vector128.Widen(blueChroma);
        (Vector128<int> redLow, Vector128<int> redHigh) = Vector128.Widen(redChroma);
        var half = Vector128.Create(Half);
        Vector128<short> red = luma + Vector128.Narrow(((redLow * CrToRed) + half) >> 16, ((redHigh * CrToRed) + half) >> 16);
        Vector128<short> green = luma + Vector128.Narrow(
            ((blueLow * CbToGreen) + (redLow * CrToGreen) + half) >> 16,
            ((blueHigh * CbToGreen) + (redHigh * CrToGreen) + half) >> 16);
        Vector128<short> blue = luma + Vector128.Narrow(((blueLow * CbToBlue) + half) >> 16, ((blueHigh * CbToBlue) + half) >> 16);
        Vector128<ushort> first = (Clamp(red) | (Clamp(green) << 8)).AsUInt16();
        Vector128<ushort> second = Clamp(blue).AsUInt16() | Vector128.Create((ushort)0xFF00);
        (Vector128<uint> firstLow, Vector128<uint> firstHigh) = Vector128.Widen(first);
        (Vector128<uint> secondLow, Vector128<uint> secondHigh) = Vector128.Widen(second);
        return (firstLow | (secondLow << 16), firstHigh | (secondHigh << 16));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector256<uint> Low, Vector256<uint> High) ToPixels(Vector256<short> luma, Vector256<short> blueChroma, Vector256<short> redChroma)
    {
        (Vector256<int> blueLow, Vector256<int> blueHigh) = Vector256.Widen(blueChroma);
        (Vector256<int> redLow, Vector256<int> redHigh) = Vector256.Widen(redChroma);
        var half = Vector256.Create(Half);
        Vector256<short> red = luma + Vector256.Narrow(((redLow * CrToRed) + half) >> 16, ((redHigh * CrToRed) + half) >> 16);
        Vector256<short> green = luma + Vector256.Narrow(
            ((blueLow * CbToGreen) + (redLow * CrToGreen) + half) >> 16,
            ((blueHigh * CbToGreen) + (redHigh * CrToGreen) + half) >> 16);
        Vector256<short> blue = luma + Vector256.Narrow(((blueLow * CbToBlue) + half) >> 16, ((blueHigh * CbToBlue) + half) >> 16);
        Vector256<ushort> first = (Clamp(red) | (Clamp(green) << 8)).AsUInt16();
        Vector256<ushort> second = Clamp(blue).AsUInt16() | Vector256.Create((ushort)0xFF00);
        (Vector256<uint> firstLow, Vector256<uint> firstHigh) = Vector256.Widen(first);
        (Vector256<uint> secondLow, Vector256<uint> secondHigh) = Vector256.Widen(second);
        return (firstLow | (secondLow << 16), firstHigh | (secondHigh << 16));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Clamp(Vector128<short> value)
    {
        return Vector128.Min(Vector128.Max(value, Vector128<short>.Zero), Vector128.Create((short)255));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<short> Clamp(Vector256<short> value)
    {
        return Vector256.Min(Vector256.Max(value, Vector256<short>.Zero), Vector256.Create((short)255));
    }
}
