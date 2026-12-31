// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>Adds the film grain that a frame describes (AV1 specification, section 7.18.3).</summary>
internal sealed class Av1FilmGrain
{
    private const int LumaWidth = 82;
    private const int LumaHeight = 73;
    private const int StripeHeight = 32;
    private const int BlockSize = 34;

    private readonly Av1Frame _frame;
    private readonly Av1FilmGrainParameters _parameters;
    private readonly int _bitDepth;
    private readonly int _least;
    private readonly int _most;
    private readonly int[][] _grain = [new int[LumaWidth * LumaHeight], [], []];
    private readonly byte[][] _scaling = [[], [], []];
    private int _random;

    private Av1FilmGrain(Av1Frame frame, Av1FilmGrainParameters parameters)
    {
        _frame = frame;
        _parameters = parameters;
        _bitDepth = frame.Sequence.BitDepth;
        _least = -(128 << (_bitDepth - 8));
        _most = -_least - 1;
    }

    internal static void Apply(Av1Frame frame, CancellationToken cancellationToken)
    {
        if (frame.Header.FilmGrain is { } parameters)
        {
            new Av1FilmGrain(frame, parameters).Apply(cancellationToken);
        }
    }

    private static int Round(int value, int bits)
    {
        return bits == 0 ? value : (value + (1 << (bits - 1))) >> bits;
    }

    // get_random_number
    private int NextRandom(int bits)
    {
        int bit = (_random ^ (_random >> 1) ^ (_random >> 3) ^ (_random >> 12)) & 1;
        _random = (_random >> 1) | (bit << 15);
        return (_random >> (16 - bits)) & ((1 << bits) - 1);
    }

    private bool HasNoise(int plane)
    {
        return _parameters.Points[plane].Length > 0 || (plane > 0 && _parameters.ChromaScalingFromLuma);
    }

    private void Apply(CancellationToken cancellationToken)
    {
        int planes = _frame.Planes.Length;
        for (int plane = 0; plane < planes; plane++)
        {
            GenerateGrain(plane);
            _scaling[plane] = CreateScaling(_parameters.Points[plane > 0 && _parameters.ChromaScalingFromLuma ? 0 : plane]);
        }

        Av1Plane luma = _frame.Planes[0];
        int[][] current = new int[planes][];
        int[][] previous = new int[planes][];
        for (int plane = 0; plane < planes; plane++)
        {
            // The last block may reach behind the last column.
            current[plane] = new int[BlockSize * StripeStride(plane)];
            previous[plane] = new int[BlockSize * StripeStride(plane)];
        }

        for (int stripe = 0; stripe * StripeHeight < luma.Height; stripe++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CreateStripe(stripe, current);

            // Chroma goes first, because its noise depends on luma without noise.
            for (int plane = planes - 1; plane >= 0; plane--)
            {
                if (HasNoise(plane))
                {
                    AddStripe(plane, stripe, current[plane], previous[plane]);
                }
            }

            (current, previous) = (previous, current);
        }
    }

    private int StripeStride(int plane)
    {
        return _frame.Planes[plane].Width + (2 * BlockSize);
    }

    private int GrainWidth(int plane)
    {
        return _frame.SubX(plane) != 0 ? 44 : LumaWidth;
    }

    // Section 7.18.3.3
    private void GenerateGrain(int plane)
    {
        int subX = _frame.SubX(plane);
        int subY = _frame.SubY(plane);
        int width = GrainWidth(plane);
        int height = subY != 0 ? 38 : LumaHeight;
        int[] grain = new int[width * height];
        _grain[plane] = grain;
        if (!HasNoise(plane))
        {
            return;
        }

        _random = _parameters.Seed ^ (plane == 0 ? 0 : plane == 1 ? 0xb524 : 0x49d8);
        int shift = 12 - _bitDepth + _parameters.GrainScaleShift;
        for (int i = 0; i < grain.Length; i++)
        {
            grain[i] = Round(Av1Tables.GaussianSequence[NextRandom(11)], shift);
        }

        ReadOnlySpan<sbyte> coefficients = _parameters.ArCoefficients[plane];
        int lag = _parameters.ArCoefficientLag;
        bool addLuma = plane > 0 && HasNoise(0);
        int[] luma = _grain[0];
        for (int y = 3; y < height; y++)
        {
            for (int x = 3; x < width - 3; x++)
            {
                int sum = 0;
                int position = 0;
                int at = (y * width) + x;
                for (int row = -lag; row <= 0; row++)
                {
                    int last = row == 0 ? -1 : lag;
                    for (int column = -lag; column <= last; column++)
                    {
                        sum += grain[at + (row * width) + column] * coefficients[position++];
                    }
                }

                if (addLuma)
                {
                    int level = 0;
                    int from = ((((y - 3) << subY) + 3) * LumaWidth) + ((x - 3) << subX) + 3;
                    for (int i = 0; i <= subY; i++)
                    {
                        for (int j = 0; j <= subX; j++)
                        {
                            level += luma[from + (i * LumaWidth) + j];
                        }
                    }

                    sum += Round(level, subX + subY) * coefficients[position];
                }

                grain[at] = Math.Clamp(grain[at] + Round(sum, _parameters.ArCoefficientShift), _least, _most);
            }
        }
    }

