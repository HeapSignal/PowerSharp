// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>
/// The inverse transforms of AV1 (specification, section 7.13), four rows or columns at a time. The vectors have a fallback in the runtime
/// that gives the same values where the processor has none.
/// </summary>
internal static class Av1InverseTransform
{
    internal const int DctDct = 0;
    internal const int Identity = 9;
    internal const int VerticalDct = 10;

    /// <summary>The kind of the transform of columns by transform type: 0 DCT, 1 ADST, 2 flipped ADST, 3 identity.</summary>
    private static ReadOnlySpan<byte> ColumnKinds => [0, 1, 0, 1, 2, 0, 2, 1, 2, 3, 0, 3, 1, 3, 2, 3];

    /// <summary>The kind of the transform of rows by transform type.</summary>
    private static ReadOnlySpan<byte> RowKinds => [0, 0, 1, 1, 0, 2, 2, 2, 1, 3, 3, 0, 3, 1, 3, 2];

    private static ReadOnlySpan<byte> Reversed6 =>
    [
        0, 32, 16, 48, 8, 40, 24, 56, 4, 36, 20, 52, 12, 44, 28, 60, 2, 34, 18, 50, 10, 42, 26, 58, 6, 38, 22, 54, 14, 46, 30, 62,
        1, 33, 17, 49, 9, 41, 25, 57, 5, 37, 21, 53, 13, 45, 29, 61, 3, 35, 19, 51, 11, 43, 27, 59, 7, 39, 23, 55, 15, 47, 31, 63,
    ];

    /// <summary>Transforms a block and adds it to the samples.</summary>
    /// <param name="coefficients">The dequantized coefficients, column after column; a column has as many values as the block has rows, at most 32.</param>
    /// <param name="usedColumns">The columns that hold values that are not 0; the rest is 0.</param>
    /// <param name="usedRows">The rows that hold values that are not 0.</param>
    /// <param name="transform">The transform size.</param>
    /// <param name="type">The transform type.</param>
    /// <param name="lossless">Whether the Walsh-Hadamard transform is used.</param>
    /// <param name="samples">The samples, from the first one of the block.</param>
    /// <param name="stride">The samples of a row of the plane.</param>
    /// <param name="bitDepth">The bits of a sample.</param>
    internal static void Add(
        ReadOnlySpan<int> coefficients,
        int usedColumns,
        int usedRows,
        int transform,
        int type,
        bool lossless,
        Span<ushort> samples,
        int stride,
        int bitDepth)
    {
        int widthLog2 = Av1Sizes.TxWidthLog2[transform];
        int heightLog2 = Av1Sizes.TxHeightLog2[transform];
        int width = 1 << widthLog2;
        int height = 1 << heightLog2;
        int rowShift = lossless ? 0 : Av1Tables.TransformRowShift[transform];
        int columnRange = Math.Max(bitDepth + 6, 16);
        bool halfRatio = Math.Abs(widthLog2 - heightLog2) == 1;
        if (type == DctDct && !lossless && usedColumns == 1 && usedRows == 1)
        {
            AddConstant(coefficients[0], halfRatio, rowShift, columnRange, samples, stride, width, height, bitDepth);
            return;
        }

        int rowKind = RowKinds[type];
        int columnKind = ColumnKinds[type];
        int columnLength = Math.Min(height, 32);
        Span<Vector128<int>> t = stackalloc Vector128<int>[64];
        Span<int> residual = stackalloc int[width * height];
        var least = Vector128.Create(-(1 << (bitDepth + 7)));
        var most = Vector128.Create((1 << (bitDepth + 7)) - 1);
        var columnLeast = Vector128.Create(-(1 << (columnRange - 1)));
        var columnMost = Vector128.Create((1 << (columnRange - 1)) - 1);
        var rounding = Vector128.Create((1 << rowShift) >> 1);
        for (int row = 0; row < height; row += 4)
        {
            Span<int> target = residual.Slice(row * width, 4 * width);
            if (row >= usedRows)
            {
                target.Clear();
                continue;
            }

            for (int column = 0; column < width; column++)
            {
                Vector128<int> value = column < usedColumns
                    ? Vector128.Create(coefficients.Slice((column * columnLength) + row, 4))
                    : Vector128<int>.Zero;
                t[column] = halfRatio ? Round12(value * 2896) : value;
            }

            Transform(t, widthLog2, rowKind, lossless, 2, least, most);
            for (int column = 0; column < width; column += 4)
            {
                Vector128<int> a = Clamp((t[column] + rounding) >> rowShift, columnLeast, columnMost);
                Vector128<int> b = Clamp((t[column + 1] + rounding) >> rowShift, columnLeast, columnMost);
                Vector128<int> c = Clamp((t[column + 2] + rounding) >> rowShift, columnLeast, columnMost);
                Vector128<int> d = Clamp((t[column + 3] + rounding) >> rowShift, columnLeast, columnMost);
                Transpose(ref a, ref b, ref c, ref d);
                a.CopyTo(target[column..]);
                b.CopyTo(target[(width + column)..]);
                c.CopyTo(target[((2 * width) + column)..]);
                d.CopyTo(target[((3 * width) + column)..]);
            }
        }

        var peak = Vector128.Create((1 << bitDepth) - 1);
        int columnShift = lossless ? 0 : 4;
        rounding = Vector128.Create((1 << columnShift) >> 1);
        for (int column = 0; column < width; column += 4)
        {
            for (int row = 0; row < height; row++)
            {
                t[row] = Vector128.Create(residual.Slice((row * width) + column, 4));
            }

            Transform(t, heightLog2, columnKind, lossless, 0, columnLeast, columnMost);
            int x = rowKind == 2 ? width - 4 - column : column;
            for (int row = 0; row < height; row++)
            {
                Vector128<int> change = (t[columnKind == 2 ? height - 1 - row : row] + rounding) >> columnShift;
                if (rowKind == 2)
                {
                    change = Vector128.Shuffle(change, Vector128.Create(3, 2, 1, 0));
                }

                Store(samples.Slice((row * stride) + x, 4), change, peak);
            }
        }
    }

