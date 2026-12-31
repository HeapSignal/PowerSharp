// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <content>Transform blocks: order, prediction, coefficients and reconstruction (AV1 specification, sections 5.11.34 to 5.11.48 and 7.12.3).</content>
internal sealed partial class Av1TileDecoder
{
    private const int MaxCoefficients = 32 * 32;
    private const int LevelStride = 32 + 4;

    private readonly int[] _coefficients = new int[MaxCoefficients];
    private readonly byte[] _levels = new byte[LevelStride * (32 + 5)];
    private readonly byte[]?[] _quantizerMatrices = new byte[3 * 19][];
    private readonly int[] _dcQuantizers = new int[3];
    private readonly int[] _acQuantizers = new int[3];

    // What a block that is copied has at each unit: its transform sizes and types, for transforms of chroma and those that are split.
    private readonly byte[] _copyTransforms = new byte[32 * 32];
    private readonly byte[] _copyTypes = new byte[32 * 32];
    private int _usedColumns;
    private int _usedRows;
    private int _transformType;
    private bool _smoothNeighbor;
    private bool _smoothChromaNeighbor;

    private enum TransformClass
    {
        Both,
        Horizontal,
        Vertical,
    }

    private static ReadOnlySpan<byte> IntraTypesSet1 => [9, 0, 10, 11, 3, 1, 2];

    private static ReadOnlySpan<byte> IntraTypesSet2 => [9, 0, 3, 1, 2];

    private static ReadOnlySpan<byte> InterTypesSet1 => [9, 10, 11, 12, 13, 14, 15, 0, 1, 2, 4, 5, 3, 6, 7, 8];

    private static ReadOnlySpan<byte> InterTypesSet2 => [9, 10, 11, 0, 1, 2, 4, 5, 3, 6, 7, 8];

    /// <summary>The transform type of chroma by its intra mode.</summary>
    private static ReadOnlySpan<byte> ModeTypes => [0, 1, 2, 0, 3, 1, 2, 2, 1, 3, 1, 2, 3, 0];

    /// <summary>The intra mode that stands for a mode of the recursive filter when the transform type is read.</summary>
    private static ReadOnlySpan<byte> FilterModeDirections => [0, 1, 2, 6, 0];

    private static bool IsSmooth(int mode)
    {
        return mode is >= Av1IntraPredictor.SmoothMode and <= Av1IntraPredictor.SmoothHorizontalMode;
    }

    private static TransformClass ClassOf(int type)
    {
        return type switch
        {
            10 or 12 or 14 => TransformClass.Vertical,
            11 or 13 or 15 => TransformClass.Horizontal,
            _ => TransformClass.Both,
        };
    }

    private static ReadOnlySpan<ushort> DefaultScan(int transform)
    {
        return transform switch
        {
            0 => Av1Tables.DefaultScan4x4,
            1 => Av1Tables.DefaultScan8x8,
            2 => Av1Tables.DefaultScan16x16,
            5 => Av1Tables.DefaultScan4x8,
            6 => Av1Tables.DefaultScan8x4,
            7 => Av1Tables.DefaultScan8x16,
            8 => Av1Tables.DefaultScan16x8,
            9 or 17 => Av1Tables.DefaultScan16x32,
            10 or 18 => Av1Tables.DefaultScan32x16,
            13 => Av1Tables.DefaultScan4x16,
            14 => Av1Tables.DefaultScan16x4,
            15 => Av1Tables.DefaultScan8x32,
            16 => Av1Tables.DefaultScan32x8,
            _ => Av1Tables.DefaultScan32x32,
        };
    }

