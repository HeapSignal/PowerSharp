// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>The start values of the loop restoration parameters.</summary>
internal static class Av1RestorationReader
{
    /// <summary>Sets eight references of a plane: two times three Wiener taps, then the two weights of the self-guided filter.</summary>
    internal static void Reset(Span<sbyte> references)
    {
        ReadOnlySpan<sbyte> start = [3, -7, 15, 3, -7, 15, -32, 31];
        start.CopyTo(references);
    }
}

/// <content>Loop restoration parameters (AV1 specification, sections 5.11.57 and 5.11.58).</content>
internal sealed partial class Av1TileDecoder
{
    private readonly sbyte[] _restorationReferences = new sbyte[3 * 8];

    private static ReadOnlySpan<sbyte> WienerLeast => [-5, -23, -17];

    private static ReadOnlySpan<sbyte> WienerMost => [10, 8, 46];

    // read_lr
    private void ReadRestoration(int row, int column, int units)
    {
        for (int plane = 0; plane < _planeCount; plane++)
        {
            if (_frame.Restoration[plane] is not { } restoration)
            {
                continue;
            }

            int subX = plane == 0 ? 0 : _subX;
            int subY = plane == 0 ? 0 : _subY;
            int size = restoration.Size;
            int rowStart = ((row * (4 >> subY)) + size - 1) / size;
            int rowEnd = Math.Min(restoration.Rows, (((row + units) * (4 >> subY)) + size - 1) / size);

            // Units count in samples of the picture after super resolution.
            bool scaled = _header.FrameWidth != _header.UpscaledWidth;
            int numerator = (4 >> subX) * (scaled ? _header.SuperresDenominator : 1);
            int denominator = size * (scaled ? 8 : 1);
            int columnStart = ((column * numerator) + denominator - 1) / denominator;
            int columnEnd = Math.Min(restoration.Columns, (((column + units) * numerator) + denominator - 1) / denominator);
            for (int y = rowStart; y < rowEnd; y++)
            {
                for (int x = columnStart; x < columnEnd; x++)
                {
                    ReadRestorationUnit(plane, restoration, (y * restoration.Columns) + x);
                }
            }
        }
    }

    // read_lr_unit
    private void ReadRestorationUnit(int plane, Av1RestorationUnits restoration, int unit)
    {
        int type = _header.RestorationType[plane] switch
        {
            Av1FrameHeader.RestoreWiener => _symbols.ReadFlag(_cdfs, Av1DefaultCdfs.UseWiener) ? Av1FrameHeader.RestoreWiener : 0,
            Av1FrameHeader.RestoreSelfGuided => _symbols.ReadFlag(_cdfs, Av1DefaultCdfs.UseSgrproj) ? Av1FrameHeader.RestoreSelfGuided : 0,
            _ => _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.RestorationType, 3),
        };
        restoration.Types[unit] = (byte)type;
        Span<sbyte> references = _restorationReferences.AsSpan(plane * 8, 8);
        Span<sbyte> target = restoration.Coefficients.AsSpan(unit * 6, 6);
        if (type == Av1FrameHeader.RestoreWiener)
        {
            for (int i = 0; i < 6; i++)
            {
                int tap = i % 3;
                if (plane > 0 && tap == 0)
                {
                    target[i] = 0;
                    continue;
                }

                references[i] = (sbyte)ReadSubexp(WienerLeast[tap], WienerMost[tap] + 1, tap + 1, references[i]);
                target[i] = references[i];
            }
        }
        else if (type == Av1FrameHeader.RestoreSelfGuided)
        {
            int set = _symbols.ReadLiteral(4);
            restoration.Sets[unit] = (byte)set;
            int first = Av1Tables.SgrParams[set * 4] != 0 ? ReadSubexp(-96, 32, 4, references[6]) : 0;
            int second = Av1Tables.SgrParams[(set * 4) + 2] != 0 ? ReadSubexp(-32, 96, 4, references[7]) : Math.Clamp(128 - first, -32, 95);
            references[6] = (sbyte)first;
            references[7] = (sbyte)second;
            target[0] = (sbyte)first;
            target[1] = (sbyte)second;
        }
    }

    // decode_signed_subexp_with_ref_bool
    private int ReadSubexp(int low, int high, int k, int reference)
    {
        int count = high - low;
        int center = reference - low;
        int value = ReadSubexp(count, k);
        return low + ((center << 1) <= count ? Recenter(center, value) : count - 1 - Recenter(count - 1 - center, value));
    }

    // inverse_recenter
    private static int Recenter(int center, int value)
    {
        return value > 2 * center ? value : (value & 1) != 0 ? center - ((value + 1) >> 1) : center + (value >> 1);
    }

    // decode_subexp_bool
    private int ReadSubexp(int count, int k)
    {
        int start = 0;
        for (int i = 0; ; i++)
        {
            int bits = i > 0 ? k + i - 1 : k;
            int size = 1 << bits;
            if (count <= start + (3 * size))
            {
                return start + _symbols.ReadNonSymmetric(count - start);
            }

            if (_symbols.ReadLiteral(1) == 0)
            {
                return start + _symbols.ReadLiteral(bits);
            }

            start += size;
        }
    }
}
