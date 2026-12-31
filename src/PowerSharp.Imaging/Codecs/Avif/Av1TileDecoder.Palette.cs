// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <content>Palettes (AV1 specification, sections 5.11.46 and 5.11.49, 5.11.50 and 7.11.4).</content>
internal sealed partial class Av1TileDecoder
{
    private const int MaxPalette = 8;
    private const int MapStride = 64;

    private readonly byte[][] _abovePaletteSize;
    private readonly byte[][] _leftPaletteSize = [new byte[LeftUnits], new byte[LeftUnits]];
    private readonly ushort[][] _abovePalette;
    private readonly ushort[][] _leftPalette = [new ushort[LeftUnits * MaxPalette], new ushort[LeftUnits * MaxPalette]];
    private readonly ushort[][] _palettes = [new ushort[MaxPalette], new ushort[MaxPalette], new ushort[MaxPalette]];
    private readonly byte[] _colorMap = new byte[MapStride * MapStride];
    private readonly byte[] _uvColorMap = new byte[MapStride * MapStride];
    private int _paletteSize;
    private int _uvPaletteSize;

    /// <summary>The context for the hash of the scores of the neighbors.</summary>
    private static ReadOnlySpan<byte> PaletteColorContext => [0, 0, 0, 0, 0, 4, 3, 2, 1];

    private static ReadOnlySpan<short> PaletteYOffsets =>
    [
        Av1DefaultCdfs.PaletteSize2YColor, Av1DefaultCdfs.PaletteSize3YColor, Av1DefaultCdfs.PaletteSize4YColor, Av1DefaultCdfs.PaletteSize5YColor,
        Av1DefaultCdfs.PaletteSize6YColor, Av1DefaultCdfs.PaletteSize7YColor, Av1DefaultCdfs.PaletteSize8YColor,
    ];

    private static ReadOnlySpan<short> PaletteUvOffsets =>
    [
        Av1DefaultCdfs.PaletteSize2UvColor, Av1DefaultCdfs.PaletteSize3UvColor, Av1DefaultCdfs.PaletteSize4UvColor, Av1DefaultCdfs.PaletteSize5UvColor,
        Av1DefaultCdfs.PaletteSize6UvColor, Av1DefaultCdfs.PaletteSize7UvColor, Av1DefaultCdfs.PaletteSize8UvColor,
    ];

    // palette_mode_info
    private void ReadPaletteModes()
    {
        int sizeContext = Av1Sizes.BlockWidthLog2[_size] + Av1Sizes.BlockHeightLog2[_size] - 2;
        if (_mode == Av1IntraPredictor.DcMode)
        {
            int context = _availableAbove && _abovePaletteSize[0][_column] > 0 ? 1 : 0;
            context += _availableLeft && _leftPaletteSize[0][_row & 31] > 0 ? 1 : 0;
            if (_symbols.ReadFlag(_cdfs, Av1DefaultCdfs.PaletteYMode + (((sizeContext * 3) + context) * Av1DefaultCdfs.PaletteYModeLength)))
            {
                _paletteSize = 2 + _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.PaletteYSize + (sizeContext * Av1DefaultCdfs.PaletteYSizeLength), 7);
                ReadSortedPalette(0, _paletteSize, 1);
            }
        }

        if (!_hasChroma || _uvMode != Av1IntraPredictor.DcMode)
        {
            return;
        }

