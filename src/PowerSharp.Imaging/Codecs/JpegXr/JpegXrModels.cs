// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <summary>The adaptive coefficient normalization of one band (ITU-T T.832 clause 8.12): how many low bits are sent apart.</summary>
/// <param name="band">The band: 0 DC, 1 lowpass, 2 highpass.</param>
/// <param name="color">The internal colour format.</param>
/// <param name="components">The number of components.</param>
internal sealed class JpegXrBitModel(int band, JpegXrColor color, int components)
{
    private const int Weight = 70;
    private const int MaxBits = 15;

    private readonly int[] _state = new int[2];
    private readonly int[] _bits = new int[2];
    private readonly int _lumaWeight = band switch { 0 => 240, 1 => 12, _ => 1 };
    private readonly int _chromaWeight = ChromaWeight(band, color, components);

    /// <summary>The number of low bits.</summary>
    /// <param name="index">0 for the first component, 1 for the others.</param>
    /// <returns>The bits.</returns>
    internal int Bits(int index)
    {
        return _bits[index];
    }

    internal void Reset()
    {
        _state.AsSpan().Clear();
        _bits.AsSpan().Fill((2 - band) * 4);
    }

    /// <summary>Adapts the model after a macroblock.</summary>
    /// <param name="luma">The number of coefficients of the first component that were sent with a variable-length code.</param>
    /// <param name="chroma">That number of the other components.</param>
    internal void Update(int luma, int chroma)
    {
        Step(0, luma * _lumaWeight);
        if (color != JpegXrColor.Luma)
        {
            int mean = chroma * _chromaWeight;
            Step(1, band == 2 && color is not (JpegXrColor.Yuv420 or JpegXrColor.Yuv422) ? mean >> 4 : mean);
        }
    }

    // The weights of table 116.
    private static int ChromaWeight(int band, JpegXrColor color, int components)
    {
        ReadOnlySpan<byte> dc = [0, 240, 120, 80, 60, 48, 40, 34, 30, 27, 24, 22, 20, 18, 17, 16];
        ReadOnlySpan<byte> lowpass = [0, 12, 6, 4, 3, 2, 2, 2, 2, 1, 1, 1, 1, 1, 1, 1];
        ReadOnlySpan<byte> highpass = [0, 16, 8, 5, 4, 3, 3, 2, 2, 2, 2, 1, 1, 1, 1, 1];
        return (color, band) switch
        {
            (JpegXrColor.Yuv420, 0) or (JpegXrColor.Yuv422, 0) => 120,
            (JpegXrColor.Yuv420, 1) => 37,
            (JpegXrColor.Yuv420, _) => 2,
            (JpegXrColor.Yuv422, 1) => 18,
            (JpegXrColor.Yuv422, _) => 1,
            (_, 0) => dc[components - 1],
            (_, 1) => lowpass[components - 1],
            _ => highpass[components - 1],
        };
    }

    private void Step(int index, int mean)
    {
        int state = _state[index];
        int delta = (mean - Weight) >> 2;
        if (delta <= -8)
        {
            state += Math.Max(delta + 4, -16);
            if (state < -8)
            {
                if (_bits[index] == 0)
                {
                    state = -8;
                }
                else
                {
                    state = 0;
                    _bits[index]--;
                }
            }
        }
        else if (delta >= 8)
        {
            state += Math.Min(delta - 4, 15);
            if (state > 8)
            {
                if (_bits[index] >= MaxBits)
                {
                    state = 8;
                }
                else
                {
                    state = 0;
                    _bits[index]++;
                }
            }
        }

        _state[index] = state;
    }
}

/// <summary>An adaptive inverse scanning order (ITU-T T.832 clause 8.11): often used places move to the front.</summary>
/// <param name="vertical">Whether the order starts as ScanOrder1 and not as ScanOrder0 of table 107.</param>
internal sealed class JpegXrScan(bool vertical)
{
    private readonly byte[] _order = new byte[16];
    private readonly int[] _totals = new int[16];

    private static ReadOnlySpan<byte> Horizontal => [0, 4, 1, 5, 8, 2, 9, 6, 12, 3, 10, 13, 7, 14, 11, 15];

    private static ReadOnlySpan<byte> Vertical => [0, 1, 2, 5, 4, 3, 6, 9, 8, 7, 12, 15, 13, 10, 11, 14];

    internal void Reset()
    {
        (vertical ? Vertical : Horizontal).CopyTo(_order);
        ResetTotals();
    }

    internal void ResetTotals()
    {
        for (int i = 1; i < 16; i++)
        {
            _totals[i] = 34 - (2 * i);
        }
    }

    /// <summary>The place in the block of the coefficient at a place of the order, without counting its use.</summary>
    /// <param name="index">The place in the order, 1 to 15.</param>
    /// <returns>The place in raster order, 1 to 15.</returns>
    internal int At(int index)
    {
        return _order[index];
    }

    /// <summary>The place in the block of the coefficient at a place of the order; counts its use.</summary>
    /// <param name="index">The place in the order, 1 to 15.</param>
    /// <returns>The place in raster order, 1 to 15.</returns>
    internal int Next(int index)
    {
        int place = _order[index];
        _totals[index]++;
        if (index > 1 && _totals[index] > _totals[index - 1])
        {
            (_totals[index], _totals[index - 1]) = (_totals[index - 1], _totals[index]);
            (_order[index], _order[index - 1]) = (_order[index - 1], _order[index]);
        }

        return place;
    }
}
