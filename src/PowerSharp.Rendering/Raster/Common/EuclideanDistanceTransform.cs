// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Raster.Common;

/// <summary>
/// The exact squared Euclidean distance transform of a sampled grid (spec 25 section 6.5, FR-RAS-134, T25.03.06): the separable
/// lower-envelope algorithm of Felzenszwalb and Huttenlocher ("Distance Transforms of Sampled Functions", Theory of Computing 8, 2012).
/// </summary>
/// <remarks>
/// <para>
/// <b>Definition.</b> For a grid f of <c>width × height</c> samples, the transform is
/// <c>D(x, y) = min over (x', y') of ((x − x')² + (y − y')² + f(x', y'))</c>. With f = 0 at the seed pixels and <see cref="Infinity"/>
/// everywhere else, D is the squared distance from each pixel centre to the centre of the nearest seed pixel, and 0 at a seed. The shape
/// gradient seeds the outside pixels of its boundary, so that D is the squared d_boundary of every inside pixel; the soft edge and glow
/// effects (T25.05.07) seed the pixels on the other side of their alpha threshold.
/// </para>
/// <para>
/// <b>Algorithm.</b> The two-dimensional transform is a one-dimensional transform of every row followed by one of every column. A
/// one-dimensional transform builds the lower envelope of the parabolas <c>(q − p)² + f(p)</c> rooted at the samples p whose value is
/// finite (a sample of value <see cref="Infinity"/> has no parabola), left to right, keeping the abscissas where neighbouring parabolas of
/// the envelope intersect, and then reads the envelope at every sample. Both steps are linear in the length of the line, so the transform
/// is linear in the number of pixels.
/// </para>
/// <para>
/// <b>Exactness.</b> The values are integers in <see cref="long"/> arithmetic: <c>(q − p)² + f(p)</c> of the parabola that the envelope
/// selects is computed exactly, so every output is the exact minimum (no rounding, no approximation by chamfer masks). The intersection
/// abscissa <c>((f(q) + q²) − (f(p) + p²)) ÷ (2q − 2p)</c> is the only floating-point value: its numerator is an exact integer below 2^53
/// and is divided in <see cref="double"/>, and it decides only which of two parabolas is the lower one between two samples, so a rounding
/// of it can only matter where both parabolas give the same value at the sample. The finite input values must lie in
/// [0, <see cref="MaxFiniteValue"/>] and the sides of the grid below 2^26, which keeps every sum far below 2^53.
/// </para>
/// <para>
/// <b>Memory.</b> The grid is transformed in place. The work buffers (the envelope, its intersections and one line of input and output)
/// have the length of the longer side and are rented from the <see cref="BudgetedBufferPool"/> of the budget, so they count against
/// <c>MemoryBudgetBytes</c>, and returned before the method ends. The transform has no state and is safe to call from several threads on
/// different grids.
/// </para>
/// </remarks>
internal static class EuclideanDistanceTransform
{
    /// <summary>The value of a sample that is not a seed and has no parabola: the distance to it is infinite.</summary>
    internal const long Infinity = long.MaxValue;

    /// <summary>The largest finite input value: 2^50.</summary>
    internal const long MaxFiniteValue = 1L << 50;

    /// <summary>The longest side of a grid that the transform accepts: 2^26 − 1 pixels.</summary>
    internal const int MaxSide = (1 << 26) - 1;

    // The lines transformed between two calls of the checkpoint.
    private const int CheckpointLines = 64;