    private static void AddConstant(int value, bool halfRatio, int rowShift, int columnRange, Span<ushort> samples, int stride, int width, int height, int bitDepth)
    {
        value = halfRatio ? ((value * 2896) + 2048) >> 12 : value;
        value = ((value * 2896) + 2048) >> 12;
        value = (value + ((1 << rowShift) >> 1)) >> rowShift;
        value = Math.Clamp(value, -(1 << (columnRange - 1)), (1 << (columnRange - 1)) - 1);
        value = ((value * 2896) + 2048) >> 12;
        var change = Vector128.Create((value + 8) >> 4);
        var peak = Vector128.Create((1 << bitDepth) - 1);
        for (int row = 0; row < height; row++)
        {
            for (int column = 0; column < width; column += 4)
            {
                Store(samples.Slice((row * stride) + column, 4), change, peak);
            }
        }
    }

    private static void Store(Span<ushort> samples, Vector128<int> change, Vector128<int> peak)
    {
        ref ulong four = ref MemoryMarshal.Cast<ushort, ulong>(samples)[0];
        Vector128<int> old = Vector128.WidenLower(Vector128.CreateScalarUnsafe(four).AsUInt16()).AsInt32();
        Vector128<int> sum = Clamp(old + change, Vector128<int>.Zero, peak);
        four = Vector128.Narrow(sum.AsUInt32(), sum.AsUInt32()).AsUInt64().ToScalar();
    }

    private static Vector128<int> Clamp(Vector128<int> value, Vector128<int> least, Vector128<int> most)
    {
        return Vector128.Min(Vector128.Max(value, least), most);
    }

    private static Vector128<int> Round12(Vector128<int> value)
    {
        return (value + Vector128.Create(2048)) >> 12;
    }

    private static void Transpose(ref Vector128<int> a, ref Vector128<int> b, ref Vector128<int> c, ref Vector128<int> d)
    {
        Vector128<int> ab0 = Interleave(a, b, lower: true);
        Vector128<int> ab1 = Interleave(a, b, lower: false);
        Vector128<int> cd0 = Interleave(c, d, lower: true);
        Vector128<int> cd1 = Interleave(c, d, lower: false);
        a = Vector128.Create(ab0.GetLower(), cd0.GetLower());
        b = Vector128.Create(ab0.GetUpper(), cd0.GetUpper());
        c = Vector128.Create(ab1.GetLower(), cd1.GetLower());
        d = Vector128.Create(ab1.GetUpper(), cd1.GetUpper());
    }

    /// <summary>a0 b0 a1 b1 of the lower halves or a2 b2 a3 b3 of the upper ones.</summary>
    private static Vector128<int> Interleave(Vector128<int> a, Vector128<int> b, bool lower)
    {
        return lower
            ? Vector128.Create(a.GetElement(0), b.GetElement(0), a.GetElement(1), b.GetElement(1))
            : Vector128.Create(a.GetElement(2), b.GetElement(2), a.GetElement(3), b.GetElement(3));
    }

