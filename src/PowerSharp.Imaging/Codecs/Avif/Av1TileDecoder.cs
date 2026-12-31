// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>Tells that the data of a tile cannot be decoded; it does not leave the AV1 decoder.</summary>
/// <param name="message">What is wrong.</param>
internal sealed class Av1TileException(string message) : Exception(message);

/// <summary>
/// Decodes the blocks of one tile of a frame without references: syntax, prediction and residual (AV1 specification, sections 5.11 and 7.11
/// to 7.13).
/// </summary>
/// <remarks>
/// What the specification keeps for every unit of 4 by 4 samples is kept here for the row above and the column on the left only, unless a
/// later step needs all of it. Names that start with above are indexed by the column of the frame, those that start with left by the row
/// within the superblock.
/// </remarks>
internal sealed partial class Av1TileDecoder
{
    private const int LeftUnits = 32;
    private const int DecodedStride = 35;

    private readonly Av1Frame _frame;
    private readonly Av1SequenceHeader _sequence;
    private readonly Av1FrameHeader _header;
    private readonly Av1SymbolDecoder _symbols;
    private readonly ushort[] _cdfs = new ushort[Av1DefaultCdfs.Size];
    private readonly Av1IntraPredictor _predictor;
    private readonly int _rowStart;
    private readonly int _rowEnd;
    private readonly int _columnStart;
    private readonly int _columnEnd;
    private readonly int _miColumns;
    private readonly int _miRows;
    private readonly int _subX;
    private readonly int _subY;
    private readonly int _planeCount;

    private readonly byte[] _aboveWidthLog2;
    private readonly byte[] _leftHeightLog2 = new byte[LeftUnits];
    private readonly byte[] _aboveMode;
    private readonly byte[] _leftMode = new byte[LeftUnits];
    private readonly byte[] _aboveUvMode;
    private readonly byte[] _leftUvMode = new byte[LeftUnits];
    private readonly byte[] _aboveSkip;
    private readonly byte[] _leftSkip = new byte[LeftUnits];

    // The width or height of the transform that touches the next block, that of the whole block when it is copied without residual.
    private readonly byte[] _aboveTxWidth;
    private readonly byte[] _leftTxHeight = new byte[LeftUnits];

    // The width or height of a block that is copied, 0 for intra blocks.
    private readonly byte[] _aboveCopyWidth;
    private readonly byte[] _leftCopyHeight = new byte[LeftUnits];

    private readonly byte[][] _aboveLevel;
    private readonly byte[][] _leftLevel = [new byte[LeftUnits], new byte[LeftUnits], new byte[LeftUnits]];
    private readonly byte[][] _aboveDc;
    private readonly byte[][] _leftDc = [new byte[LeftUnits], new byte[LeftUnits], new byte[LeftUnits]];

    // Which units of the superblock and around it are decoded: 3 planes of 35 by 35 units, starting one row and one column outside.
    private readonly bool[] _decoded = new bool[3 * DecodedStride * DecodedStride];

    private readonly int[] _deltaLf = new int[4];
    private int _currentQIndex;
    private bool _readDeltas;

    // The block that is decoded.
    private int _row;
    private int _column;
    private int _size;
    private int _width4;
    private int _height4;
    private bool _hasChroma;
    private bool _availableAbove;
    private bool _availableLeft;
    private bool _availableAboveChroma;
    private bool _availableLeftChroma;
    private bool _skip;
    private int _segment;
    private bool _lossless;
    private bool _copied;
    private int _mode;
    private int _uvMode;
    private int _angleDelta;
    private int _uvAngleDelta;
    private int _filterMode;
    private int _cflAlphaU;
    private int _cflAlphaV;
    private int _transformSize;
    private int _uvBlockSize;
    private int _lumaEndX;
    private int _lumaEndY;

