// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <summary>The two levels of the transform of ITU-T T.832 clause 9.9 undone for one macroblock of sixteen by sixteen samples, without the overlap filters; every step can be reversed exactly.</summary>
internal static class JpegXrForwardTransform
{
    private static ReadOnlySpan<byte> Permutation => [0, 8, 4, 13, 2, 15, 3, 14, 1, 12, 5, 9, 7, 11, 6, 10];

    /// <summary>Transforms the sixteen blocks, then their first values.</summary>
    /// <param name="samples">Sixteen rows of sixteen values.</param>
    internal static void Transform(Span<int> samples)
    {
        for (int y = 0; y < 256; y += 64)
        {
            for (int x = 0; x < 16; x += 4)
            {
                Transform4x4(samples[(y + x)..], 1, 16);
            }
        }

        Transform4x4(samples, 4, 64);
    }

    // ICT4x4( ) of table 160 undone.
    private static void Transform4x4(Span<int> samples, int right, int down)
    {
        Span<int> c = stackalloc int[16];
        for (int i = 0; i < 16; i++)
        {
            c[i] = samples[((i >> 2) * down) + ((i & 3) * right)];
        }

        Hadamard(ref c[4], ref c[7], ref c[8], ref c[11], 0);
        Hadamard(ref c[1], ref c[2], ref c[13], ref c[14], 0);
        Hadamard(ref c[5], ref c[6], ref c[9], ref c[10], 0);
        Hadamard(ref c[0], ref c[3], ref c[12], ref c[15], 0);
        OddOdd(ref c[10], ref c[11], ref c[14], ref c[15]);
        Odd(ref c[8], ref c[12], ref c[9], ref c[13]);
        Odd(ref c[2], ref c[3], ref c[6], ref c[7]);
        Hadamard(ref c[0], ref c[1], ref c[4], ref c[5], 1);
        for (int i = 0; i < 16; i++)
        {
            samples[((i >> 2) * down) + ((i & 3) * right)] = c[Permutation[i]];
        }
    }

    // T2x2h( ) of table 161, which is its own inverse.
    private static void Hadamard(ref int a, ref int b, ref int c, ref int d, int round)
    {
        a += d;
        b -= c;
        int half = (a - b + round) >> 1;
        (c, d) = (half - d, half - c);
        a -= d;
        b += c;
    }

    // InvTodd( ) undone.
    private static void Odd(ref int a, ref int b, ref int c, ref int d)
    {
        a += d;
        b -= c;
        d = ((a + 1) >> 1) - d;
        c += (b + 1) >> 1;
        d -= ((3 * c) + 4) >> 3;
        c += ((3 * d) + 4) >> 3;
        b -= ((3 * a) + 4) >> 3;
        a += ((3 * b) + 4) >> 3;
        c -= (a + 1) >> 1;
        d += b >> 1;
        a += c;
        b -= d;
    }

    // InvToddodd( ) undone.
    private static void OddOdd(ref int a, ref int b, ref int c, ref int d)
    {
        b = -b;
        c = -c;
        d += a;
        c -= b;
        int first = d >> 1;
        int second = c >> 1;
        a -= first;
        b += second;
        a += ((b * 3) + 4) >> 3;
        b -= ((a * 3) + 3) >> 2;
        a += ((b * 3) + 3) >> 3;
        b -= second;
        a += first;
        c += b;
        d -= a;
    }
}
