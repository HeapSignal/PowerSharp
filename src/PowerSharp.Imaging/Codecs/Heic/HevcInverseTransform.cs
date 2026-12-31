// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>Turns scaled coefficients into residual samples (clause 8.6.4).</summary>
/// <remarks>
/// A pass transforms four columns at once. It splits the frequencies as the symmetry of the matrix allows: the odd ones give the
/// difference of two mirrored places, the even ones their sum, and those are a transform of half the size.
/// </remarks>
internal static class HevcInverseTransform
{
    private const int MaxSize = 32;
    private const int Lanes = 4;
    private const int FirstShift = 7;

    /// <summary>Transforms a block in place.</summary>
    /// <param name="block">The coefficients in rows; it takes the residual samples.</param>
    /// <param name="log2Size">The binary logarithm of the block's size, 2 to 5.</param>
    /// <param name="columns">The columns from the left that hold all coefficients other than 0.</param>
    /// <param name="rows">The rows from the top that hold them.</param>
    /// <param name="sine">Whether the transform is the one of intra luma blocks of 4x4 samples.</param>
    /// <param name="depth">The bits of a sample.</param>
    /// <param name="turned">A buffer of the block's size for the first pass.</param>
    internal static void Transform(Span<int> block, int log2Size, int columns, int rows, bool sine, int depth, Span<int> turned)
    {
        int size = 1 << log2Size;
        int shift = 20 - depth;
        if (columns == 1 && rows == 1 && !sine)
        {
            int level = Math.Clamp(((64 * block[0]) + 64) >> FirstShift, short.MinValue, short.MaxValue);
            block[..(size * size)].Fill(((64 * level) + (1 << (shift - 1))) >> shift);
            return;
        }

        Pass(block, turned, log2Size, columns, rows, sine, FirstShift, clip: true);
        Pass(turned, block, log2Size, size, columns, sine, shift, clip: false);
    }

    // Transforms the first columns of the source; column x of the source becomes row x of the target.
    private static void Pass(ReadOnlySpan<int> source, Span<int> target, int log2Size, int columns, int rows, bool sine, int shift, bool clip)
    {
        int size = 1 << log2Size;
        Span<Vector128<int>> input = stackalloc Vector128<int>[MaxSize];
        Span<Vector128<int>> output = stackalloc Vector128<int>[MaxSize];
        input = input[..rows];
        output = output[..size];
        var round = Vector128.Create(1 << (shift - 1));
        var least = Vector128.Create((int)short.MinValue);
        var most = Vector128.Create((int)short.MaxValue);
        for (int column = 0; column < columns; column += Lanes)
        {
            for (int row = 0; row < input.Length; row++)
            {
                input[row] = Vector128.Create(source.Slice((row * size) + column, Lanes));
            }

            if (sine)
            {
                TransformSine(input, output);
            }
            else
            {
                TransformCosine(input, output);
            }

            for (int i = 0; i < output.Length; i++)
            {
                var value = Vector128.ShiftRightArithmetic(output[i] + round, shift);
                output[i] = clip ? Vector128.Min(Vector128.Max(value, least), most) : value;
            }

            WriteTurned(output, target[(column * size)..], size);
        }
    }

    private static void TransformSine(ReadOnlySpan<Vector128<int>> input, Span<Vector128<int>> output)
    {
        ReadOnlySpan<sbyte> matrix = HevcTables.SineMatrix;
        for (int place = 0; place < output.Length; place++)
        {
            Vector128<int> sum = Vector128<int>.Zero;
            for (int row = 0; row < input.Length; row++)
            {
                sum += input[row] * matrix[(row * 4) + place];
            }

            output[place] = sum;
        }
    }

    private static void TransformCosine(ReadOnlySpan<Vector128<int>> input, Span<Vector128<int>> output)
    {
        ReadOnlySpan<sbyte> matrix = HevcTables.TransformMatrix;
        int size = output.Length;
        int step = MaxSize / size;

        // The smallest transform has two frequencies: the first and the one in the middle.
        Vector128<int> first = input[0] * 64;
        Vector128<int> middle = size / 2 < input.Length ? input[size / 2] * 64 : Vector128<int>.Zero;
        output[0] = first + middle;
        output[1] = first - middle;
        Span<Vector128<int>> odd = stackalloc Vector128<int>[MaxSize / 2];
        for (int half = 2; half < size; half *= 2)
        {
            int stride = size / (2 * half);
            for (int place = 0; place < half; place++)
            {
                Vector128<int> sum = Vector128<int>.Zero;
                for (int row = stride; row < input.Length; row += 2 * stride)
                {
                    sum += input[row] * matrix[(row * step * 16) + place];
                }

                odd[place] = sum;
            }

            for (int place = half - 1; place >= 0; place--)
            {
                Vector128<int> even = output[place];
                output[(2 * half) - 1 - place] = even - odd[place];
                output[place] = even + odd[place];
            }
        }
    }

    // Writes four columns as rows.
    private static void WriteTurned(ReadOnlySpan<Vector128<int>> columns, Span<int> target, int size)
    {
        ReadOnlySpan<int> values = MemoryMarshal.Cast<Vector128<int>, int>(columns);
        for (int lane = 0; lane < Lanes; lane++)
        {
            Span<int> row = target.Slice(lane * size, size);
            for (int i = 0; i < row.Length; i++)
            {
                row[i] = values[(i * Lanes) + lane];
            }
        }
    }
}
