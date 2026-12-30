// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using PowerSharp.Imaging.Processing.Simd;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// The 8 × 8 inverse DCT of the JPEG decoder (ITU-T T.81 A.3.3; FR-IMG-258) in 32-bit integer arithmetic: exact, so that every runtime
/// identifier and every vector width gives the same samples, and accurate to IEEE 1180-1990.
/// </summary>
/// <remarks>
/// <para>
/// <b>Transform.</b> The two-dimensional IDCT of T.81 A.3.3 is separable: with the matrix <c>M[x][u] = ½ C(u) cos((2x + 1)uπ ÷ 16)</c>
/// (<c>C(0) = 1 ÷ √2</c>, otherwise 1) the samples are <c>f = M F Mᵀ</c>, where <c>F</c> holds the dequantized coefficients with the
/// vertical frequency as the row. The first pass computes <c>G = M F</c> with the entries of <c>M</c> rounded to multiples of 2⁻¹⁶ and
/// rounds <c>G</c> to multiples of 2⁻⁵; the second computes <c>G Mᵀ</c> with the entries rounded to multiples of 2⁻¹⁴ and rounds the
/// result to an integer, ties upwards. The rounded entries are the integer tables below; they are literals, not computed with
/// <c>Math.Cos</c>, whose last bit may differ between platforms.
/// </para>
/// <para>
/// <b>Range.</b> Inputs are clamped to ±8,192 and the first-pass results to ±1,024 (−32,768 to 32,767 in units of 2⁻⁵), so no sum
/// overflows 32 bits: the largest is 8,192 × 173,136 + 2¹⁰ in the first pass and 32,768 × 43,284 + 2¹⁸ + 2²⁶ in the second, both
/// below 2³¹. Neither clamp changes a block of 8-bit samples, or of the 9-bit samples of the IEEE 1180 test: their dequantized
/// coefficients stay within about ±2,048 and their first-pass values within ±1,024 (the largest row sum of <c>|M|</c> is 2.643, and
/// 2.643 × 300 is below 1,024). They only keep damaged data from overflowing. Precision 12 (FR-IMG-264) needs wider first-pass values.
/// </para>
/// <para>
/// <b>Paths.</b> <see cref="TransformScalar"/>, <see cref="TransformVector128"/> and <see cref="TransformVector256"/> compute the same sums of the same
/// 32-bit products, the vector paths with fewer multiplications by the symmetry of the matrices, so they agree bit for bit;
/// <see cref="Transform(ReadOnlySpan{int}, Span{int})"/> picks the widest that the hardware accelerates (<see cref="SimdLevels.Best"/>), and the overloads that take a
/// <see cref="SimdLevel"/> force one (TR-IMG-018). A block has eight columns, so <see cref="SimdLevel.Vector512"/> uses the 256-bit path. Scalar skips coefficient
/// rows and first-pass values that are zero, and the 128-bit path a right half of zeros, which adds nothing to any sum. A block whose only non-zero coefficient is the DC coefficient gives 64 equal samples,
/// <see cref="TransformDcOnly"/>, computed with the same operations.
/// </para>
/// </remarks>
internal static class IntegerIdct
{
    /// <summary>The number of coefficients and samples of a block.</summary>
    internal const int BlockLength = 64;

    /// <summary>The largest magnitude of a coefficient that the transform takes; larger values are clamped.</summary>
    internal const int InputLimit = 8192;

    private const int Size = 8;
    private const int Pass1Shift = 11;
    private const int Pass1Rounding = 1 << (Pass1Shift - 1);
    private const int IntermediateMin = -32768;
    private const int IntermediateMax = 32767;
    private const int Pass2Shift = 19;
    private const int Pass2Rounding = 1 << (Pass2Shift - 1);
    private const int SampleOffset = 128;
    private const int SampleBias = Pass2Rounding + (SampleOffset << Pass2Shift);
    private const int MaxSample = 255;

    // The entries of Pass1Matrix: the row of output 0, by frequency (0 and 4 have the same one).
    private const int A1 = 32138;
    private const int A2 = 30274;
    private const int A3 = 27246;
    private const int A4 = 23170;
    private const int A5 = 18205;
    private const int A6 = 12540;
    private const int A7 = 6393;