    // Section 7.18.3.4
    private static byte[] CreateScaling(ReadOnlySpan<byte> points)
    {
        byte[] scaling = new byte[256];
        if (points.IsEmpty)
        {
            return scaling;
        }

        scaling.AsSpan(0, points[0]).Fill(points[1]);
        for (int i = 0; i + 2 < points.Length; i += 2)
        {
            int width = points[i + 2] - points[i];
            int delta = (points[i + 3] - points[i + 1]) * ((65536 + (width >> 1)) / width);
            for (int x = 0; x < width; x++)
            {
                scaling[points[i] + x] = (byte)(points[i + 1] + (((x * delta) + 32768) >> 16));
            }
        }

        scaling.AsSpan(points[^2]).Fill(points[^1]);
        return scaling;
    }

    // The first part of section 7.18.3.5: blocks of the grain side by side, chosen at random.
    private void CreateStripe(int stripe, int[][] noise)
    {
        _random = _parameters.Seed ^ ((((stripe * 37) + 178) & 255) << 8) ^ (((stripe * 173) + 105) & 255);
        int half = (_frame.Planes[0].Width + 1) / 2;
        for (int x = 0; x < half; x += 16)
        {
            int random = NextRandom(8);
            int offsetX = random >> 4;
            int offsetY = random & 15;
            for (int plane = 0; plane < noise.Length; plane++)
            {
                int subX = _frame.SubX(plane);
                int subY = _frame.SubY(plane);
                int width = GrainWidth(plane);
                int stride = StripeStride(plane);
                int left = subX != 0 ? 6 + offsetX : 9 + (offsetX * 2);
                int top = subY != 0 ? 6 + offsetY : 9 + (offsetY * 2);
                int start = subX != 0 ? x : x * 2;
                int blended = !_parameters.Overlap || x == 0 ? 0 : 2 >> subX;
                for (int i = 0; i < BlockSize >> subY; i++)
                {
                    ReadOnlySpan<int> source = _grain[plane].AsSpan(((top + i) * width) + left, BlockSize >> subX);
                    Span<int> target = noise[plane].AsSpan((i * stride) + start, source.Length);
                    for (int j = 0; j < blended; j++)
                    {
                        target[j] = Blend(target[j], source[j], j, subX);
                    }

                    source[blended..].CopyTo(target[blended..]);
                }
            }
        }
    }

    // Two samples overlap at full size and one at half size.
    private int Blend(int old, int next, int position, int subsampling)
    {
        (int oldWeight, int nextWeight) = subsampling != 0 ? (23, 22) : position == 0 ? (27, 17) : (17, 27);
        return Math.Clamp(Round((old * oldWeight) + (next * nextWeight), 5), _least, _most);
    }

    private void AddStripe(int plane, int stripe, int[] noise, int[] before)
    {
        int subX = _frame.SubX(plane);
        int subY = _frame.SubY(plane);
        Av1Plane target = _frame.Planes[plane];
        Av1Plane luma = _frame.Planes[0];
        int stride = StripeStride(plane);
        int rows = StripeHeight >> subY;
        int first = stripe * rows;
        int blended = !_parameters.Overlap || stripe == 0 ? 0 : 2 >> subY;
        int depth = _bitDepth - 8;
        int peak = (1 << _bitDepth) - 1;
        int least = 0;
        int most = peak;
        if (_parameters.ClipToRestrictedRange)
        {
            least = 16 << depth;
            most = (plane == 0 || _frame.Sequence.MatrixCoefficients == 0 ? 235 : 240) << depth;
        }

        bool fromLuma = plane > 0 && _parameters.ChromaScalingFromLuma;
        int lumaWeight = (plane == 1 ? _parameters.CbLumaMultiplier : _parameters.CrLumaMultiplier) - 128;
        int ownWeight = (plane == 1 ? _parameters.CbMultiplier : _parameters.CrMultiplier) - 128;
        int offset = ((plane == 1 ? _parameters.CbOffset : _parameters.CrOffset) - 256) << depth;
        byte[] scaling = _scaling[plane];
        for (int i = 0; i < rows && first + i < target.Height; i++)
        {
            Span<ushort> samples = target.GetRow(first + i);
            ReadOnlySpan<ushort> levels = luma.GetRow(Math.Min((first + i) << subY, luma.Height - 1));
            ReadOnlySpan<int> row = noise.AsSpan(i * stride, samples.Length);
            for (int x = 0; x < samples.Length; x++)
            {
                int value = row[x];
                if (i < blended)
                {
                    value = Blend(before[((i + rows) * stride) + x], value, i, subY);
                }

                int level = samples[x];
                if (plane > 0)
                {
                    int column = x << subX;
                    int average = subX != 0 ? (levels[column] + levels[Math.Min(column + 1, levels.Length - 1)] + 1) >> 1 : levels[column];
                    level = fromLuma ? average : Math.Clamp((((average * lumaWeight) + (level * ownWeight)) >> 6) + offset, 0, peak);
                }

                value = Round(Scale(scaling, level, depth) * value, _parameters.ScalingShift);
                samples[x] = (ushort)Math.Clamp(samples[x] + value, least, most);
            }
        }
    }

    // scale_lut
    private static int Scale(byte[] scaling, int level, int depth)
    {
        int x = level >> depth;
        if (depth == 0 || x == 255)
        {
            return scaling[x];
        }

        int start = scaling[x];
        return start + Round((scaling[x + 1] - start) * (level - (x << depth)), depth);
    }
}