    // residual
    private void DecodeResidual()
    {
        if (!_skip)
        {
            PrepareQuantizers();
        }

        FindSmoothNeighbors();
        int chunkWidth = Math.Min(_width4, 16);
        int chunkHeight = Math.Min(_height4, 16);
        int planes = _hasChroma ? _planeCount : 1;
        int uvTransform = 0;
        if (_hasChroma && !_lossless)
        {
            uvTransform = Av1Sizes.FindTransform(
                Math.Min(Av1Sizes.BlockWidthLog2[_uvBlockSize] + 2, 5),
                Math.Min(Av1Sizes.BlockHeightLog2[_uvBlockSize] + 2, 5));
        }

        for (int chunkY = 0; chunkY < _height4; chunkY += chunkHeight)
        {
            for (int chunkX = 0; chunkX < _width4; chunkX += chunkWidth)
            {
                for (int plane = 0; plane < planes; plane++)
                {
                    int subX = plane == 0 ? 0 : _subX;
                    int subY = plane == 0 ? 0 : _subY;
                    int width = Math.Max(chunkWidth >> subX, 1);
                    int height = Math.Max(chunkHeight >> subY, 1);
                    int startX = chunkX >> subX;
                    int startY = chunkY >> subY;
                    if (_copied && !_lossless && plane == 0)
                    {
                        DecodeTransformTree(startX, startY, width, height);
                        continue;
                    }

                    int transform = plane == 0 ? _transformSize : uvTransform;
                    int stepX = 1 << (Av1Sizes.TxWidthLog2[transform] - 2);
                    int stepY = 1 << (Av1Sizes.TxHeightLog2[transform] - 2);
                    for (int y = 0; y < height; y += stepY)
                    {
                        for (int x = 0; x < width; x += stepX)
                        {
                            DecodeTransformBlock(plane, transform, startX + x, startY + y);
                        }
                    }
                }
            }
        }
    }

    // transform_tree, in units of 4 samples from the start of the block
    private void DecodeTransformTree(int x, int y, int width, int height)
    {
        if (_column + x >= _miColumns || _row + y >= _miRows)
        {
            return;
        }

        int transform = _copyTransforms[(y * 32) + x];
        if (width <= 1 << (Av1Sizes.TxWidthLog2[transform] - 2) && height <= 1 << (Av1Sizes.TxHeightLog2[transform] - 2))
        {
            DecodeTransformBlock(0, Av1Sizes.FindTransform(BitOperations.Log2((uint)width) + 2, BitOperations.Log2((uint)height) + 2), x, y);
            return;
        }

        int stepX = width >= height ? width / 2 : width;
        int stepY = height >= width ? height / 2 : height;
        for (int j = 0; j < height; j += stepY)
        {
            for (int i = 0; i < width; i += stepX)
            {
                DecodeTransformTree(x + i, y + j, stepX, stepY);
            }
        }
    }

    // get_filter_type for luma and chroma
    private void FindSmoothNeighbors()
    {
        int row = _row & 31;
        _smoothNeighbor = (_availableAbove && IsSmooth(_aboveMode[_column])) || (_availableLeft && IsSmooth(_leftMode[row]));
        _smoothChromaNeighbor = (_availableAboveChroma && IsSmooth(_aboveUvMode[_column | _subX]))
            || (_availableLeftChroma && IsSmooth(_leftUvMode[row | _subY]));
    }