    /// <summary>
    /// The first-pass matrix: entry <c>y × 8 + v</c> is <c>M[y][v]</c> × 2¹⁶ rounded to the nearest integer (vertical frequency
    /// <c>v</c>, output row <c>y</c>). Every row has the absolute sum 173,136.
    /// </summary>
    internal static ReadOnlySpan<int> Pass1Matrix =>
    [
        23170, 32138, 30274, 27246, 23170, 18205, 12540, 6393,
        23170, 27246, 12540, -6393, -23170, -32138, -30274, -18205,
        23170, 18205, -12540, -32138, -23170, 6393, 30274, 27246,
        23170, 6393, -30274, -18205, 23170, 27246, -12540, -32138,
        23170, -6393, -30274, 18205, 23170, -27246, -12540, 32138,
        23170, -18205, -12540, 32138, -23170, -6393, 30274, -27246,
        23170, -27246, 12540, 6393, -23170, 32138, -30274, 18205,
        23170, -32138, 30274, -27246, 23170, -18205, 12540, -6393,
    ];

    /// <summary>
    /// The second-pass matrix, transposed: entry <c>u × 8 + x</c> is <c>M[x][u]</c> × 2¹⁴ rounded to the nearest integer (horizontal
    /// frequency <c>u</c>, output column <c>x</c>). For every <c>x</c> the absolute values over <c>u</c> add up to 43,284.
    /// </summary>
    internal static ReadOnlySpan<int> Pass2Matrix =>
    [
        5793, 5793, 5793, 5793, 5793, 5793, 5793, 5793,
        8035, 6811, 4551, 1598, -1598, -4551, -6811, -8035,
        7568, 3135, -3135, -7568, -7568, -3135, 3135, 7568,
        6811, -1598, -8035, -4551, 4551, 8035, 1598, -6811,
        5793, -5793, -5793, 5793, 5793, -5793, -5793, 5793,
        4551, -8035, 1598, 6811, -6811, -1598, 8035, -4551,
        3135, -7568, 7568, -3135, -3135, 7568, -7568, 3135,
        1598, -4551, 6811, -8035, 8035, -6811, 4551, -1598,
    ];

    /// <summary>
    /// Computes the samples of a block, level-shifted by 128 and clamped to 0 to 255 (T.81 A.3.1), with the widest accelerated path.
    /// </summary>
    /// <param name="coefficients">The 64 dequantized coefficients in natural order (row × 8 + column, the row is the vertical frequency).</param>
    /// <param name="destination">The 64 samples in natural order.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void TransformToSamples(ReadOnlySpan<int> coefficients, Span<byte> destination)
    {
        TransformToSamples(coefficients, destination, SimdLevels.Best);
    }

    /// <summary>Computes the samples of a block like <see cref="TransformToSamples(ReadOnlySpan{int}, Span{byte})"/> with the paths of one <see cref="SimdLevel"/>.</summary>
    /// <param name="coefficients">The 64 dequantized coefficients in natural order.</param>
    /// <param name="destination">The 64 samples in natural order.</param>
    /// <param name="level">The widest vector width to use.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void TransformToSamples(ReadOnlySpan<int> coefficients, Span<byte> destination, SimdLevel level)
    {
        if (destination.Length < BlockLength)
        {
            throw new ArgumentException("The destination holds fewer than 64 samples.", nameof(destination));
        }

        if (level != SimdLevel.Scalar)
        {
            CheckLengths(coefficients, coefficients);
            if (level == SimdLevel.Vector128)
            {
                Samples128(coefficients, destination);
            }
            else
            {
                Samples256(coefficients, destination);
            }

            return;
        }

        Span<int> values = stackalloc int[BlockLength];
        Transform(coefficients, values, SampleBias, level);
        for (int i = 0; i < BlockLength; i++)
        {
            destination[i] = (byte)Math.Clamp(values[i], 0, MaxSample);
        }
    }