    /// <summary>Creates the decoder of a tile.</summary>
    /// <param name="frame">The frame that the tile belongs to.</param>
    /// <param name="tileRow">The row of the tile.</param>
    /// <param name="tileColumn">The column of the tile.</param>
    /// <param name="data">The buffer that holds the data.</param>
    /// <param name="start">Where the tile starts.</param>
    /// <param name="length">The bytes of the tile.</param>
    internal Av1TileDecoder(Av1Frame frame, int tileRow, int tileColumn, byte[] data, int start, int length)
    {
        _frame = frame;
        _sequence = frame.Sequence;
        _header = frame.Header;
        _symbols = new Av1SymbolDecoder(data, start, length, !_header.DisableCdfUpdate);
        _predictor = new Av1IntraPredictor(_sequence.BitDepth, _sequence.EnableIntraEdgeFilter);
        _rowStart = _header.TileRowStarts[tileRow];
        _rowEnd = _header.TileRowStarts[tileRow + 1];
        _columnStart = _header.TileColumnStarts[tileColumn];
        _columnEnd = _header.TileColumnStarts[tileColumn + 1];
        _miColumns = _header.MiColumns;
        _miRows = _header.MiRows;
        _subX = _sequence.SubsamplingX;
        _subY = _sequence.SubsamplingY;
        _planeCount = _sequence.PlaneCount;
        _currentQIndex = _header.BaseQIndex;

        // A block reaches at most to the end of its superblock.
        int columns = ((_miColumns + 31) & ~31) + 1;
        _aboveWidthLog2 = new byte[columns];
        _aboveMode = new byte[columns];
        _aboveUvMode = new byte[columns];
        _aboveSkip = new byte[columns];
        _aboveTxWidth = new byte[columns];
        _aboveCopyWidth = new byte[columns];
        _aboveLevel = [new byte[columns], new byte[columns], new byte[columns]];
        _aboveDc = [new byte[columns], new byte[columns], new byte[columns]];
        _abovePaletteSize = [new byte[columns], new byte[columns]];
        _abovePalette = _header.AllowScreenContentTools ? [new ushort[columns * 8], new ushort[columns * 8]] : [[], []];

        int quantizers = _header.BaseQIndex switch
        {
            <= 20 => 0,
            <= 60 => 1,
            <= 120 => 2,
            _ => 3,
        };
        Av1DefaultCdfs.Modes.CopyTo(_cdfs);
        Av1DefaultCdfs.Coefficients.Slice(quantizers * Av1DefaultCdfs.CoefficientsSize, Av1DefaultCdfs.CoefficientsSize)
            .CopyTo(_cdfs.AsSpan(Av1DefaultCdfs.CoefficientsStart));
        for (int plane = 0; plane < 3; plane++)
        {
            Av1RestorationReader.Reset(_restorationReferences.AsSpan(plane * 8, 8));
        }
    }

    /// <summary>Decodes the tile.</summary>
    /// <param name="cancellationToken">Checked at each row of superblocks.</param>
    /// <param name="error">What stopped the decoder, or <see langword="null"/>.</param>
    /// <returns>The first row of units that is not decoded.</returns>
    internal int Decode(CancellationToken cancellationToken, out string? error)
    {
        int size = _sequence.Use128x128Superblock ? Av1Sizes.Block128x128 : Av1Sizes.Block64x64;
        int units = 1 << Av1Sizes.BlockWidthLog2[size];
        error = null;
        for (int row = _rowStart; row < _rowEnd; row += units)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ClearLeft();
            try
            {
                for (int column = _columnStart; column < _columnEnd; column += units)
                {
                    _readDeltas = _header.DeltaQPresent;
                    ClearDecoded(row, column, units);
                    ReadRestoration(row, column, units);
                    DecodePartition(row, column, size);
                    if (_symbols.IsExhausted)
                    {
                        throw new Av1TileException("The data of an AV1 tile end too early.");
                    }
                }
            }
            catch (Av1TileException problem)
            {
                error = problem.Message;
                return row;
            }
        }

