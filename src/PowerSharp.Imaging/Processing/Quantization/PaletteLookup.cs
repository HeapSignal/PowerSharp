// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Imaging.Processing.Dithering;

namespace PowerSharp.Imaging.Processing.Quantization;

/// <summary>
/// Finds the nearest palette entry by squared RGB distance, ties to the lower index, and writes the indices of an image (spec 14
/// section 6.11.3). Entries of alpha 0 are for transparent pixels and for them only, as long as the palette has entries of both kinds.
/// </summary>
internal sealed class PaletteLookup
{
    private const int CacheBits = 16;

    private readonly byte[] _palette;
    private readonly Candidates _opaque;
    private readonly Candidates _transparent;

    // A direct-mapped cache from colour to index; an empty slot has index -1.
    private readonly uint[] _keys = new uint[1 << CacheBits];
    private readonly short[] _values = new short[1 << CacheBits];

    /// <summary>Initializes a new instance.</summary>
    /// <param name="palette">The palette, four bytes per entry (R, G, B, A).</param>
    /// <param name="alphaBreaksTies">Whether entries of the same RGB distance are told apart by alpha before the index.</param>
    internal PaletteLookup(byte[] palette, bool alphaBreaksTies)
    {
        _palette = palette;
        _opaque = new Candidates(palette, isTransparent: false, alphaBreaksTies);
        _transparent = new Candidates(palette, isTransparent: true, alphaBreaksTies);
        Array.Fill(_values, (short)-1);
    }

    /// <summary>Gets the palette.</summary>
    internal ReadOnlySpan<byte> Palette => _palette;

    /// <summary>Returns the entry of a colour packed as R, G, B, A from the most significant byte.</summary>
    internal int Find(uint colour)
    {
        int slot = (int)((colour * 2654435761u) >> (32 - CacheBits));
        if (_values[slot] < 0 || _keys[slot] != colour)
        {
            _keys[slot] = colour;
            _values[slot] = (short)Nearest(colour);
        }

        return _values[slot];
    }

    /// <summary>Writes the indices of an image into an image of <see cref="PixelFormat.Indexed8"/> of the same size.</summary>
    /// <param name="source">The image.</param>
    /// <param name="row">A scratch buffer of four bytes per pixel of a row.</param>
    /// <param name="alphaThreshold">The alpha from which a pixel is opaque, or <see langword="null"/>.</param>
    /// <param name="ignoreAlpha">Whether every pixel counts as opaque, for a palette that cannot express transparency.</param>
    /// <param name="dither">The dithering.</param>
    /// <param name="indices">Receives the indices.</param>
    /// <param name="cancellationToken">The token that stops the work, checked once per row.</param>
    internal void Map(RasterImage source, byte[] row, byte? alphaThreshold, bool ignoreAlpha, DitherKind dither, RasterImage indices, CancellationToken cancellationToken)
    {
        FloydSteinberg? diffusion = dither == DitherKind.FloydSteinberg ? new FloydSteinberg(source.Width) : null;
        int levels = dither == DitherKind.Bayer8x8 ? BayerDither.Levels(_palette) : 0;
        for (int y = 0; y < source.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Span<byte> rgba = PixelRows.Load(source, y, row, alphaThreshold, ignoreAlpha);
            Span<byte> output = indices.GetRowSpan(y);
            if (diffusion is not null)
            {
                diffusion.MapRow(rgba, output, this);
                continue;
            }

            if (levels > 0)
            {
                BayerDither.Apply(rgba, y, levels);
            }

            // Neighbors often have the same colour.
            uint previous = 0;
            byte index = 0;
            ReadOnlySpan<uint> pixels = MemoryMarshal.Cast<byte, uint>(rgba);
            for (int x = 0; x < output.Length; x++)
            {
                uint pixel = pixels[x];
                if (pixel != previous || x == 0)
                {
                    index = (byte)Find(BitConverter.IsLittleEndian ? BinaryPrimitives.ReverseEndianness(pixel) : pixel);
                    previous = pixel;
                }

                output[x] = index;
            }
        }
    }

    private int Nearest(uint colour)
    {
        bool isTransparent = (colour & 255) == 0;
        Candidates own = isTransparent ? _transparent : _opaque;
        return (own.Count > 0 ? own : isTransparent ? _opaque : _transparent).Nearest(colour);
    }

    /// <summary>
    /// The entries of one kind, sorted by green. A search begins at the green of the colour and goes both ways; it ends when green alone is farther than the best entry, which leaves
    /// out most of a large palette.
    /// </summary>
    private sealed class Candidates
    {
        // Green of the entry before the first and after the last one, farther than any colour.
        private const int Outside = 1 << 14;

        private readonly bool _alphaBreaksTies;
        private readonly int[] _green;
        private readonly byte[] _rgba;
        private readonly int[] _indices;

        // For each green, the first entry that has at least as much.
        private readonly int[] _start = new int[256];

        internal Candidates(byte[] palette, bool isTransparent, bool alphaBreaksTies)
        {
            _alphaBreaksTies = alphaBreaksTies;
            int[] indices = new int[palette.Length / 4];
            int[] order = new int[indices.Length];
            int count = 0;
            for (int i = 0; i < indices.Length; i++)
            {
                if ((palette[(i * 4) + 3] == 0) == isTransparent)
                {
                    indices[count] = i;
                    order[count++] = (palette[(i * 4) + 1] << 16) | i;
                }
            }

            Array.Sort(order, indices, 0, count);
            Count = count;
            _green = new int[count + 2];
            _green[0] = -Outside;
            _green[count + 1] = Outside;
            _indices = new int[count + 2];
            _rgba = new byte[(count + 2) * 4];
            for (int i = 1; i <= count; i++)
            {
                int index = indices[i - 1];
                _indices[i] = index;
                _green[i] = palette[(index * 4) + 1];
                palette.AsSpan(index * 4, 4).CopyTo(_rgba.AsSpan(i * 4));
            }

            int position = 1;
            for (int green = 0; green < _start.Length; green++)
            {
                while (_green[position] < green)
                {
                    position++;
                }

                _start[green] = position;
            }
        }

        internal int Count { get; }

        internal int Nearest(uint colour)
        {
            int r = (int)(colour >> 24);
            int g = (int)((colour >> 16) & 255);
            int b = (int)((colour >> 8) & 255);
            int a = (int)(colour & 255);
            int up = _start[g];
            int down = up - 1;
            int above = _green[up] - g;
            int below = g - _green[down];
            int best = 0;
            int bestDistance = int.MaxValue;
            int bestAlpha = int.MaxValue;
            if (Count == 0)
            {
                return best;
            }

            while (true)
            {
                int position;
                int dg;
                if (above <= below)
                {
                    (position, dg) = (up++, above);
                    if (dg * dg > bestDistance)
                    {
                        return best;
                    }

                    above = _green[up] - g;
                }
                else
                {
                    (position, dg) = (down--, below);
                    if (dg * dg > bestDistance)
                    {
                        return best;
                    }

                    below = g - _green[down];
                }

                ReadOnlySpan<byte> entry = _rgba.AsSpan(position * 4, 4);
                int dr = r - entry[0];
                int db = b - entry[2];
                int distance = (dr * dr) + (dg * dg) + (db * db);
                if (distance > bestDistance)
                {
                    continue;
                }

                int da = _alphaBreaksTies ? a - entry[3] : 0;
                int alpha = da * da;
                int index = _indices[position];
                if (distance < bestDistance || alpha < bestAlpha || (alpha == bestAlpha && index < best))
                {
                    (best, bestDistance, bestAlpha) = (index, distance, alpha);
                }
            }
        }
    }
}