    private static void Transform(Span<Vector128<int>> t, int log2, int kind, bool lossless, int walshShift, Vector128<int> least, Vector128<int> most)
    {
        if (lossless)
        {
            WalshHadamard(t, walshShift);
            return;
        }

        switch (kind)
        {
            case 0:
                Dct(t, log2, least, most);
                break;
            case 3:
                ScaleIdentity(t, log2);
                break;
            default:
                if (log2 == 2)
                {
                    Adst4(t);
                }
                else if (log2 == 3)
                {
                    Adst8(t, least, most);
                }
                else
                {
                    Adst16(t, least, most);
                }

                break;
        }
    }

    private static int Cos128(int angle)
    {
        int turn = angle & 255;
        return turn switch
        {
            <= 64 => Av1Tables.Cos128Lookup[turn],
            <= 128 => -Av1Tables.Cos128Lookup[128 - turn],
            <= 192 => -Av1Tables.Cos128Lookup[turn - 128],
            _ => Av1Tables.Cos128Lookup[256 - turn],
        };
    }

    /// <summary>The butterfly rotation B(a, b, angle, flip).</summary>
    private static void Rotate(Span<Vector128<int>> t, int a, int b, int angle, bool flip)
    {
        int cosine = Cos128(angle);
        int sine = Cos128(angle - 64);
        Vector128<int> left = t[a];
        Vector128<int> right = t[b];
        Vector128<int> x = Round12((left * cosine) - (right * sine));
        Vector128<int> y = Round12((left * sine) + (right * cosine));
        t[a] = flip ? y : x;
        t[b] = flip ? x : y;
    }

    /// <summary>The Hadamard rotation H(a, b, flip).</summary>
    private static void AddSubtract(Span<Vector128<int>> t, int a, int b, bool flip, Vector128<int> least, Vector128<int> most)
    {
        if (flip)
        {
            (a, b) = (b, a);
        }

        Vector128<int> x = t[a];
        Vector128<int> y = t[b];
        t[a] = Clamp(x + y, least, most);
        t[b] = Clamp(x - y, least, most);
    }

    private static int Reverse(int bits, int value)
    {
        return Reversed6[value] >> (6 - bits);
    }