    /// <summary>
    /// Computes the level-shifted, clamped sample of a block whose only non-zero coefficient is <paramref name="dc"/>: the value of each
    /// of its 64 samples, identical to what <see cref="TransformToSamples(ReadOnlySpan{int}, Span{byte})"/> gives for that block.
    /// </summary>
    /// <param name="dc">The dequantized DC coefficient.</param>
    /// <returns>The sample, 0 to 255.</returns>
    internal static byte TransformDcOnly(int dc)
    {
        int first = Math.Clamp(dc, -InputLimit, InputLimit) * Pass1Matrix[0];
        int intermediate = Math.Clamp((first + Pass1Rounding) >> Pass1Shift, IntermediateMin, IntermediateMax);
        int second = (intermediate * Pass2Matrix[0]) + SampleBias;
        return (byte)Math.Clamp(second >> Pass2Shift, 0, MaxSample);
    }

    /// <summary>
    /// Computes the inverse DCT without the level shift and without clamping the result, with the widest accelerated path: the signed
    /// values that IEEE 1180-1990 measures.
    /// </summary>
    /// <param name="coefficients">The 64 coefficients in natural order.</param>
    /// <param name="output">The 64 values in natural order.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void Transform(ReadOnlySpan<int> coefficients, Span<int> output)
    {
        Transform(coefficients, output, Pass2Rounding);
    }

    /// <summary>Computes the inverse DCT like <see cref="Transform(ReadOnlySpan{int}, Span{int})"/> with scalar arithmetic.</summary>
    /// <param name="coefficients">The 64 coefficients in natural order.</param>
    /// <param name="output">The 64 values in natural order.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void TransformScalar(ReadOnlySpan<int> coefficients, Span<int> output)
    {
        CheckLengths(coefficients, output);
        Scalar(coefficients, output, Pass2Rounding);
    }

    /// <summary>
    /// Computes the inverse DCT like <see cref="Transform(ReadOnlySpan{int}, Span{int})"/> with 128-bit vectors (two per row). Without
    /// hardware support the vectors are emulated, with the same result.
    /// </summary>
    /// <param name="coefficients">The 64 coefficients in natural order.</param>
    /// <param name="output">The 64 values in natural order.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void TransformVector128(ReadOnlySpan<int> coefficients, Span<int> output)
    {
        CheckLengths(coefficients, output);
        Vectors128(coefficients, output, Pass2Rounding);
    }

    /// <summary>
    /// Computes the inverse DCT like <see cref="Transform(ReadOnlySpan{int}, Span{int})"/> with 256-bit vectors (one per row). Without
    /// hardware support the vectors are emulated, with the same result.
    /// </summary>
    /// <param name="coefficients">The 64 coefficients in natural order.</param>
    /// <param name="output">The 64 values in natural order.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void TransformVector256(ReadOnlySpan<int> coefficients, Span<int> output)
    {
        CheckLengths(coefficients, output);
        Vectors256(coefficients, output, Pass2Rounding);
    }

    /// <summary>Computes the inverse DCT like <see cref="Transform(ReadOnlySpan{int}, Span{int})"/> with the paths of one <see cref="SimdLevel"/>.</summary>
    /// <param name="coefficients">The 64 coefficients in natural order.</param>
    /// <param name="output">The 64 values in natural order.</param>
    /// <param name="level">The widest vector width to use.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void Transform(ReadOnlySpan<int> coefficients, Span<int> output, SimdLevel level)
    {
        Transform(coefficients, output, Pass2Rounding, level);
    }

    private static void Transform(ReadOnlySpan<int> coefficients, Span<int> output, int bias)
    {
        Transform(coefficients, output, bias, SimdLevels.Best);
    }

    private static void Transform(ReadOnlySpan<int> coefficients, Span<int> output, int bias, SimdLevel level)
    {
        CheckLengths(coefficients, output);
        switch (level)
        {
            case SimdLevel.Vector256 or SimdLevel.Vector512:
                Vectors256(coefficients, output, bias);
                break;
            case SimdLevel.Vector128:
                Vectors128(coefficients, output, bias);
                break;
            default:
                Scalar(coefficients, output, bias);
                break;
        }
    }