        return _rowEnd;
    }

    private void ClearLeft()
    {
        _leftHeightLog2.AsSpan().Clear();
        _leftMode.AsSpan().Clear();
        _leftUvMode.AsSpan().Clear();
        _leftSkip.AsSpan().Clear();
        _leftTxHeight.AsSpan().Clear();
        _leftCopyHeight.AsSpan().Clear();
        for (int plane = 0; plane < 3; plane++)
        {
            _leftLevel[plane].AsSpan().Clear();
            _leftDc[plane].AsSpan().Clear();
        }

        _leftPaletteSize[0].AsSpan().Clear();
        _leftPaletteSize[1].AsSpan().Clear();
    }

    // clear_block_decoded_flags
    private void ClearDecoded(int row, int column, int units)
    {
        for (int plane = 0; plane < _planeCount; plane++)
        {
            int subX = plane == 0 ? 0 : _subX;
            int subY = plane == 0 ? 0 : _subY;
            int width = (_columnEnd - column) >> subX;
            int height = (_rowEnd - row) >> subY;
            Span<bool> decoded = _decoded.AsSpan(plane * DecodedStride * DecodedStride, DecodedStride * DecodedStride);
            decoded.Clear();
            int columns = Math.Min(width, (units >> subX) + 1) + 1;
            decoded[..columns].Fill(true);
            int rows = Math.Min(height, units >> subY);
            for (int y = 1; y <= rows; y++)
            {
                decoded[y * DecodedStride] = true;
            }
        }
    }

    private bool IsInside(int row, int column)
    {
        return column >= _columnStart && column < _columnEnd && row >= _rowStart && row < _rowEnd;
    }

    private void DecodePartition(int row, int column, int size)
    {
        if (row >= _miRows || column >= _miColumns)
        {
            return;
        }

        int log2 = Av1Sizes.BlockWidthLog2[size];
        int half = (1 << log2) >> 1;
        int quarter = half >> 1;
        bool hasRows = row + half < _miRows;
        bool hasColumns = column + half < _miColumns;
        int partition = ReadPartition(row, column, log2, hasRows, hasColumns);
        int split = Av1Sizes.FindBlock(log2 - 1 < 0 ? 0 : log2 - 1, log2 - 1 < 0 ? 0 : log2 - 1);
        int wide = log2 == 0 ? size : Av1Sizes.FindBlock(log2, log2 - 1);
        int tall = log2 == 0 ? size : Av1Sizes.FindBlock(log2 - 1, log2);
        switch (partition)
        {
            case 0:
                DecodeBlock(row, column, size);
                break;
            case 1:
                DecodeBlock(row, column, wide);
                if (hasRows)
                {
                    DecodeBlock(row + half, column, wide);
                }

                break;
            case 2:
                DecodeBlock(row, column, tall);
                if (hasColumns)
                {
                    DecodeBlock(row, column + half, tall);
                }

                break;
            case 3 when split == Av1Sizes.Block4x4:
                DecodeBlock(row, column, split);
                DecodeBlock(row, column + half, split);
                DecodeBlock(row + half, column, split);
                DecodeBlock(row + half, column + half, split);
                break;
            case 3:
                DecodePartition(row, column, split);
                DecodePartition(row, column + half, split);
                DecodePartition(row + half, column, split);
                DecodePartition(row + half, column + half, split);
                break;
            case 4:
                DecodeBlock(row, column, split);
                DecodeBlock(row, column + half, split);
                DecodeBlock(row + half, column, wide);
                break;
            case 5:
                DecodeBlock(row, column, wide);
                DecodeBlock(row + half, column, split);
                DecodeBlock(row + half, column + half, split);
                break;
            case 6:
                DecodeBlock(row, column, split);
                DecodeBlock(row + half, column, split);
                DecodeBlock(row, column + half, tall);
                break;
            case 7:
                DecodeBlock(row, column, tall);
                DecodeBlock(row, column + half, split);
                DecodeBlock(row + half, column + half, split);
                break;
            case 8:
                wide = Av1Sizes.FindBlock(log2, log2 - 2);
                for (int i = 0; i < 4 && row + (i * quarter) < _miRows; i++)
                {
                    DecodeBlock(row + (i * quarter), column, wide);
                }

                break;
            default:
                tall = Av1Sizes.FindBlock(log2 - 2, log2);
                for (int i = 0; i < 4 && column + (i * quarter) < _miColumns; i++)
                {
                    DecodeBlock(row, column + (i * quarter), tall);
                }

                break;
        }
    }

    private int ReadPartition(int row, int column, int log2, bool hasRows, bool hasColumns)
    {
        if (log2 == 0)
        {
            return 0;
        }

        if (!hasRows && !hasColumns)
        {
            return 3;
        }

        bool above = IsInside(row - 1, column) && _aboveWidthLog2[column] < log2;
        bool left = IsInside(row, column - 1) && _leftHeightLog2[row & 31] < log2;
        int context = (left ? 2 : 0) + (above ? 1 : 0);
        (int offset, int length) = log2 switch
        {
            1 => (Av1DefaultCdfs.PartitionW8, Av1DefaultCdfs.PartitionW8Length),
            2 => (Av1DefaultCdfs.PartitionW16, Av1DefaultCdfs.PartitionW16Length),
            3 => (Av1DefaultCdfs.PartitionW32, Av1DefaultCdfs.PartitionW32Length),
            4 => (Av1DefaultCdfs.PartitionW64, Av1DefaultCdfs.PartitionW64Length),
            _ => (Av1DefaultCdfs.PartitionW128, Av1DefaultCdfs.PartitionW128Length),
        };
        offset += context * length;
        if (hasRows && hasColumns)
        {
            return _symbols.ReadSymbol(_cdfs, offset, length - 1);
        }

        // The partitions that split the direction that crosses the edge: the sum of their probabilities is that of a split.
        ReadOnlySpan<byte> splitting = hasColumns ? [2, 3, 4, 6, 7, 9] : [1, 3, 4, 5, 6, 8];
        int probability = 0;
        foreach (byte partition in splitting)
        {
            if (partition < length - 1)
            {
                probability += _cdfs[offset + partition - 1] - _cdfs[offset + partition];
            }
        }

        return _symbols.ReadFixed(probability) ? 3 : hasColumns ? 1 : 2;
    }

    private void DecodeBlock(int row, int column, int size)
    {
        _row = row;
        _column = column;
        _size = size;
        int widthLog2 = Av1Sizes.BlockWidthLog2[size];
        int heightLog2 = Av1Sizes.BlockHeightLog2[size];
        _width4 = 1 << widthLog2;
        _height4 = 1 << heightLog2;
        _hasChroma = _planeCount > 1
            && !(_height4 == 1 && _subY != 0 && (row & 1) == 0)
            && !(_width4 == 1 && _subX != 0 && (column & 1) == 0);
        _uvBlockSize = size;
        if (_planeCount > 1)
        {
            // 4:2:2 has no blocks of chroma that are more than twice as high as wide.
            _uvBlockSize = _subX > _subY && widthLog2 < heightLog2
                ? Av1Sizes.Invalid
                : Av1Sizes.FindBlock(Math.Max(widthLog2 - _subX, 0), Math.Max(heightLog2 - _subY, 0));
            if (_uvBlockSize == Av1Sizes.Invalid)
            {
                throw new Av1TileException("An AV1 block has a size that its chroma planes do not allow.");
            }
        }

        _availableAbove = IsInside(row - 1, column);
        _availableLeft = IsInside(row, column - 1);
        _availableAboveChroma = _hasChroma && (_subY != 0 && _height4 == 1 ? IsInside(row - 2, column) : _availableAbove);
        _availableLeftChroma = _hasChroma && (_subX != 0 && _width4 == 1 ? IsInside(row, column - 2) : _availableLeft);
        ReadModeInfo();
        ReadPaletteTokens();
        ReadBlockTransformSize();
        if (_skip)
        {
            ResetLevels();
        }

        if (_copied)
        {
            PredictCopy();
        }

        DecodeResidual();
        StoreBlock();
    }

    // reset_block_context. A chroma block of a single unit counts from the unit that holds it.
    private void ResetLevels()
    {
        int planes = _hasChroma ? _planeCount : 1;
        for (int plane = 0; plane < planes; plane++)
        {
            int subX = plane == 0 ? 0 : _subX;
            int subY = plane == 0 ? 0 : _subY;
            int x = _column >> subX;
            int y = (_row & 31) >> subY;
            int width = Math.Max(_width4 >> subX, 1);
            int height = Math.Max(_height4 >> subY, 1);
            _aboveLevel[plane].AsSpan(x, width).Clear();
            _aboveDc[plane].AsSpan(x, width).Clear();
            _leftLevel[plane].AsSpan(y, height).Clear();
            _leftDc[plane].AsSpan(y, height).Clear();
        }
    }

    private void StoreBlock()
    {
        int row = _row & 31;
        _aboveWidthLog2.AsSpan(_column, _width4).Fill(Av1Sizes.BlockWidthLog2[_size]);
        _leftHeightLog2.AsSpan(row, _height4).Fill(Av1Sizes.BlockHeightLog2[_size]);
        _aboveMode.AsSpan(_column, _width4).Fill((byte)_mode);
        _leftMode.AsSpan(row, _height4).Fill((byte)_mode);
        if (_hasChroma)
        {
            _aboveUvMode.AsSpan(_column, _width4).Fill((byte)_uvMode);
            _leftUvMode.AsSpan(row, _height4).Fill((byte)_uvMode);
        }

        byte skip = _skip ? (byte)1 : (byte)0;
        _aboveSkip.AsSpan(_column, _width4).Fill(skip);
        _leftSkip.AsSpan(row, _height4).Fill(skip);
        _aboveCopyWidth.AsSpan(_column, _width4).Fill((byte)(_copied ? _width4 * 4 : 0));
        _leftCopyHeight.AsSpan(row, _height4).Fill((byte)(_copied ? _height4 * 4 : 0));
        if (_copied && _skip)
        {
            _aboveTxWidth.AsSpan(_column, _width4).Fill((byte)(_width4 * 4));
            _leftTxHeight.AsSpan(row, _height4).Fill((byte)(_height4 * 4));
        }

        StorePalette(row);
        int columns = Math.Min(_width4, _miColumns - _column);
        int rows = Math.Min(_height4, _miRows - _row);
        for (int y = 0; y < rows; y++)
        {
            int at = ((_row + y) * _miColumns) + _column;
            _frame.BlockSizes.AsSpan(at, columns).Fill((byte)_size);
            _frame.Skips.AsSpan(at, columns).Fill(_skip);
            if (_header.SegmentationEnabled)
            {
                _frame.SegmentIds.AsSpan(at, columns).Fill((byte)_segment);
            }

            if (_header.AllowIntraBlockCopy)
            {
                _frame.MotionVectors.AsSpan(at, columns).Fill(_copied ? _vector : 0);
            }
        }

        if (_frame.VariableFilterLevels)
        {
            StoreFilterLevels(rows, columns);
        }
    }

    // Section 7.14.4 for intra blocks: the levels of a block follow from its segment and its deltas.
    private void StoreFilterLevels(int rows, int columns)
    {
        Span<byte> levels = stackalloc byte[4];
        for (int i = 0; i < 4; i++)
        {
            int level = _header.LoopFilterLevel[i];
            if (_header.DeltaLfPresent)
            {
                level = Math.Clamp(level + _deltaLf[_header.DeltaLfMulti ? i : 0], 0, 63);
            }

            level = Math.Clamp(level + _header.GetLoopFilterDelta(_segment, i), 0, 63);
            level = Math.Clamp(level + (_header.LoopFilterIntraDelta << (level >> 5)), 0, 63);
            levels[i] = (byte)level;
        }

        for (int y = 0; y < rows; y++)
        {
            Span<byte> target = _frame.FilterLevels.AsSpan((((_row + y) * _miColumns) + _column) * 4, columns * 4);
            for (int x = 0; x < target.Length; x += 4)
            {
                levels.CopyTo(target[x..]);
            }
        }
    }
}