    // Section 7.13.2.3, step by step.
    private static void Dct(Span<Vector128<int>> t, int n, Vector128<int> least, Vector128<int> most)
    {
        for (int i = 0; i < 1 << n; i++)
        {
            int other = Reverse(n, i);
            if (i < other)
            {
                (t[i], t[other]) = (t[other], t[i]);
            }
        }

        if (n == 6)
        {
            for (int i = 0; i < 16; i++)
            {
                Rotate(t, 32 + i, 63 - i, 63 - (4 * Reverse(4, i)), false);
            }
        }

        if (n >= 5)
        {
            for (int i = 0; i < 8; i++)
            {
                Rotate(t, 16 + i, 31 - i, 6 + (Reverse(3, 7 - i) << 3), false);
            }
        }

        if (n == 6)
        {
            for (int i = 0; i < 16; i++)
            {
                AddSubtract(t, 32 + (i * 2), 33 + (i * 2), (i & 1) != 0, least, most);
            }
        }

        if (n >= 4)
        {
            for (int i = 0; i < 4; i++)
            {
                Rotate(t, 8 + i, 15 - i, 12 + (Reverse(2, 3 - i) << 4), false);
            }
        }

        if (n >= 5)
        {
            for (int i = 0; i < 8; i++)
            {
                AddSubtract(t, 16 + (2 * i), 17 + (2 * i), (i & 1) != 0, least, most);
            }
        }

        if (n == 6)
        {
            for (int i = 0; i < 4; i++)
            {
                for (int j = 0; j < 2; j++)
                {
                    Rotate(t, 62 - (i * 4) - j, 33 + (i * 4) + j, 60 - (16 * Reverse(2, i)) + (64 * j), true);
                }
            }
        }

        if (n >= 3)
        {
            Rotate(t, 4, 7, 56, false);
            Rotate(t, 5, 6, 24, false);
        }

        if (n >= 4)
        {
            for (int i = 0; i < 4; i++)
            {
                AddSubtract(t, 8 + (2 * i), 9 + (2 * i), (i & 1) != 0, least, most);
            }
        }

        if (n >= 5)
        {
            for (int i = 0; i < 2; i++)
            {
                for (int j = 0; j < 2; j++)
                {
                    Rotate(t, 30 - (4 * i) - j, 17 + (4 * i) + j, 24 + (j << 6) + ((1 - i) << 5), true);
                }
            }
        }

        if (n == 6)
        {
            for (int i = 0; i < 8; i++)
            {
                for (int j = 0; j < 2; j++)
                {
                    AddSubtract(t, 32 + (i * 4) + j, 35 + (i * 4) - j, (i & 1) != 0, least, most);
                }
            }
        }

        Rotate(t, 0, 1, 32, true);
        Rotate(t, 2, 3, 48, false);
        if (n >= 3)
        {
            AddSubtract(t, 4, 5, false, least, most);
            AddSubtract(t, 6, 7, true, least, most);
        }

        if (n >= 4)
        {
            Rotate(t, 14, 9, 48, true);
            Rotate(t, 13, 10, 112, true);
        }

        if (n >= 5)
        {
            for (int i = 0; i < 4; i++)
            {
                for (int j = 0; j < 2; j++)
                {
                    AddSubtract(t, 16 + (4 * i) + j, 19 + (4 * i) - j, (i & 1) != 0, least, most);
                }
            }
        }

        if (n == 6)
        {
            for (int i = 0; i < 2; i++)
            {
                for (int j = 0; j < 4; j++)
                {
                    Rotate(t, 61 - (i * 8) - j, 34 + (i * 8) + j, 56 - (i * 32) + ((j >> 1) * 64), true);
                }
            }
        }

        AddSubtract(t, 0, 3, false, least, most);
        AddSubtract(t, 1, 2, false, least, most);
        if (n >= 3)
        {
            Rotate(t, 6, 5, 32, true);
        }

        if (n >= 4)
        {
            for (int i = 0; i < 2; i++)
            {
                for (int j = 0; j < 2; j++)
                {
                    AddSubtract(t, 8 + (4 * i) + j, 11 + (4 * i) - j, i != 0, least, most);
                }
            }
        }

        if (n >= 5)
        {
            for (int i = 0; i < 4; i++)
            {
                Rotate(t, 29 - i, 18 + i, 48 + ((i >> 1) * 64), true);
            }
        }

        if (n == 6)
        {
            for (int i = 0; i < 4; i++)
            {
                for (int j = 0; j < 4; j++)
                {
                    AddSubtract(t, 32 + (8 * i) + j, 39 + (8 * i) - j, (i & 1) != 0, least, most);
                }
            }
        }

        if (n >= 3)
        {
            for (int i = 0; i < 4; i++)
            {
                AddSubtract(t, i, 7 - i, false, least, most);
            }
        }

        if (n >= 4)
        {
            Rotate(t, 13, 10, 32, true);
            Rotate(t, 12, 11, 32, true);
        }

        if (n >= 5)
        {
            for (int i = 0; i < 2; i++)
            {
                for (int j = 0; j < 4; j++)
                {
                    AddSubtract(t, 16 + (i * 8) + j, 23 + (i * 8) - j, i != 0, least, most);
                }
            }
        }

        if (n == 6)
        {
            for (int i = 0; i < 8; i++)
            {
                Rotate(t, 59 - i, 36 + i, i < 4 ? 48 : 112, true);
            }
        }

        if (n >= 4)
        {
            for (int i = 0; i < 8; i++)
            {
                AddSubtract(t, i, 15 - i, false, least, most);
            }
        }

        if (n >= 5)
        {
            for (int i = 0; i < 4; i++)
            {
                Rotate(t, 27 - i, 20 + i, 32, true);
            }
        }

        if (n == 6)
        {
            for (int i = 0; i < 8; i++)
            {
                AddSubtract(t, 32 + i, 47 - i, false, least, most);
                AddSubtract(t, 48 + i, 63 - i, true, least, most);
            }
        }

        if (n >= 5)
        {
            for (int i = 0; i < 16; i++)
            {
                AddSubtract(t, i, 31 - i, false, least, most);
            }
        }

        if (n == 6)
        {
            for (int i = 0; i < 8; i++)
            {
                Rotate(t, 55 - i, 40 + i, 32, true);
            }

            for (int i = 0; i < 32; i++)
            {
                AddSubtract(t, i, 63 - i, false, least, most);
            }
        }
    }

    // Section 7.13.2.6.
    private static void Adst4(Span<Vector128<int>> t)
    {
        const int Sin1 = 1321;
        const int Sin2 = 2482;
        const int Sin3 = 3344;
        const int Sin4 = 3803;
        Vector128<int> s0 = (t[0] * Sin1) + (t[2] * Sin4) + (t[3] * Sin2);
        Vector128<int> s1 = (t[0] * Sin2) - (t[2] * Sin1) - (t[3] * Sin4);
        Vector128<int> s2 = (t[0] - t[2] + t[3]) * Sin3;
        Vector128<int> s3 = t[1] * Sin3;
        t[0] = Round12(s0 + s3);
        t[1] = Round12(s1 + s3);
        t[2] = Round12(s2);
        t[3] = Round12(s0 + s1 - s3);
    }