    private static void CheckLengths(ReadOnlySpan<int> coefficients, ReadOnlySpan<int> output)
    {
        if (coefficients.Length < BlockLength || output.Length < BlockLength)
        {
            throw new ArgumentException("The inverse DCT needs 64 coefficients and room for 64 values.", nameof(coefficients));
        }
    }

    private static void Scalar(ReadOnlySpan<int> coefficients, Span<int> output, int bias)
    {
        ReadOnlySpan<int> pass1 = Pass1Matrix;
        ReadOnlySpan<int> pass2 = Pass2Matrix;
        Span<int> input = stackalloc int[BlockLength];
        Span<int> intermediate = stackalloc int[BlockLength];
        int rows = 0;
        for (int i = 0; i < BlockLength; i++)
        {
            int value = Math.Clamp(coefficients[i], -InputLimit, InputLimit);
            input[i] = value;
            if (value != 0)
            {
                rows |= 1 << (i / Size);
            }
        }

        // First pass, G = M F: every column u of the output row y takes the coefficient rows v that are not all zero.
        for (int y = 0; y < Size; y++)
        {
            for (int u = 0; u < Size; u++)
            {
                int sum = Pass1Rounding;
                for (int v = 0; v < Size; v++)
                {
                    if ((rows & (1 << v)) != 0)
                    {
                        sum += input[(v * Size) + u] * pass1[(y * Size) + v];
                    }
                }

                intermediate[(y * Size) + u] = Math.Clamp(sum >> Pass1Shift, IntermediateMin, IntermediateMax);
            }
        }

        // Second pass, G Mᵀ.
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                int sum = bias;
                for (int u = 0; u < Size; u++)
                {
                    int g = intermediate[(y * Size) + u];
                    if (g != 0)
                    {
                        sum += g * pass2[(u * Size) + x];
                    }
                }

                output[(y * Size) + x] = sum >> Pass2Shift;
            }
        }
    }

    // The vector paths use the symmetry of the matrices: the entries of an even frequency are the same for the outputs y and 7 - y, those of an odd one
    // have opposite signs, so the sums E of the even and O of the odd terms give both outputs, E + O and E - O. The sums are those of Scalar in another
    // order, and 32-bit addition does not depend on the order.
    private static void Vectors128(ReadOnlySpan<int> coefficients, Span<int> output, int bias)
    {
        Span<Vector128<int>> rows = stackalloc Vector128<int>[2 * Size];
        FirstPass128(coefficients, rows, out bool isNarrow);
        SecondPass128(rows, bias, isNarrow);
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i].CopyTo(output.Slice(i * Vector128<int>.Count, Vector128<int>.Count));
        }
    }

    private static void Vectors256(ReadOnlySpan<int> coefficients, Span<int> output, int bias)
    {
        Span<Vector256<int>> rows = stackalloc Vector256<int>[Size];
        FirstPass256(coefficients, rows);
        SecondPass256(rows, bias);
        for (int y = 0; y < Size; y++)
        {
            rows[y].CopyTo(output.Slice(y * Size, Size));
        }
    }

    // The samples of a block: the values of a row are within 16 bits, as the first pass is clamped.
    private static void Samples128(ReadOnlySpan<int> coefficients, Span<byte> destination)
    {
        Span<Vector128<int>> rows = stackalloc Vector128<int>[2 * Size];
        FirstPass128(coefficients, rows, out bool isNarrow);
        SecondPass128(rows, SampleBias, isNarrow);
        for (int y = 0; y < Size; y += 2)
        {
            Vector128<ushort> first = Vector128.Max(Vector128.Narrow(rows[2 * y], rows[(2 * y) + 1]), Vector128<short>.Zero).AsUInt16();
            Vector128<ushort> second = Vector128.Max(Vector128.Narrow(rows[(2 * y) + 2], rows[(2 * y) + 3]), Vector128<short>.Zero).AsUInt16();
            Vector128.NarrowWithSaturation(first, second).CopyTo(destination.Slice(y * Size, 2 * Size));
        }
    }

    private static void Samples256(ReadOnlySpan<int> coefficients, Span<byte> destination)
    {
        Span<Vector256<int>> rows = stackalloc Vector256<int>[Size];
        FirstPass256(coefficients, rows);
        SecondPass256(rows, SampleBias);
        for (int y = 0; y < Size; y += 4)
        {
            Vector256<ushort> first = Vector256.Max(Vector256.Narrow(rows[y], rows[y + 1]), Vector256<short>.Zero).AsUInt16();
            Vector256<ushort> second = Vector256.Max(Vector256.Narrow(rows[y + 2], rows[y + 3]), Vector256<short>.Zero).AsUInt16();
            Vector256.NarrowWithSaturation(first, second).CopyTo(destination.Slice(y * Size, 4 * Size));
        }
    }

    // G = M F for the left and the right four columns, rows[2 y] and rows[2 y + 1]. The right half is skipped, and the block is narrow, when its
    // coefficients are all zero, which gives G = 0.
    private static void FirstPass128(ReadOnlySpan<int> coefficients, Span<Vector128<int>> rows, out bool isNarrow)
    {
        ref int source = ref MemoryMarshal.GetReference(coefficients[..BlockLength]);
        var inputMin = Vector128.Create(-InputLimit);
        var inputMax = Vector128.Create(InputLimit);
        isNarrow = false;
        for (int half = 0; half < 2; half++)
        {
            nuint at = (nuint)half * 4;
            var r0 = Vector128.LoadUnsafe(ref source, at);
            var r1 = Vector128.LoadUnsafe(ref source, at + 8);
            var r2 = Vector128.LoadUnsafe(ref source, at + 16);
            var r3 = Vector128.LoadUnsafe(ref source, at + 24);
            var r4 = Vector128.LoadUnsafe(ref source, at + 32);
            var r5 = Vector128.LoadUnsafe(ref source, at + 40);
            var r6 = Vector128.LoadUnsafe(ref source, at + 48);
            var r7 = Vector128.LoadUnsafe(ref source, at + 56);
            if (half == 1 && (r0 | r1 | r2 | r3 | r4 | r5 | r6 | r7) == Vector128<int>.Zero)
            {
                isNarrow = true;
                for (int y = 0; y < Size; y++)
                {
                    rows[(2 * y) + 1] = default;
                }

                return;
            }

            r0 = Vector128.Min(Vector128.Max(r0, inputMin), inputMax);
            r1 = Vector128.Min(Vector128.Max(r1, inputMin), inputMax);
            r2 = Vector128.Min(Vector128.Max(r2, inputMin), inputMax);
            r3 = Vector128.Min(Vector128.Max(r3, inputMin), inputMax);
            r4 = Vector128.Min(Vector128.Max(r4, inputMin), inputMax);
            r5 = Vector128.Min(Vector128.Max(r5, inputMin), inputMax);
            r6 = Vector128.Min(Vector128.Max(r6, inputMin), inputMax);
            r7 = Vector128.Min(Vector128.Max(r7, inputMin), inputMax);

            Vector128<int> sum = ((r0 + r4) * A4) + Vector128.Create(Pass1Rounding);
            Vector128<int> difference = ((r0 - r4) * A4) + Vector128.Create(Pass1Rounding);
            Vector128<int> outer = (r2 * A2) + (r6 * A6);
            Vector128<int> inner = (r2 * A6) - (r6 * A2);
            Store(rows, half, 0, sum + outer, (r1 * A1) + (r3 * A3) + (r5 * A5) + (r7 * A7));
            Store(rows, half, 1, difference + inner, (r1 * A3) - (r3 * A7) - (r5 * A1) - (r7 * A5));
            Store(rows, half, 2, difference - inner, (r1 * A5) - (r3 * A1) + (r5 * A7) + (r7 * A3));
            Store(rows, half, 3, sum - outer, (r1 * A7) - (r3 * A5) + (r5 * A3) - (r7 * A1));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Store(Span<Vector128<int>> rows, int half, int y, Vector128<int> even, Vector128<int> odd)
        {
            rows[(2 * y) + half] = Intermediate(even + odd);
            rows[(2 * (Size - 1 - y)) + half] = Intermediate(even - odd);
        }
    }

    // G Mᵀ row by row, in place: E and O for the outputs 0 to 3, whose mirror images are the outputs 7 to 4.
    private static void SecondPass128(Span<Vector128<int>> rows, int bias, bool isNarrow)
    {
        ReadOnlySpan<int> matrix = Pass2Matrix;
        var m0 = Vector128.Create(matrix.Slice(0, 4));
        var m1 = Vector128.Create(matrix.Slice(8, 4));
        var m2 = Vector128.Create(matrix.Slice(16, 4));
        var m3 = Vector128.Create(matrix.Slice(24, 4));
        var m4 = Vector128.Create(matrix.Slice(32, 4));
        var m5 = Vector128.Create(matrix.Slice(40, 4));
        var m6 = Vector128.Create(matrix.Slice(48, 4));
        var m7 = Vector128.Create(matrix.Slice(56, 4));
        var start = Vector128.Create(bias);
        for (int i = 0; i < 2 * Size; i += 2)
        {
            Vector128<int> low = rows[i];
            Vector128<int> even = start + (Vector128.Shuffle(low, Vector128.Create(0)) * m0) + (Vector128.Shuffle(low, Vector128.Create(2)) * m2);
            Vector128<int> odd = (Vector128.Shuffle(low, Vector128.Create(1)) * m1) + (Vector128.Shuffle(low, Vector128.Create(3)) * m3);
            if (!isNarrow)
            {
                Vector128<int> high = rows[i + 1];
                even += (Vector128.Shuffle(high, Vector128.Create(0)) * m4) + (Vector128.Shuffle(high, Vector128.Create(2)) * m6);
                odd += (Vector128.Shuffle(high, Vector128.Create(1)) * m5) + (Vector128.Shuffle(high, Vector128.Create(3)) * m7);
            }

            rows[i] = Vector128.ShiftRightArithmetic(even + odd, Pass2Shift);
            rows[i + 1] = Vector128.ShiftRightArithmetic(Vector128.Shuffle(even - odd, Vector128.Create(3, 2, 1, 0)), Pass2Shift);
        }
    }

    private static void FirstPass256(ReadOnlySpan<int> coefficients, Span<Vector256<int>> rows)
    {
        ref int source = ref MemoryMarshal.GetReference(coefficients[..BlockLength]);
        var inputMin = Vector256.Create(-InputLimit);
        var inputMax = Vector256.Create(InputLimit);
        var r0 = Vector256.Min(Vector256.Max(Vector256.LoadUnsafe(ref source, 0), inputMin), inputMax);
        var r1 = Vector256.Min(Vector256.Max(Vector256.LoadUnsafe(ref source, 8), inputMin), inputMax);
        var r2 = Vector256.Min(Vector256.Max(Vector256.LoadUnsafe(ref source, 16), inputMin), inputMax);
        var r3 = Vector256.Min(Vector256.Max(Vector256.LoadUnsafe(ref source, 24), inputMin), inputMax);
        var r4 = Vector256.Min(Vector256.Max(Vector256.LoadUnsafe(ref source, 32), inputMin), inputMax);
        var r5 = Vector256.Min(Vector256.Max(Vector256.LoadUnsafe(ref source, 40), inputMin), inputMax);
        var r6 = Vector256.Min(Vector256.Max(Vector256.LoadUnsafe(ref source, 48), inputMin), inputMax);
        var r7 = Vector256.Min(Vector256.Max(Vector256.LoadUnsafe(ref source, 56), inputMin), inputMax);

        Vector256<int> sum = ((r0 + r4) * A4) + Vector256.Create(Pass1Rounding);
        Vector256<int> difference = ((r0 - r4) * A4) + Vector256.Create(Pass1Rounding);
        Vector256<int> outer = (r2 * A2) + (r6 * A6);
        Vector256<int> inner = (r2 * A6) - (r6 * A2);
        Store(rows, 0, sum + outer, (r1 * A1) + (r3 * A3) + (r5 * A5) + (r7 * A7));
        Store(rows, 1, difference + inner, (r1 * A3) - (r3 * A7) - (r5 * A1) - (r7 * A5));
        Store(rows, 2, difference - inner, (r1 * A5) - (r3 * A1) + (r5 * A7) + (r7 * A3));
        Store(rows, 3, sum - outer, (r1 * A7) - (r3 * A5) + (r5 * A3) - (r7 * A1));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Store(Span<Vector256<int>> rows, int y, Vector256<int> even, Vector256<int> odd)
        {
            rows[y] = Intermediate(even + odd);
            rows[Size - 1 - y] = Intermediate(even - odd);
        }
    }

    // Two rows at a time: a 128-bit lane is E or O of one of them.
    private static void SecondPass256(Span<Vector256<int>> rows, int bias)
    {
        ReadOnlySpan<int> matrix = Pass2Matrix;
        Vector256<int> m0 = Twice(matrix, 0);
        Vector256<int> m1 = Twice(matrix, 1);
        Vector256<int> m2 = Twice(matrix, 2);
        Vector256<int> m3 = Twice(matrix, 3);
        Vector256<int> m4 = Twice(matrix, 4);
        Vector256<int> m5 = Twice(matrix, 5);
        Vector256<int> m6 = Twice(matrix, 6);
        Vector256<int> m7 = Twice(matrix, 7);
        var start = Vector256.Create(bias);
        for (int y = 0; y < Size; y += 2)
        {
            var low = Vector256.Create(rows[y].GetLower(), rows[y + 1].GetLower());
            var high = Vector256.Create(rows[y].GetUpper(), rows[y + 1].GetUpper());
            Vector256<int> even = start
                + (Vector256.Shuffle(low, Vector256.Create(0, 0, 0, 0, 4, 4, 4, 4)) * m0)
                + (Vector256.Shuffle(low, Vector256.Create(2, 2, 2, 2, 6, 6, 6, 6)) * m2)
                + (Vector256.Shuffle(high, Vector256.Create(0, 0, 0, 0, 4, 4, 4, 4)) * m4)
                + (Vector256.Shuffle(high, Vector256.Create(2, 2, 2, 2, 6, 6, 6, 6)) * m6);
            Vector256<int> odd = (Vector256.Shuffle(low, Vector256.Create(1, 1, 1, 1, 5, 5, 5, 5)) * m1)
                + (Vector256.Shuffle(low, Vector256.Create(3, 3, 3, 3, 7, 7, 7, 7)) * m3)
                + (Vector256.Shuffle(high, Vector256.Create(1, 1, 1, 1, 5, 5, 5, 5)) * m5)
                + (Vector256.Shuffle(high, Vector256.Create(3, 3, 3, 3, 7, 7, 7, 7)) * m7);
            var left = Vector256.ShiftRightArithmetic(even + odd, Pass2Shift);
            var right = Vector256.ShiftRightArithmetic(Vector256.Shuffle(even - odd, Vector256.Create(3, 2, 1, 0, 7, 6, 5, 4)), Pass2Shift);
            rows[y] = Vector256.Create(left.GetLower(), right.GetLower());
            rows[y + 1] = Vector256.Create(left.GetUpper(), right.GetUpper());
        }

        static Vector256<int> Twice(ReadOnlySpan<int> matrix, int frequency)
        {
            return Vector256.Create(Vector128.Create(matrix.Slice(frequency * Size, 4)));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Intermediate(Vector128<int> sum)
    {
        return Vector128.Min(Vector128.Max(Vector128.ShiftRightArithmetic(sum, Pass1Shift), Vector128.Create(IntermediateMin)), Vector128.Create(IntermediateMax));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> Intermediate(Vector256<int> sum)
    {
        return Vector256.Min(Vector256.Max(Vector256.ShiftRightArithmetic(sum, Pass1Shift), Vector256.Create(IntermediateMin)), Vector256.Create(IntermediateMax));
    }
}