    // transform_block; x and y are the units of 4 samples from the start of the block in this plane.
    private void DecodeTransformBlock(int plane, int transform, int x, int y)
    {
        int subX = plane == 0 ? 0 : _subX;
        int subY = plane == 0 ? 0 : _subY;
        int column = (_column >> subX) + x;
        int row = (_row >> subY) + y;
        int columns = _miColumns >> subX;
        int rows = _miRows >> subY;
        if (column >= columns || row >= rows)
        {
            return;
        }

        int widthLog2 = Av1Sizes.TxWidthLog2[transform];
        int heightLog2 = Av1Sizes.TxHeightLog2[transform];
        int stepX = 1 << (widthLog2 - 2);
        int stepY = 1 << (heightLog2 - 2);
        int startX = column * 4;
        int startY = row * 4;
        int mask = _sequence.Use128x128Superblock ? 31 : 15;
        int decodedAt = (plane * DecodedStride * DecodedStride) + (((row & (mask >> subY)) + 1) * DecodedStride) + (column & (mask >> subX)) + 1;
        Av1Plane target = _frame.Planes[plane];
        if (!_copied)
        {
            if ((plane == 0 ? _paletteSize : _uvPaletteSize) > 0)
            {
                PredictPalette(plane, startX, startY, x * 4, y * 4, 1 << widthLog2, 1 << heightLog2);
            }
            else
            {
                var area = new Av1IntraPredictor.Area(
                    startX,
                    startY,
                    widthLog2,
                    heightLog2,
                    columns * 4,
                    rows * 4,
                    x > 0 || (plane == 0 ? _availableLeft : _availableLeftChroma),
                    y > 0 || (plane == 0 ? _availableAbove : _availableAboveChroma),
                    _decoded[decodedAt - DecodedStride + stepX],
                    _decoded[decodedAt + (stepY * DecodedStride) - 1],
                    plane == 0 ? _smoothNeighbor : _smoothChromaNeighbor);
                bool chromaFromLuma = plane > 0 && _uvMode == Av1IntraPredictor.ChromaFromLumaMode;
                _predictor.Predict(
                    target.Samples,
                    target.Stride,
                    area,
                    plane == 0 ? _mode : chromaFromLuma ? Av1IntraPredictor.DcMode : _uvMode,
                    plane == 0 ? _angleDelta : _uvAngleDelta,
                    plane == 0 ? _filterMode : -1);
                if (chromaFromLuma)
                {
                    Av1Plane luma = _frame.Planes[0];
                    int alpha = plane == 1 ? _cflAlphaU : _cflAlphaV;
                    _predictor.AddChromaFromLuma(luma.Samples, luma.Stride, target.Samples, target.Stride, area, _subX, _subY, _lumaEndX, _lumaEndY, alpha);
                }
            }

            if (plane == 0)
            {
                _lumaEndX = startX + (1 << widthLog2);
                _lumaEndY = startY + (1 << heightLog2);
            }
        }

        if (!_skip && ReadCoefficients(plane, column, row, transform))
        {
            int length = Math.Min(1 << heightLog2, 32);
            Av1InverseTransform.Add(
                _coefficients,
                _usedColumns,
                _usedRows,
                transform,
                _transformType,
                _lossless,
                target.Samples.AsSpan((startY * target.Stride) + startX),
                target.Stride,
                _sequence.BitDepth);
            _coefficients.AsSpan(0, _usedColumns * length).Clear();
        }

        byte[] sizes = _frame.TransformSizes[plane];
        int visible = Math.Min(stepX, columns - column);
        for (int i = 0; i < stepY; i++)
        {
            _decoded.AsSpan(decodedAt + (i * DecodedStride), stepX).Fill(true);
            if (row + i < rows)
            {
                sizes.AsSpan(((row + i) * columns) + column, visible).Fill((byte)transform);
            }
        }
    }

    private void PrepareQuantizers()
    {
        int index = _header.GetQIndex(_segment, _currentQIndex);
        int depth = (_sequence.BitDepth - 8) >> 1;
        for (int plane = 0; plane < _planeCount; plane++)
        {
            _dcQuantizers[plane] = Av1Tables.DcQlookup[(depth * 256) + Math.Clamp(index + _header.DeltaQDc[plane], 0, 255)];
            _acQuantizers[plane] = Av1Tables.AcQlookup[(depth * 256) + Math.Clamp(index + _header.DeltaQAc[plane], 0, 255)];
        }
    }

    // get_tx_set: 0 for DCT only.
    private int TransformSet(int transform)
    {
        int up = Av1Sizes.SquareTransformUp(transform);
        if (up > Av1Sizes.Tx32x32)
        {
            return 0;
        }

        bool large = Av1Sizes.SquareTransform(transform) == Av1Sizes.Tx16x16;
        if (_copied)
        {
            return _header.ReducedTxSet || up == Av1Sizes.Tx32x32 ? 3 : large ? 2 : 1;
        }

        return up == Av1Sizes.Tx32x32 ? 0 : _header.ReducedTxSet || large ? 2 : 1;
    }

