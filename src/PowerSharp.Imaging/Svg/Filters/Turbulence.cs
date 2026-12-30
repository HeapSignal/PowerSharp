// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Imaging.Svg.Filters;

/// <summary>The noise of an <c>feTurbulence</c> primitive (FR-IMG-520): the Perlin function of Filter Effects Module Level 1 section 9.21, with its lattice made from the seed.</summary>
/// <remarks>
/// The function works in the user space of the filtered element, so the noise does not depend on the resolution. Coordinates of any size are allowed: the lattice repeats every 256 cells.
/// </remarks>
internal sealed class Turbulence
{
    /// <summary>The most octaves that are added up; the ones after that change no value by more than 1/65536.</summary>
    internal const int MaxOctaves = 16;

    private const int Size = 256;
    private const int Mask = Size - 1;

    // Added to a coordinate so that small negative ones stay positive; the wrap of a stitched tile counts from it.
    private const double Shift = 4096;

    private readonly int[] _lattice = new int[(2 * Size) + 2];
    private readonly double[] _gradients = new double[4 * ((2 * Size) + 2) * 2];

    /// <summary>Makes the lattice of a seed.</summary>
    /// <param name="seed">The <c>seed</c> attribute, truncated to a whole number.</param>
    internal Turbulence(double seed)
    {
        const int Modulus = 2_147_483_647;
        double whole = double.IsFinite(seed) ? Math.Clamp(Math.Truncate(seed), -Modulus, Modulus) : 0;
        long state = (long)whole;
        if (state <= 0)
        {
            state = -(state % (Modulus - 1)) + 1;
        }

        state = Math.Min(state, Modulus - 1);
        for (int channel = 0; channel < 4; channel++)
        {
            for (int i = 0; i < Size; i++)
            {
                double x;
                double y;
                do
                {
                    x = ((Next() % (2 * Size)) - Size) / (double)Size;
                    y = ((Next() % (2 * Size)) - Size) / (double)Size;
                }
                while (x == 0 && y == 0);

                double length = Math.Sqrt((x * x) + (y * y));
                int at = Gradient(channel, i);
                _gradients[at] = x / length;
                _gradients[at + 1] = y / length;
            }
        }

        for (int i = 0; i < Size; i++)
        {
            _lattice[i] = i;
        }

        for (int i = Size - 1; i > 0; i--)
        {
            int j = (int)(Next() % Size);
            (_lattice[i], _lattice[j]) = (_lattice[j], _lattice[i]);
        }

        for (int i = 0; i < Size + 2; i++)
        {
            _lattice[Size + i] = _lattice[i];
            for (int channel = 0; channel < 4; channel++)
            {
                int from = Gradient(channel, i);
                int to = Gradient(channel, Size + i);
                _gradients[to] = _gradients[from];
                _gradients[to + 1] = _gradients[from + 1];
            }
        }

        // The generator of Park and Miller.
        long Next()
        {
            const int Factor = 16_807;
            const int Quotient = 127_773;
            const int Rest = 2_836;
            state = (Factor * (state % Quotient)) - (Rest * (state / Quotient));
            if (state <= 0)
            {
                state += Modulus;
            }

            return state;
        }
    }

    /// <summary>Fills a rectangle with noise.</summary>
    /// <param name="frame">The geometry, which gives the user space of the pixels.</param>
    /// <param name="area">The pixels to fill, inside of the grid.</param>
    /// <param name="node">The primitive with its parameters.</param>
    /// <param name="tile">The subregion of the primitive in user space, whose edges fit together with <c>stitchTiles="stitch"</c>.</param>
    /// <param name="ct">The token that cancels the work.</param>
    /// <returns>A new image, premultiplied, in the colour space of the primitive.</returns>
    internal static FilterImage Fill(in FilterFrame frame, PixelRect area, FilterNode node, (double X, double Y, double Width, double Height) tile, CancellationToken ct)
    {
        var result = new FilterImage(frame.PixelWidth, frame.PixelHeight);
        int octaves = (int)Math.Clamp(node.Octaves, 0, MaxOctaves);
        double frequencyX = node.BaseFrequencyX;
        double frequencyY = node.BaseFrequencyY;
        if (octaves == 0 && !node.FractalNoise)
        {
            return result;
        }

        var noise = new Turbulence(node.Seed);
        Stitch? stitch = null;
        if (node.StitchTiles)
        {
            frequencyX = Fit(frequencyX, tile.Width);
            frequencyY = Fit(frequencyY, tile.Height);
            stitch = Stitch.Create(tile, frequencyX, frequencyY);
        }

        Span<double> sums = stackalloc double[4];
        for (int y = area.Y; y < area.Y + area.Height; y++)
        {
            ct.ThrowIfCancellationRequested();
            double v = (frame.RegionY + (y / frame.ScaleY)) * frequencyY;
            int target = ((y * frame.PixelWidth) + area.X) * 4;
            for (int x = area.X; x < area.X + area.Width; x++)
            {
                double u = (frame.RegionX + (x / frame.ScaleX)) * frequencyX;
                noise.Sum(u, v, octaves, node.FractalNoise, stitch, sums);
                double alpha = Component(sums[3], node.FractalNoise);
                result.Pixels[target] = (float)(Component(sums[0], node.FractalNoise) * alpha);
                result.Pixels[target + 1] = (float)(Component(sums[1], node.FractalNoise) * alpha);
                result.Pixels[target + 2] = (float)(Component(sums[2], node.FractalNoise) * alpha);
                result.Pixels[target + 3] = (float)alpha;
                target += 4;
            }
        }

        return result;
    }

