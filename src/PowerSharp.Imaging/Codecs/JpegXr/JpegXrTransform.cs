// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <summary>
/// The sample reconstruction of ITU-T T.832 clause 9.9: two levels of the inverse transform and of the overlap filters. The first
/// level works on every fourth sample of every fourth row, the second level on all of them, with the same steps.
/// </summary>
internal static class JpegXrTransform
{
    private static ReadOnlySpan<byte> InversePermutation => [0, 8, 4, 13, 2, 15, 3, 14, 1, 12, 5, 9, 7, 11, 6, 10];

    internal static void Reconstruct(JpegXrPlane plane, JpegXrHeader header, CancellationToken cancellationToken)
    {
        for (int i = 0; i < plane.Header.Components; i++)
        {
            bool half = i > 0 && plane.Header.HalfWidthChroma;
            int[] samples = plane.Samples[i];
            int stride = plane.Stride(i);
            for (int row = 0; row < header.MacroblockRows; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                TransformFirstLevel(plane, i, row, header.MacroblockColumns);
            }

            int columnUnits = plane.BlockColumns(i);
            int rowUnits = plane.BlockRows(i);
            if (header.Overlap == 2)
            {
                var level = new Lattice(samples, stride, 4);
                Overlap(level, header, columnUnits, rowUnits, half, cancellationToken);
            }

            for (int y = 0; y < header.MacroblockRows * rowUnits * 4; y += 4)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (int x = 0; x < stride; x += 4)
                {
                    InverseTransform4x4(samples.AsSpan((y * stride) + x), 1, stride);
                }
            }

            if (header.Overlap != 0)
            {
                var level = new Lattice(samples, stride, 1);
                Overlap(level, header, columnUnits * 4, rowUnits * 4, half: false, cancellationToken);
            }
        }
    }

    // Table 151.
    private static void TransformFirstLevel(JpegXrPlane plane, int component, int row, int columns)
    {
        int stride = plane.Stride(component);
        int width = plane.BlockColumns(component);
        int height = plane.BlockRows(component);
        bool doubles = component > 0 && plane.Header.Scaled;
        for (int column = 0; column < columns; column++)
        {
            Span<int> block = plane.Samples[component].AsSpan((row * height * 4 * stride) + (column * width * 4));
            int down = stride * 4;
            if (width == 4)
            {
                InverseTransform4x4(block, 4, down);
            }
            else
            {
                if (height == 4)
                {
                    // T2pt( ) of the two DC values, and the lower of the two transforms.
                    ref int first = ref block[0];
                    ref int second = ref block[down * 2];
                    first -= (second + 1) >> 1;
                    second += first;
                }

                for (int y = 0; y < height; y += 2)
                {
                    Span<int> quad = block[(y * down)..];

                    // The rule names the values in the order 0, 1, 2, 3 for the upper four and 0, 2, 1, 3 for the lower ones.
                    if (y == 0)
                    {
                        Hadamard(ref quad[0], ref quad[4], ref quad[down], ref quad[down + 4], 0);
                    }
                    else
                    {
                        Hadamard(ref quad[0], ref quad[down], ref quad[4], ref quad[down + 4], 0);
                    }

                    (quad[4], quad[down]) = (quad[down], quad[4]);
                }
            }

            for (int y = 0; doubles && y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    block[(y * down) + (x * 4)] *= 2;
                }
            }
        }
    }

    // ICT4x4( ) of table 160 on the values at the given distances.
    private static void InverseTransform4x4(Span<int> samples, int right, int down)
    {
        Span<int> c = stackalloc int[16];
        for (int i = 0; i < 16; i++)
        {
            c[InversePermutation[i]] = samples[((i >> 2) * down) + ((i & 3) * right)];
        }

        Hadamard(ref c[0], ref c[1], ref c[4], ref c[5], 1);
        InverseOdd(ref c[2], ref c[3], ref c[6], ref c[7]);
        InverseOdd(ref c[8], ref c[12], ref c[9], ref c[13]);
        InverseOddOdd(ref c[10], ref c[11], ref c[14], ref c[15]);
        Hadamard(ref c[0], ref c[3], ref c[12], ref c[15], 0);
        Hadamard(ref c[5], ref c[6], ref c[9], ref c[10], 0);
        Hadamard(ref c[1], ref c[2], ref c[13], ref c[14], 0);
        Hadamard(ref c[4], ref c[7], ref c[8], ref c[11], 0);
        for (int i = 0; i < 16; i++)
        {
            samples[((i >> 2) * down) + ((i & 3) * right)] = c[i];
        }
    }

    // T2x2h( ) of table 161.
    private static void Hadamard(ref int a, ref int b, ref int c, ref int d, int round)
    {
        a += d;
        b -= c;
        int half = (a - b + round) >> 1;
        int old = c;
        c = half - d;
        d = half - old;
        a -= d;
        b += c;
    }

    // InvTodd( ) of table 162.
    private static void InverseOdd(ref int a, ref int b, ref int c, ref int d)
    {
        b += d;
        a -= c;
        d -= b >> 1;
        c += (a + 1) >> 1;
        a -= ((3 * b) + 4) >> 3;
        b += ((3 * a) + 4) >> 3;
        c -= ((3 * d) + 4) >> 3;
        d += ((3 * c) + 4) >> 3;
        c -= (b + 1) >> 1;
        d = ((a + 1) >> 1) - d;
        b += c;
        a -= d;
    }

    // InvToddodd( ) of table 163.
    private static void InverseOddOdd(ref int a, ref int b, ref int c, ref int d)
    {
        d += a;
        c -= b;
        int first = d >> 1;
        int second = c >> 1;
        a -= first;
        b += second;
        a -= ((b * 3) + 3) >> 3;
        b += ((a * 3) + 3) >> 2;
        a -= ((b * 3) + 4) >> 3;
        b -= second;
        a += first;
        c += b;
        d -= a;
        b = -b;
        c = -c;
    }

    // The filters of clauses 9.9.3 and 9.9.6. They lie across the corners and the edges of the blocks; at the borders of the image, or
    // of each tile when the tiles are hard, one-dimensional filters take their place. No two filters touch the same value.
    private static void Overlap(Lattice level, JpegXrHeader header, int columnUnits, int rowUnits, bool half, CancellationToken cancellationToken)
    {
        int[] columns = header.HardTiles ? header.TileColumns : [0, header.MacroblockColumns];
        int[] rows = header.HardTiles ? header.TileRows : [0, header.MacroblockRows];
        for (int row = 0; row + 1 < rows.Length; row++)
        {
            for (int column = 0; column + 1 < columns.Length; column++)
            {
                var area = new Area(columns[column] * columnUnits, rows[row] * rowUnits, columns[column + 1] * columnUnits, rows[row + 1] * rowUnits);
                if (half)
                {
                    OverlapHalf(level, area, cancellationToken);
                }
                else
                {
                    OverlapFull(level, area, cancellationToken);
                }
            }
        }
    }

    private static void OverlapFull(Lattice level, Area area, CancellationToken cancellationToken)
    {
        for (int y = area.Top + 2; y < area.Bottom - 2; y += 4)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int x = area.Left + 2; x < area.Right - 2; x += 4)
            {
                Filter4x4(level.From(x, y), level.Step, level.Down);
            }

            Filter4(level.From(area.Left, y), level.Down);
            Filter4(level.From(area.Left + 1, y), level.Down);
            Filter4(level.From(area.Right - 2, y), level.Down);
            Filter4(level.From(area.Right - 1, y), level.Down);
        }

        for (int x = area.Left + 2; x < area.Right - 2; x += 4)
        {
            Filter4(level.From(x, area.Top), level.Step);
            Filter4(level.From(x, area.Top + 1), level.Step);
            Filter4(level.From(x, area.Bottom - 2), level.Step);
            Filter4(level.From(x, area.Bottom - 1), level.Step);
        }

        FilterCorner(level, area.Left, area.Top);
        FilterCorner(level, area.Right - 2, area.Top);
        FilterCorner(level, area.Left, area.Bottom - 2);
        FilterCorner(level, area.Right - 2, area.Bottom - 2);
    }

    // The first level of the U and V planes of YUV420 and YUV422, which have two values for each macroblock in a row.
    private static void OverlapHalf(Lattice level, Area area, CancellationToken cancellationToken)
    {
        int right = area.Right - 1;
        int bottom = area.Bottom - 1;
        level.At(area.Left, area.Top) -= level.At(area.Left + 1, area.Top);
        level.At(right, area.Top) -= level.At(right - 1, area.Top);
        level.At(area.Left, bottom) -= level.At(area.Left + 1, bottom);
        level.At(right, bottom) -= level.At(right - 1, bottom);
        for (int y = area.Top + 1; y < bottom; y += 2)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int x = area.Left + 1; x < right; x += 2)
            {
                Filter2x2(ref level.At(x, y), ref level.At(x + 1, y), ref level.At(x, y + 1), ref level.At(x + 1, y + 1));
            }

            Filter2(ref level.At(area.Left, y), ref level.At(area.Left, y + 1));
            Filter2(ref level.At(right, y), ref level.At(right, y + 1));
        }

        for (int x = area.Left + 1; x < right; x += 2)
        {
            Filter2(ref level.At(x, area.Top), ref level.At(x + 1, area.Top));
            Filter2(ref level.At(x, bottom), ref level.At(x + 1, bottom));
        }

        level.At(area.Left, area.Top) += level.At(area.Left + 1, area.Top);
        level.At(right, area.Top) += level.At(right - 1, area.Top);
        level.At(area.Left, bottom) += level.At(area.Left + 1, bottom);
        level.At(right, bottom) += level.At(right - 1, bottom);
    }

    // OverlapPostFilter4x4( ) of table 168.
    private static void Filter4x4(Span<int> samples, int right, int down)
    {
        Span<int> c = stackalloc int[16];
        for (int i = 0; i < 16; i++)
        {
            c[i] = samples[((i >> 2) * down) + ((i & 3) * right)];
        }

        Hadamard(ref c[0], ref c[3], ref c[12], ref c[15], 0);
        Hadamard(ref c[1], ref c[2], ref c[13], ref c[14], 0);
        Hadamard(ref c[4], ref c[7], ref c[8], ref c[11], 0);
        Hadamard(ref c[5], ref c[6], ref c[9], ref c[10], 0);
        Rotate(ref c[13], ref c[12]);
        Rotate(ref c[9], ref c[8]);
        Rotate(ref c[7], ref c[3]);
        Rotate(ref c[6], ref c[2]);
        InverseOddOddPost(ref c[10], ref c[11], ref c[14], ref c[15]);
        Scale(ref c[0], ref c[15]);
        Scale(ref c[1], ref c[14]);
        Scale(ref c[4], ref c[11]);
        Scale(ref c[5], ref c[10]);
        HadamardPost(ref c[0], ref c[3], ref c[12], ref c[15]);
        HadamardPost(ref c[1], ref c[2], ref c[13], ref c[14]);
        HadamardPost(ref c[4], ref c[7], ref c[8], ref c[11]);
        HadamardPost(ref c[5], ref c[6], ref c[9], ref c[10]);
        for (int i = 0; i < 16; i++)
        {
            samples[((i >> 2) * down) + ((i & 3) * right)] = c[i];
        }
    }

    private static void FilterCorner(Lattice level, int x, int y)
    {
        Filter4(ref level.At(x, y), ref level.At(x + 1, y), ref level.At(x, y + 1), ref level.At(x + 1, y + 1));
    }

    private static void Filter4(Span<int> samples, int step)
    {
        Filter4(ref samples[0], ref samples[step], ref samples[step * 2], ref samples[step * 3]);
    }

    // OverlapPostFilter4( ) of table 169.
    private static void Filter4(ref int a, ref int b, ref int c, ref int d)
    {
        a += d;
        b += c;
        d -= (a + 1) >> 1;
        c -= (b + 1) >> 1;
        Scale(ref a, ref d);
        Scale(ref b, ref c);
        a += ((d * 3) + 4) >> 3;
        b += ((c * 3) + 4) >> 3;
        d -= a >> 1;
        c -= b >> 1;
        a += d;
        b += c;
        d = -d;
        c = -c;
        Rotate(ref c, ref d);
        d += (a + 1) >> 1;
        c += (b + 1) >> 1;
        a -= d;
        b -= c;
    }

    // OverlapPostFilter2x2( ) of table 170.
    private static void Filter2x2(ref int a, ref int b, ref int c, ref int d)
    {
        a += d;
        b += c;
        d -= (a + 1) >> 1;
        c -= (b + 1) >> 1;
        Filter2(ref a, ref b);
        d += (a + 1) >> 1;
        c += (b + 1) >> 1;
        a -= d;
        b -= c;
    }

    // OverlapPostFilter2( ) of table 171.
    private static void Filter2(ref int a, ref int b)
    {
        b += (a + 2) >> 2;
        a += (b + 1) >> 1;
        a += b >> 5;
        a += b >> 9;
        a += b >> 13;
        b += (a + 2) >> 2;
    }

    // InvRotate( ) of table 172.
    private static void Rotate(ref int a, ref int b)
    {
        a -= (b + 1) >> 1;
        b += (a + 1) >> 1;
    }

    // InvScale( ) of table 173.
    private static void Scale(ref int a, ref int b)
    {
        a += b;
        b = (a >> 1) - b;
        a += (b * 3) >> 3;
        b += (a * 3) >> 4;
        b += a >> 7;
        b -= a >> 10;
    }

    // T2x2hPOST( ) of table 174.
    private static void HadamardPost(ref int a, ref int b, ref int c, ref int d)
    {
        b -= c;
        a += ((d * 3) + 4) >> 3;
        d -= b >> 1;
        c = ((a - b) >> 1) - c;
        (c, d) = (d, c);
        a -= d;
        b += c;
    }

    // InvToddoddPOST( ) of table 175.
    private static void InverseOddOddPost(ref int a, ref int b, ref int c, ref int d)
    {
        d += a;
        c -= b;
        int first = d >> 1;
        int second = c >> 1;
        a -= first;
        b += second;
        a -= ((b * 3) + 6) >> 3;
        b += ((a * 3) + 2) >> 2;
        a -= ((b * 3) + 4) >> 3;
        b -= second;
        a += first;
        c += b;
        d -= a;
    }

    private readonly record struct Area(int Left, int Top, int Right, int Bottom);

    // The values of one level: every sample, or the lowest of each block.
    private readonly struct Lattice(int[] samples, int stride, int step)
    {
        internal int Step => step;

        internal int Down => stride * step;

        internal ref int At(int x, int y)
        {
            return ref samples[(y * Down) + (x * step)];
        }

        internal Span<int> From(int x, int y)
        {
            return samples.AsSpan((y * Down) + (x * step));
        }
    }
}