    // transform_type
    private int ReadTransformType(int transform)
    {
        int set = TransformSet(transform);
        if (set == 0 || _header.GetQIndex(_segment, _header.BaseQIndex) == 0)
        {
            return Av1InverseTransform.DctDct;
        }

        int square = Av1Sizes.SquareTransform(transform);
        if (_copied)
        {
            return set switch
            {
                1 => InterTypesSet1[_symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.InterTxTypeSet1 + (square * Av1DefaultCdfs.InterTxTypeSet1Length), 16)],
                2 => InterTypesSet2[_symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.InterTxTypeSet2, 12)],
                _ => _symbols.ReadFlag(_cdfs, Av1DefaultCdfs.InterTxTypeSet3 + (square * Av1DefaultCdfs.InterTxTypeSet3Length))
                    ? Av1InverseTransform.DctDct
                    : Av1InverseTransform.Identity,
            };
        }

        int context = (square * 13) + (_filterMode >= 0 ? FilterModeDirections[_filterMode] : _mode);
        return set == 1
            ? IntraTypesSet1[_symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.IntraTxTypeSet1 + (context * Av1DefaultCdfs.IntraTxTypeSet1Length), 7)]
            : IntraTypesSet2[_symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.IntraTxTypeSet2 + (context * Av1DefaultCdfs.IntraTxTypeSet2Length), 5)];
    }

    // compute_tx_type for chroma
    private int ChromaTransformType(int transform, int column, int row)
    {
        if (_lossless || Av1Sizes.SquareTransformUp(transform) > Av1Sizes.Tx32x32)
        {
            return Av1InverseTransform.DctDct;
        }

        int set = TransformSet(transform);
        int type;
        if (_copied)
        {
            int x = Math.Max((column << _subX) - _column, 0);
            int y = Math.Max((row << _subY) - _row, 0);
            type = _copyTypes[(y * 32) + x];
            bool known = set switch
            {
                1 => true,
                2 => type < 12,
                3 => type is Av1InverseTransform.DctDct or Av1InverseTransform.Identity,
                _ => type == Av1InverseTransform.DctDct,
            };
            return known ? type : Av1InverseTransform.DctDct;
        }

        // Every type that a mode names is in both sets with more than the DCT.
        type = ModeTypes[_uvMode];
        return set == 0 ? Av1InverseTransform.DctDct : type;
    }

    private int LevelContext(int plane, int column, int row, int transform, int width4, int height4)
    {
        ReadOnlySpan<byte> above = _aboveLevel[plane].AsSpan(column, width4);
        ReadOnlySpan<byte> left = _leftLevel[plane].AsSpan(row, height4);
        int top = 0;
        int side = 0;
        if (plane > 0)
        {
            ReadOnlySpan<byte> aboveDc = _aboveDc[plane].AsSpan(column, width4);
            ReadOnlySpan<byte> leftDc = _leftDc[plane].AsSpan(row, height4);
            for (int i = 0; i < above.Length; i++)
            {
                top |= above[i] | aboveDc[i];
            }

            for (int i = 0; i < left.Length; i++)
            {
                side |= left[i] | leftDc[i];
            }

            int blockLog2 = Av1Sizes.BlockWidthLog2[_uvBlockSize] + Av1Sizes.BlockHeightLog2[_uvBlockSize] + 4;
            bool smaller = blockLog2 > Av1Sizes.TxWidthLog2[transform] + Av1Sizes.TxHeightLog2[transform];
            return 7 + (top != 0 ? 1 : 0) + (side != 0 ? 1 : 0) + (smaller ? 3 : 0);
        }

        if (Av1Sizes.TxWidthLog2[transform] == Av1Sizes.BlockWidthLog2[_size] + 2 && Av1Sizes.TxHeightLog2[transform] == Av1Sizes.BlockHeightLog2[_size] + 2)
        {
            return 0;
        }

        foreach (byte level in above)
        {
            top = Math.Max(top, level);
        }

        foreach (byte level in left)
        {
            side = Math.Max(side, level);
        }

        int most = Math.Max(top, side);
        int least = Math.Min(top, side);
        return least == 0
            ? (most == 0 ? 1 : most > 3 ? 3 : 2)
            : most <= 3 ? 4 : least <= 3 ? 5 : 6;
    }

    // coeffs: reads the coefficients of a transform block and dequantizes them. False when all are 0.
    private bool ReadCoefficients(int plane, int column, int row, int transform)
    {
        int subX = plane == 0 ? 0 : _subX;
        int subY = plane == 0 ? 0 : _subY;
        int widthLog2 = Av1Sizes.TxWidthLog2[transform];
        int heightLog2 = Av1Sizes.TxHeightLog2[transform];
        int width4 = 1 << (widthLog2 - 2);
        int height4 = 1 << (heightLog2 - 2);
        int leftAt = row & (31 >> subY);
        int visibleWidth = Math.Min(width4, (_miColumns >> subX) - column);
        int visibleHeight = Math.Min(height4, (_miRows >> subY) - row);
        int sizeContext = (Av1Sizes.SquareTransform(transform) + Av1Sizes.SquareTransformUp(transform) + 1) >> 1;
        int context = LevelContext(plane, column, leftAt, transform, visibleWidth, visibleHeight);
        bool allZero = _symbols.ReadFlag(_cdfs, Av1DefaultCdfs.TxbSkip + (((sizeContext * 13) + context) * Av1DefaultCdfs.TxbSkipLength));
        if (plane == 0)
        {
            _transformType = allZero ? Av1InverseTransform.DctDct : ReadTransformType(transform);
            if (_copied)
            {
                int x = column - _column;
                int y = row - _row;
                for (int i = 0; i < height4; i++)
                {
                    _copyTypes.AsSpan(((y + i) * 32) + x, width4).Fill((byte)_transformType);
                }
            }
        }

        int cumulative = 0;
        int dcCategory = 0;
        if (!allZero)
        {
            if (plane > 0)
            {
                _transformType = ChromaTransformType(transform, column, row);
            }

            int dcContext = DcSignContext(plane, column, leftAt, visibleWidth, visibleHeight);
            ReadLevels(plane, transform, sizeContext, dcContext, out cumulative, out dcCategory);
        }

        _aboveLevel[plane].AsSpan(column, width4).Fill((byte)cumulative);
        _aboveDc[plane].AsSpan(column, width4).Fill((byte)dcCategory);
        _leftLevel[plane].AsSpan(leftAt, height4).Fill((byte)cumulative);
        _leftDc[plane].AsSpan(leftAt, height4).Fill((byte)dcCategory);
        return !allZero;
    }

    private int DcSignContext(int plane, int column, int row, int width4, int height4)
    {
        // 1 stands for a negative and 2 for a positive DC.
        int balance = 0;
        foreach (byte sign in _aboveDc[plane].AsSpan(column, width4))
        {
            balance += sign == 0 ? 0 : (2 * sign) - 3;
        }

        foreach (byte sign in _leftDc[plane].AsSpan(row, height4))
        {
            balance += sign == 0 ? 0 : (2 * sign) - 3;
        }

        return balance == 0 ? 0 : balance < 0 ? 1 : 2;
    }

    private int ReadEndOfBlock(int plane, int sizeContext, int areaLog2, bool both)
    {
        int type = plane > 0 ? 1 : 0;
        int pair = (type * 2) + (both ? 0 : 1);
        int point = 1 + areaLog2 switch
        {
            4 => _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.EobPt16 + (pair * Av1DefaultCdfs.EobPt16Length), 5),
            5 => _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.EobPt32 + (pair * Av1DefaultCdfs.EobPt32Length), 6),
            6 => _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.EobPt64 + (pair * Av1DefaultCdfs.EobPt64Length), 7),
            7 => _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.EobPt128 + (pair * Av1DefaultCdfs.EobPt128Length), 8),
            8 => _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.EobPt256 + (pair * Av1DefaultCdfs.EobPt256Length), 9),
            9 => _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.EobPt512 + (type * Av1DefaultCdfs.EobPt512Length), 10),
            _ => _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.EobPt1024 + (type * Av1DefaultCdfs.EobPt1024Length), 11),
        };
        if (point < 3)
        {
            return point;
        }

        int bits = point - 2;
        int offset = Av1DefaultCdfs.EobExtra + ((((((sizeContext * 2) + type) * 9) + point - 3) * Av1DefaultCdfs.EobExtraLength));
        int extra = _symbols.ReadFlag(_cdfs, offset) ? 1 : 0;
        for (int i = 1; i < bits; i++)
        {
            extra = (extra << 1) | _symbols.ReadLiteral(1);
        }

        return (1 << bits) + 1 + extra;
    }

    private void ReadLevels(int plane, int transform, int sizeContext, int dcContext, out int cumulative, out int dcCategory)
    {
        int type = plane > 0 ? 1 : 0;
        int widthLog2 = Math.Min((int)Av1Sizes.TxWidthLog2[transform], 5);
        int heightLog2 = Math.Min((int)Av1Sizes.TxHeightLog2[transform], 5);
        int width = 1 << widthLog2;
        int height = 1 << heightLog2;
        TransformClass kind = ClassOf(_transformType);
        int end = ReadEndOfBlock(plane, sizeContext, widthLog2 + heightLog2, kind == TransformClass.Both);
        ReadOnlySpan<ushort> scan = kind == TransformClass.Both ? DefaultScan(transform) : default;
        ReadOnlySpan<byte> offsets = Av1Tables.CoeffBaseCtxOffset.Slice(transform * 25, 25);
        Span<byte> levels = _levels.AsSpan(0, LevelStride * (height + 4));
        levels.Clear();
        int baseOffset = Av1DefaultCdfs.CoeffBase + (((sizeContext * 2) + type) * 42 * Av1DefaultCdfs.CoeffBaseLength);
        int rangeOffset = Av1DefaultCdfs.CoeffBr + (((Math.Min(sizeContext, 3) * 2) + type) * 21 * Av1DefaultCdfs.CoeffBrLength);
        for (int c = end - 1; c >= 0; c--)
        {
            Locate(c, kind, scan, widthLog2, heightLog2, out int x, out int y);
            int at = (y * LevelStride) + x;
            int level;
            if (c == end - 1)
            {
                int eighth = 1 << (widthLog2 + heightLog2 - 3);
                int context = c == 0 ? 0 : c <= eighth ? 1 : c <= 2 * eighth ? 2 : 3;
                int offset = Av1DefaultCdfs.CoeffBaseEob + (((((sizeContext * 2) + type) * 4) + context) * Av1DefaultCdfs.CoeffBaseEobLength);
                level = 1 + _symbols.ReadSymbol(_cdfs, offset, 3);
            }
            else
            {
                int context = BaseContext(levels, at, x, y, kind, offsets);
                level = _symbols.ReadSymbol(_cdfs, baseOffset + (context * Av1DefaultCdfs.CoeffBaseLength), 4);
            }

            if (level > 2)
            {
                int offset = rangeOffset + (RangeContext(levels, at, x, y, kind) * Av1DefaultCdfs.CoeffBrLength);
                for (int i = 0; i < 4; i++)
                {
                    int more = _symbols.ReadSymbol(_cdfs, offset, 4);
                    level += more;
                    if (more < 3)
                    {
                        break;
                    }
                }
            }

            levels[at] = (byte)level;
        }

        ReadSigns(plane, transform, end, kind, scan, levels, dcContext, out cumulative, out dcCategory);
    }

    private static void Locate(int index, TransformClass kind, ReadOnlySpan<ushort> scan, int widthLog2, int heightLog2, out int x, out int y)
    {
        if (kind == TransformClass.Horizontal)
        {
            x = index >> heightLog2;
            y = index & ((1 << heightLog2) - 1);
            return;
        }

        int position = kind == TransformClass.Both ? scan[index] : index;
        x = position & ((1 << widthLog2) - 1);
        y = position >> widthLog2;
    }

    // get_coeff_base_ctx
    private static int BaseContext(ReadOnlySpan<byte> levels, int at, int x, int y, TransformClass kind, ReadOnlySpan<byte> offsets)
    {
        int sum = Math.Min((int)levels[at + 1], 3) + Math.Min((int)levels[at + LevelStride], 3);
        switch (kind)
        {
            case TransformClass.Both:
                if (at == 0)
                {
                    return 0;
                }

                sum += Math.Min((int)levels[at + LevelStride + 1], 3) + Math.Min((int)levels[at + 2], 3) + Math.Min((int)levels[at + (2 * LevelStride)], 3);
                return Math.Min((sum + 1) >> 1, 4) + offsets[(Math.Min(y, 4) * 5) + Math.Min(x, 4)];
            case TransformClass.Horizontal:
                sum += Math.Min((int)levels[at + 2], 3) + Math.Min((int)levels[at + 3], 3) + Math.Min((int)levels[at + 4], 3);
                return Math.Min((sum + 1) >> 1, 4) + 26 + (5 * Math.Min(x, 2));
            default:
                sum += Math.Min((int)levels[at + (2 * LevelStride)], 3) + Math.Min((int)levels[at + (3 * LevelStride)], 3)
                    + Math.Min((int)levels[at + (4 * LevelStride)], 3);
                return Math.Min((sum + 1) >> 1, 4) + 26 + (5 * Math.Min(y, 2));
        }
    }

    // The context of coeff_br
    private static int RangeContext(ReadOnlySpan<byte> levels, int at, int x, int y, TransformClass kind)
    {
        int sum = levels[at + 1] + levels[at + LevelStride];
        sum += kind switch
        {
            TransformClass.Both => levels[at + LevelStride + 1],
            TransformClass.Horizontal => levels[at + 2],
            _ => levels[at + (2 * LevelStride)],
        };
        int context = Math.Min((sum + 1) >> 1, 6);
        if (at == 0)
        {
            return context;
        }

        bool first = kind switch
        {
            TransformClass.Both => x < 2 && y < 2,
            TransformClass.Horizontal => x == 0,
            _ => y == 0,
        };
        return context + (first ? 7 : 14);
    }

    private void ReadSigns(
        int plane,
        int transform,
        int end,
        TransformClass kind,
        ReadOnlySpan<ushort> scan,
        ReadOnlySpan<byte> levels,
        int dcContext,
        out int cumulative,
        out int dcCategory)
    {
        int fullLog2 = Av1Sizes.TxWidthLog2[transform] + Av1Sizes.TxHeightLog2[transform];
        int widthLog2 = Math.Min((int)Av1Sizes.TxWidthLog2[transform], 5);
        int heightLog2 = Math.Min((int)Av1Sizes.TxHeightLog2[transform], 5);
        int shift = fullLog2 > 10 ? 2 : fullLog2 > 8 ? 1 : 0;
        int most = (1 << (7 + _sequence.BitDepth)) - 1;
        ReadOnlySpan<byte> matrix = _header.UsingQuantizerMatrix && !_lossless && _transformType < Av1InverseTransform.Identity && _header.QuantizerMatrixLevel[plane] < 15
            ? GetQuantizerMatrix(plane, transform)
            : default;
        cumulative = 0;
        dcCategory = 0;
        int columns = 0;
        int rows = 0;
        for (int c = 0; c < end; c++)
        {
            Locate(c, kind, scan, widthLog2, heightLog2, out int x, out int y);
            int level = levels[(y * LevelStride) + x];
            if (level == 0)
            {
                continue;
            }

            bool negative = c == 0
                ? _symbols.ReadFlag(_cdfs, Av1DefaultCdfs.DcSign + ((((plane > 0 ? 1 : 0) * 3) + dcContext) * Av1DefaultCdfs.DcSignLength))
                : _symbols.ReadLiteral(1) != 0;
            if (level > 14)
            {
                level = 14 + ReadGolomb();
            }

            level &= 0xFFFFF;
            if (c == 0)
            {
                dcCategory = negative ? 1 : 2;
            }

            cumulative = Math.Min(cumulative + level, 63);
            int quantizer = c == 0 ? _dcQuantizers[plane] : _acQuantizers[plane];
            if (!matrix.IsEmpty)
            {
                quantizer = ((quantizer * matrix[(y << widthLog2) + x]) + 16) >> 5;
            }

            // Only 24 bits of the product count, so it may wrap.
            int value = (int)(((uint)level * (uint)quantizer) & 0xFFFFFF) >> shift;
            _coefficients[(x << heightLog2) + y] = negative ? -Math.Min(value, most + 1) : Math.Min(value, most);
            columns = Math.Max(columns, x + 1);
            rows = Math.Max(rows, y + 1);
        }

        _usedColumns = columns;
        _usedRows = rows;
    }

    // The part of a level above 14, an Exp-Golomb code.
    private int ReadGolomb()
    {
        int length = 1;
        while (_symbols.ReadLiteral(1) == 0)
        {
            length++;
            if (length > 20)
            {
                throw new Av1TileException("A coefficient of an AV1 block is too large.");
            }
        }

        return (1 << (length - 1)) | _symbols.ReadLiteral(length - 1);
    }

    // Section 9.5.2
    private ReadOnlySpan<byte> GetQuantizerMatrix(int plane, int transform)
    {
        ref byte[]? matrix = ref _quantizerMatrices[(plane * 19) + transform];
        if (matrix is not null)
        {
            return matrix;
        }

        int width = Math.Min(1 << Av1Sizes.TxWidthLog2[transform], 32);
        int height = Math.Min(1 << Av1Sizes.TxHeightLog2[transform], 32);
        int set = (_header.QuantizerMatrixLevel[plane] * 2) + (plane > 0 ? 1 : 0);
        ReadOnlySpan<byte> square = Av1Tables.QuantizerMatrixSquare.Slice(set * 528, 528);
        ReadOnlySpan<byte> wide = Av1Tables.QuantizerMatrixWide.Slice(set * 512, 512);
        int ratioX = (width >= height ? 32 : 16) / width;
        int ratioY = (width <= height ? 32 : 16) / height;
        matrix = new byte[width * height];
        for (int i = 0; i < matrix.Length; i++)
        {
            int x = (ratioX * (i % width)) + ((ratioX + 1) / 2) - 1;
            int y = (ratioY * (i / width)) + ((ratioY + 1) / 2) - 1;
            int high = Math.Max(x, y);
            matrix[i] = width == height
                ? square[(high * (high + 1) / 2) + Math.Min(x, y)]
                : width > height ? wide[(y * 32) + x] : wide[(x * 32) + y];
        }

        return matrix;
    }
}