        if (_symbols.ReadFlag(_cdfs, Av1DefaultCdfs.PaletteUvMode + ((_paletteSize > 0 ? 1 : 0) * Av1DefaultCdfs.PaletteUvModeLength)))
        {
            _uvPaletteSize = 2 + _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.PaletteUvSize + (sizeContext * Av1DefaultCdfs.PaletteUvSizeLength), 7);
            ReadSortedPalette(1, _uvPaletteSize, 0);
            ReadPaletteV();
        }
    }

    // The colors of Y or U: some from the neighbors, the others in rising order as differences of at least "least".
    private void ReadSortedPalette(int plane, int size, int least)
    {
        int bitDepth = _sequence.BitDepth;
        int peak = (1 << bitDepth) - 1;
        Span<ushort> palette = _palettes[plane].AsSpan(0, size);
        Span<ushort> cache = stackalloc ushort[MaxPalette * 2];
        int cached = MergePalettes(plane, cache);
        int index = 0;
        for (int i = 0; i < cached && index < size; i++)
        {
            if (_symbols.ReadLiteral(1) != 0)
            {
                palette[index++] = cache[i];
            }
        }

        if (index < size)
        {
            palette[index++] = (ushort)_symbols.ReadLiteral(bitDepth);
        }

        if (index < size)
        {
            int bits = bitDepth - 3 + _symbols.ReadLiteral(2);
            for (; index < size; index++)
            {
                int color = Math.Min(palette[index - 1] + _symbols.ReadLiteral(bits) + least, peak);
                palette[index] = (ushort)color;
                int range = peak + 1 - color - least;
                bits = Math.Min(bits, range < 2 ? 0 : BitOperations.Log2((uint)range - 1) + 1);
            }
        }

        palette.Sort();
    }

    private void ReadPaletteV()
    {
        int bitDepth = _sequence.BitDepth;
        Span<ushort> palette = _palettes[2].AsSpan(0, _uvPaletteSize);
        if (_symbols.ReadLiteral(1) == 0)
        {
            for (int i = 0; i < palette.Length; i++)
            {
                palette[i] = (ushort)_symbols.ReadLiteral(bitDepth);
            }

            return;
        }

        int bits = bitDepth - 4 + _symbols.ReadLiteral(2);
        int color = _symbols.ReadLiteral(bitDepth);
        palette[0] = (ushort)color;
        for (int i = 1; i < palette.Length; i++)
        {
            int delta = _symbols.ReadLiteral(bits);
            if (delta != 0 && _symbols.ReadLiteral(1) != 0)
            {
                delta = -delta;
            }

            color = (color + delta) & ((1 << bitDepth) - 1);
            palette[i] = (ushort)color;
        }
    }

    // get_palette_cache
    private int MergePalettes(int plane, Span<ushort> cache)
    {
        int row = _row & 31;
        int aboveCount = (_row & 15) != 0 && _availableAbove ? _abovePaletteSize[plane][_column] : 0;
        int leftCount = _availableLeft ? _leftPaletteSize[plane][row] : 0;
        ReadOnlySpan<ushort> above = _abovePalette[plane].AsSpan(_column * MaxPalette, aboveCount);
        ReadOnlySpan<ushort> left = _leftPalette[plane].AsSpan(row * MaxPalette, leftCount);
        int count = 0;
        while (!above.IsEmpty || !left.IsEmpty)
        {
            ushort color;
            if (above.IsEmpty || (!left.IsEmpty && left[0] < above[0]))
            {
                color = left[0];
                left = left[1..];
            }
            else
            {
                color = above[0];
                above = above[1..];
                if (!left.IsEmpty && left[0] == color)
                {
                    left = left[1..];
                }
            }

            if (count == 0 || cache[count - 1] != color)
            {
                cache[count++] = color;
            }
        }

        return count;
    }

    private void StorePalette(int row)
    {
        if (!_header.AllowScreenContentTools)
        {
            return;
        }

        for (int plane = 0; plane < 2; plane++)
        {
            int size = plane == 0 ? _paletteSize : _uvPaletteSize;
            _abovePaletteSize[plane].AsSpan(_column, _width4).Fill((byte)size);
            _leftPaletteSize[plane].AsSpan(row, _height4).Fill((byte)size);
            if (size == 0)
            {
                continue;
            }

            ReadOnlySpan<ushort> palette = _palettes[plane].AsSpan(0, size);
            for (int i = 0; i < _width4; i++)
            {
                palette.CopyTo(_abovePalette[plane].AsSpan((_column + i) * MaxPalette));
            }

            for (int i = 0; i < _height4; i++)
            {
                palette.CopyTo(_leftPalette[plane].AsSpan((row + i) * MaxPalette));
            }
        }
    }

    // palette_tokens
    private void ReadPaletteTokens()
    {
        int width = _width4 * 4;
        int height = _height4 * 4;
        int visibleWidth = Math.Min(width, (_miColumns - _column) * 4);
        int visibleHeight = Math.Min(height, (_miRows - _row) * 4);
        if (_paletteSize > 0)
        {
            ReadColorMap(_colorMap, _paletteSize, PaletteYOffsets[_paletteSize - 2], width, height, visibleWidth, visibleHeight);
        }

        if (_uvPaletteSize > 0)
        {
            // Blocks of 4 by 16 luma samples share a chroma block of at least 4 samples with their neighbor.
            int addX = width >> _subX < 4 ? 2 : 0;
            int addY = height >> _subY < 4 ? 2 : 0;
            ReadColorMap(
                _uvColorMap,
                _uvPaletteSize,
                PaletteUvOffsets[_uvPaletteSize - 2],
                (width >> _subX) + addX,
                (height >> _subY) + addY,
                (visibleWidth >> _subX) + addX,
                (visibleHeight >> _subY) + addY);
        }
    }

    private void ReadColorMap(byte[] map, int count, int offset, int width, int height, int visibleWidth, int visibleHeight)
    {
        Span<byte> order = stackalloc byte[MaxPalette];
        map[0] = (byte)_symbols.ReadNonSymmetric(count);
        for (int i = 1; i < visibleHeight + visibleWidth - 1; i++)
        {
            for (int x = Math.Min(i, visibleWidth - 1); x >= Math.Max(0, i - visibleHeight + 1); x--)
            {
                int y = i - x;
                int context = OrderColors(map, y, x, order);
                int color = _symbols.ReadSymbol(_cdfs, offset + (context * (count + 1)), count);
                map[(y * MapStride) + x] = order[color];
            }
        }

        for (int y = 0; y < visibleHeight; y++)
        {
            Span<byte> row = map.AsSpan(y * MapStride, width);
            row[visibleWidth..].Fill(row[visibleWidth - 1]);
        }

        for (int y = visibleHeight; y < height; y++)
        {
            map.AsSpan((visibleHeight - 1) * MapStride, width).CopyTo(map.AsSpan(y * MapStride));
        }
    }

    // get_palette_color_context: the colors of the neighbors come first, the one with the highest score at the front; equal scores keep
    // the order of the palette, and so do the colors behind them.
    private static int OrderColors(byte[] map, int y, int x, Span<byte> order)
    {
        Span<byte> scores = stackalloc byte[MaxPalette];
        scores.Clear();
        int at = (y * MapStride) + x;
        if (x > 0)
        {
            scores[map[at - 1]] += 2;
        }

        if (x > 0 && y > 0)
        {
            scores[map[at - MapStride - 1]]++;
        }

        if (y > 0)
        {
            scores[map[at - MapStride]] += 2;
        }

        int hash = 0;
        int placed = 0;
        for (int score = 5; score > 0; score--)
        {
            for (int color = 0; color < MaxPalette; color++)
            {
                if (scores[color] == score)
                {
                    hash += placed == 0 ? score : 2 * score;
                    order[placed++] = (byte)color;
                }
            }
        }

        for (int color = 0; color < MaxPalette; color++)
        {
            if (scores[color] == 0)
            {
                order[placed++] = (byte)color;
            }
        }

        return PaletteColorContext[hash];
    }

    private void PredictPalette(int plane, int x, int y, int blockX, int blockY, int width, int height)
    {
        Av1Plane target = _frame.Planes[plane];
        ReadOnlySpan<ushort> palette = _palettes[plane];
        byte[] map = plane == 0 ? _colorMap : _uvColorMap;
        for (int i = 0; i < height; i++)
        {
            Span<ushort> row = target.Samples.AsSpan(((y + i) * target.Stride) + x, width);
            ReadOnlySpan<byte> colors = map.AsSpan(((blockY + i) * MapStride) + blockX, width);
            for (int j = 0; j < row.Length; j++)
            {
                row[j] = palette[colors[j]];
            }
        }
    }
}