    private static double Component(double sum, bool fractal)
    {
        double value = fractal ? (sum + 1) / 2 : sum;
        return value > 0 ? Math.Min(value, 1) : 0;
    }

    private static int Gradient(int channel, int index)
    {
        return ((channel * ((2 * Size) + 2)) + index) * 2;
    }

    // The nearest frequency with which a whole number of cells fits into the tile.
    private static double Fit(double frequency, double length)
    {
        double cells = frequency * length;
        if (!(cells > 0) || !double.IsFinite(cells))
        {
            return frequency;
        }

        double low = Math.Floor(cells) / length;
        double high = Math.Ceiling(cells) / length;
        return low > 0 && frequency / low < high / frequency ? low : high;
    }

    private void Sum(double u, double v, int octaves, bool fractal, Stitch? stitch, Span<double> sums)
    {
        sums.Clear();
        double ratio = 1;
        for (int octave = 0; octave < octaves && double.IsFinite(u) && double.IsFinite(v); octave++)
        {
            Add(u, v, ratio, fractal, stitch, sums);
            u *= 2;
            v *= 2;
            ratio *= 2;
            stitch = stitch?.Double();
        }
    }

    // One octave for the four channels, which share the lattice and differ in the gradients.
    private void Add(double u, double v, double ratio, bool fractal, Stitch? stitch, Span<double> sums)
    {
        // Beyond this a coordinate has no fraction left.
        const double Limit = 1e15;
        if (!(Math.Abs(u) < Limit) || !(Math.Abs(v) < Limit))
        {
            return;
        }

        double cellX = Math.Floor(u + Shift);
        double cellY = Math.Floor(v + Shift);
        double x0 = u + Shift - cellX;
        double y0 = v + Shift - cellY;
        double x1 = x0 - 1;
        double y1 = y0 - 1;
        long left = (long)cellX;
        long top = (long)cellY;
        long right = left + 1;
        long bottom = top + 1;
        if (stitch is { } wrap)
        {
            left -= left >= wrap.WrapX ? wrap.Width : 0;
            right -= right >= wrap.WrapX ? wrap.Width : 0;
            top -= top >= wrap.WrapY ? wrap.Height : 0;
            bottom -= bottom >= wrap.WrapY ? wrap.Height : 0;
        }

        int i = _lattice[(int)(left & Mask)];
        int j = _lattice[(int)(right & Mask)];
        int a = (int)(top & Mask);
        int b = (int)(bottom & Mask);
        int at00 = _lattice[i + a];
        int at10 = _lattice[j + a];
        int at01 = _lattice[i + b];
        int at11 = _lattice[j + b];
        double sx = x0 * x0 * (3 - (2 * x0));
        double sy = y0 * y0 * (3 - (2 * y0));
        double[] g = _gradients;
        for (int channel = 0; channel < 4; channel++)
        {
            int q = Gradient(channel, at00);
            double p = (x0 * g[q]) + (y0 * g[q + 1]);
            q = Gradient(channel, at10);
            double r = (x1 * g[q]) + (y0 * g[q + 1]);
            double above = p + (sx * (r - p));
            q = Gradient(channel, at01);
            p = (x0 * g[q]) + (y1 * g[q + 1]);
            q = Gradient(channel, at11);
            r = (x1 * g[q]) + (y1 * g[q + 1]);
            double below = p + (sx * (r - p));
            double value = above + (sy * (below - above));
            sums[channel] += (fractal ? value : Math.Abs(value)) / ratio;
        }
    }

    /// <summary>Where the lattice of a stitched tile starts over, in cells.</summary>
    private readonly record struct Stitch(long Width, long Height, long WrapX, long WrapY)
    {
        // The lattice repeats every 256 cells anyway; a tile with more cells than this does not need exact numbers.
        private const double MaxCells = 1e12;

        internal static Stitch Create((double X, double Y, double Width, double Height) tile, double frequencyX, double frequencyY)
        {
            long width = Cells((tile.Width * frequencyX) + 0.5);
            long height = Cells((tile.Height * frequencyY) + 0.5);
            return new Stitch(width, height, Cells((tile.X * frequencyX) + Shift + width), Cells((tile.Y * frequencyY) + Shift + height));
        }

        internal Stitch Double()
        {
            return new Stitch(Width * 2, Height * 2, (2 * WrapX) - (long)Shift, (2 * WrapY) - (long)Shift);
        }

        private static long Cells(double value)
        {
            return double.IsFinite(value) ? (long)Math.Clamp(value, -MaxCells, MaxCells) : 0;
        }
    }
}