    // Section 7.13.2.4.
    private static void PermuteAdstInput(Span<Vector128<int>> t, int length)
    {
        Span<Vector128<int>> copy = stackalloc Vector128<int>[16];
        t[..length].CopyTo(copy);
        for (int i = 0; i < length; i++)
        {
            t[i] = copy[(i & 1) != 0 ? i - 1 : length - i - 1];
        }
    }

    // Section 7.13.2.5.
    private static void PermuteAdstOutput(Span<Vector128<int>> t, int log2)
    {
        Span<Vector128<int>> copy = stackalloc Vector128<int>[16];
        t[..(1 << log2)].CopyTo(copy);
        for (int i = 0; i < 1 << log2; i++)
        {
            int gray = i ^ (i >> 1);
            int index = Reverse(4, gray) >> (4 - log2);
            t[i] = (i & 1) != 0 ? -copy[index] : copy[index];
        }
    }

    // Section 7.13.2.7.
    private static void Adst8(Span<Vector128<int>> t, Vector128<int> least, Vector128<int> most)
    {
        PermuteAdstInput(t, 8);
        for (int i = 0; i < 4; i++)
        {
            Rotate(t, 2 * i, (2 * i) + 1, 60 - (16 * i), true);
        }

        for (int i = 0; i < 4; i++)
        {
            AddSubtract(t, i, 4 + i, false, least, most);
        }

        Rotate(t, 4, 5, 48, true);
        Rotate(t, 7, 6, 16, true);
        for (int i = 0; i < 2; i++)
        {
            AddSubtract(t, i, 2 + i, false, least, most);
            AddSubtract(t, 4 + i, 6 + i, false, least, most);
        }

        Rotate(t, 2, 3, 32, true);
        Rotate(t, 6, 7, 32, true);
        PermuteAdstOutput(t, 3);
    }

    // Section 7.13.2.8.
    private static void Adst16(Span<Vector128<int>> t, Vector128<int> least, Vector128<int> most)
    {
        PermuteAdstInput(t, 16);
        for (int i = 0; i < 8; i++)
        {
            Rotate(t, 2 * i, (2 * i) + 1, 62 - (8 * i), true);
        }

        for (int i = 0; i < 8; i++)
        {
            AddSubtract(t, i, 8 + i, false, least, most);
        }

        for (int i = 0; i < 2; i++)
        {
            Rotate(t, 8 + (2 * i), 9 + (2 * i), 56 - (32 * i), true);
            Rotate(t, 13 + (2 * i), 12 + (2 * i), 8 + (32 * i), true);
        }

        for (int i = 0; i < 4; i++)
        {
            AddSubtract(t, i, 4 + i, false, least, most);
            AddSubtract(t, 8 + i, 12 + i, false, least, most);
        }

        for (int j = 0; j < 2; j++)
        {
            Rotate(t, 4 + (8 * j), 5 + (8 * j), 48, true);
            Rotate(t, 7 + (8 * j), 6 + (8 * j), 16, true);
        }

        for (int i = 0; i < 2; i++)
        {
            for (int j = 0; j < 4; j++)
            {
                AddSubtract(t, (4 * j) + i, 2 + (4 * j) + i, false, least, most);
            }
        }

        for (int i = 0; i < 4; i++)
        {
            Rotate(t, 2 + (4 * i), 3 + (4 * i), 32, true);
        }

        PermuteAdstOutput(t, 4);
    }

    // Section 7.13.2.10.
    private static void WalshHadamard(Span<Vector128<int>> t, int shift)
    {
        Vector128<int> a = t[0] >> shift;
        Vector128<int> c = t[1] >> shift;
        Vector128<int> d = t[2] >> shift;
        Vector128<int> b = t[3] >> shift;
        a += c;
        d -= b;
        Vector128<int> e = (a - d) >> 1;
        b = e - b;
        c = e - c;
        t[0] = a - b;
        t[1] = b;
        t[2] = c;
        t[3] = d + c;
    }

    // Sections 7.13.2.11 to 7.13.2.14. The factors 5793 and 11586 are split so that 12-bit samples stay within 32 bits.
    private static void ScaleIdentity(Span<Vector128<int>> t, int log2)
    {
        for (int i = 0; i < 1 << log2; i++)
        {
            t[i] = log2 switch
            {
                2 => t[i] + Round12(t[i] * 1697),
                3 => t[i] << 1,
                4 => (t[i] << 1) + Round12(t[i] * 3394),
                _ => t[i] << 2,
            };
        }
    }
}