    /// <summary>Transforms a grid in place: on return every sample holds its squared distance transform.</summary>
    /// <param name="grid">
    /// The samples, row after row without padding: at least <paramref name="width"/> × <paramref name="height"/> values. A seed is 0, a sample
    /// without a seed <see cref="Infinity"/>; any value in [0, <see cref="MaxFiniteValue"/>] is an additive weight. On return a sample is the
    /// exact squared distance to the nearest seed (plus its weight), or <see cref="Infinity"/> when the grid has no finite sample.
    /// </param>
    /// <param name="width">The number of samples in a row; at least 0 and at most <see cref="MaxSide"/>.</param>
    /// <param name="height">The number of rows; at least 0 and at most <see cref="MaxSide"/>.</param>
    /// <param name="budget">The budget whose buffer pool the work buffers are rented from.</param>
    /// <param name="checkpoint">Called after every 64 rows or columns, so that a long transform can be cancelled; <see langword="null"/> for none.</param>
    /// <param name="limit">A squared distance above which the caller does not need the value: those samples may be anything above it, which makes large even areas cheap.</param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is negative or above <see cref="MaxSide"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="grid"/> is shorter than <paramref name="width"/> × <paramref name="height"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The work buffers do not fit in the memory budget.</exception>
    internal static void Transform(Span<long> grid, int width, int height, ResourceBudget budget, Action? checkpoint = null, long limit = Infinity)
    {
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, MaxSide);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, MaxSide);
        if (grid.Length < (long)width * height)
        {
            throw new ArgumentException("The grid is shorter than width × height.", nameof(grid));
        }

        if (width == 0 || height == 0)
        {
            return;
        }

        int longest = Math.Max(width, height);
        using RentedBuffer<int> roots = budget.Buffers.Rent<int>(longest);
        using RentedBuffer<double> bounds = budget.Buffers.Rent<double>(longest + 1);
        using RentedBuffer<long> input = budget.Buffers.Rent<long>(longest);
        using RentedBuffer<long> output = budget.Buffers.Rent<long>(longest);
        Span<int> v = roots.Span;
        Span<double> z = bounds.Span;

        // Rows: each row is contiguous, so it is its own input; the result goes through the output line. A row like the one before has its result, as most rows of a rectangle.
        Span<long> line = output.Span[..width];
        Span<long> before = input.Span[..width];
        for (int y = 0; y < height; y++)
        {
            Span<long> row = grid.Slice(y * width, width);
            if (y == 0 || !row.SequenceEqual(before))
            {
                row.CopyTo(before);
                if (!TryTransformSeeds(row, line))
                {
                    Transform1D(row, line, v, z);
                }

                if (limit != Infinity)
                {
                    foreach (ref long value in line)
                    {
                        value = value > limit ? Infinity : value;
                    }
                }
            }

            line.CopyTo(row);
            if (checkpoint is not null && (y + 1) % CheckpointLines == 0)
            {
                checkpoint();
            }
        }

        // Columns: gathered into the input line, transformed, scattered back. Those that are like the one to the left are filled in at the end.
        using RentedBuffer<bool> repeats = budget.Buffers.Rent<bool>(width);
        Span<bool> repeated = repeats.Span[..width];
        bool isAnyRepeated = FindRepeatedColumns(grid, width, height, repeated);
        Span<long> column = input.Span[..height];
        Span<long> result = output.Span[..height];
        for (int x = 0; x < width; x++)
        {
            if (!repeated[x])
            {
                for (int y = 0; y < height; y++)
                {
                    column[y] = grid[(y * width) + x];
                }

                Transform1D(column, result, v, z);
                for (int y = 0; y < height; y++)
                {
                    grid[(y * width) + x] = result[y];
                }
            }

            if (checkpoint is not null && (x + 1) % CheckpointLines == 0)
            {
                checkpoint();
            }
        }

        if (isAnyRepeated)
        {
            for (int start = NextRun(repeated, 0); start < width;)
            {
                int length = repeated[start..].IndexOf(false);
                length = length < 0 ? width - start : length;
                for (int y = 0; y < height; y++)
                {
                    Span<long> row = grid.Slice(y * width, width);
                    row.Slice(start, length).Fill(row[start - 1]);
                }

                start = NextRun(repeated, start + length);
            }
        }
    }

    private static int NextRun(ReadOnlySpan<bool> repeated, int from)
    {
        int next = repeated[from..].IndexOf(true);
        return next < 0 ? repeated.Length : from + next;
    }

    // Marks the columns whose values are those of the column to the left. The rows are read one after the other, as they lie in memory.
    private static bool FindRepeatedColumns(ReadOnlySpan<long> grid, int width, int height, Span<bool> repeated)
    {
        repeated.Fill(true);
        repeated[0] = false;
        ReadOnlySpan<long> before = default;
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<long> row = grid.Slice(y * width, width);
            if (row.SequenceEqual(before))
            {
                continue;
            }

            before = row;
            for (int x = 1; x < row.Length; x++)
            {
                repeated[x] &= row[x] == row[x - 1];
            }
        }

        return repeated.Contains(true);
    }

    // A line of seeds, which has only 0 and infinity: the square of the distance to the nearest seed on either side.
    private static bool TryTransformSeeds(ReadOnlySpan<long> f, Span<long> d)
    {
        if (f.ContainsAnyExcept(0L, Infinity))
        {
            return false;
        }

        d = d[..f.Length];
        int seed = -1;
        for (int q = 0; q < f.Length; q++)
        {
            seed = f[q] == 0 ? q : seed;
            long offset = q - seed;
            d[q] = seed < 0 ? Infinity : offset * offset;
        }

        seed = -1;
        for (int q = f.Length - 1; q >= 0; q--)
        {
            seed = f[q] == 0 ? q : seed;
            if (seed >= 0)
            {
                long offset = seed - q;
                d[q] = Math.Min(d[q], offset * offset);
            }
        }

        return true;
    }

    /// <summary>
    /// The one-dimensional transform of a line: <c>d(q) = min over p of ((q − p)² + f(p))</c>, by the lower envelope of the parabolas of
    /// the finite samples.
    /// </summary>
    /// <param name="f">The input samples: values in [0, <see cref="MaxFiniteValue"/>], or <see cref="Infinity"/> for a sample without a parabola.</param>
    /// <param name="d">Receives the transform; at least as long as <paramref name="f"/> and not overlapping it. Every value is <see cref="Infinity"/> when no sample is finite.</param>
    /// <param name="v">Work space for the roots of the envelope: at least as long as <paramref name="f"/>.</param>
    /// <param name="z">Work space for the intersections of the envelope: at least one longer than <paramref name="f"/>.</param>
    /// <exception cref="ArgumentException">A span is too short.</exception>
    internal static void Transform1D(ReadOnlySpan<long> f, Span<long> d, Span<int> v, Span<double> z)
    {
        int n = f.Length;
        if (d.Length < n || v.Length < n || z.Length < n + 1)
        {
            throw new ArgumentException("A work span is shorter than the line.");
        }

        // The envelope: parabolas v[0..k] whose region of the axis is [z[i], z[i + 1]).
        int k = -1;
        for (int q = 0; q < n; q++)
        {
            long fq = f[q];
            if (fq == Infinity)
            {
                continue;
            }

            if (k < 0)
            {
                k = 0;
                v[0] = q;
                z[0] = double.NegativeInfinity;
                z[1] = double.PositiveInfinity;
                continue;
            }

            // Drop the parabolas that the new one is lower than over their whole region. z[0] is −∞ and s is finite, so the root of the
            // envelope is never dropped.
            double s = Intersection(f, v[k], q);
            while (s <= z[k])
            {
                k--;
                s = Intersection(f, v[k], q);
            }

            k++;
            v[k] = q;
            z[k] = s;
            z[k + 1] = double.PositiveInfinity;
        }

        if (k < 0)
        {
            d[..n].Fill(Infinity);
            return;
        }

        k = 0;
        for (int q = 0; q < n; q++)
        {
            while (z[k + 1] < q)
            {
                k++;
            }

            long offset = q - v[k];
            d[q] = (offset * offset) + f[v[k]];
        }
    }

    // The abscissa where the parabolas rooted at p and q (p < q) intersect. The numerator is an exact integer below 2^53, so the only
    // rounding is the one of the division.
    private static double Intersection(ReadOnlySpan<long> f, int p, int q)
    {
        long numerator = (f[q] + ((long)q * q)) - (f[p] + ((long)p * p));
        return numerator / (2.0 * (q - p));
    }
}
