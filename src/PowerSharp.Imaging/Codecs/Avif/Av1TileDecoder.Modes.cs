// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <content>The mode info of a block (AV1 specification, sections 5.11.7 to 5.11.17 and 5.11.42 to 5.11.45).</content>
internal sealed partial class Av1TileDecoder
{
    private static ReadOnlySpan<byte> IntraModeContext => [0, 1, 2, 3, 4, 4, 4, 4, 3, 0, 1, 2, 0];

    private static bool IsDirectional(int mode)
    {
        return mode is >= Av1IntraPredictor.VerticalMode and <= Av1IntraPredictor.LastDirectionalMode;
    }

    // intra_frame_mode_info
    private void ReadModeInfo()
    {
        _skip = false;
        _segment = 0;
        if (_header.SegmentIdPreSkip)
        {
            ReadSegment();
        }

        if (_header.SegmentIdPreSkip && _header.SkipsSegment(_segment))
        {
            _skip = true;
        }
        else
        {
            int context = _aboveSkip[_column] * (_availableAbove ? 1 : 0);
            context += _leftSkip[_row & 31] * (_availableLeft ? 1 : 0);
            _skip = _symbols.ReadFlag(_cdfs, Av1DefaultCdfs.Skip + (context * Av1DefaultCdfs.SkipLength));
        }

        if (!_header.SegmentIdPreSkip)
        {
            ReadSegment();
        }

        _lossless = _header.Lossless[_segment];
        ReadCdefIndex();
        ReadDeltas();
        _readDeltas = false;
        _paletteSize = 0;
        _uvPaletteSize = 0;
        _filterMode = -1;
        _angleDelta = 0;
        _uvAngleDelta = 0;
        _copied = _header.AllowIntraBlockCopy && _symbols.ReadFlag(_cdfs, Av1DefaultCdfs.Intrabc);
        if (_copied)
        {
            _mode = Av1IntraPredictor.DcMode;
            _uvMode = Av1IntraPredictor.DcMode;
            ReadBlockVector();
            return;
        }

        int above = IntraModeContext[_availableAbove ? _aboveMode[_column] : Av1IntraPredictor.DcMode];
        int left = IntraModeContext[_availableLeft ? _leftMode[_row & 31] : Av1IntraPredictor.DcMode];
        _mode = _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.IntraFrameYMode + (((above * 5) + left) * Av1DefaultCdfs.IntraFrameYModeLength), 13);
        _angleDelta = ReadAngleDelta(_mode);
        if (_hasChroma)
        {
            ReadChromaMode();
        }

        bool upTo64 = _width4 <= 16 && _height4 <= 16;
        if (_size >= Av1Sizes.Block8x8 && upTo64 && _header.AllowScreenContentTools)
        {
            ReadPaletteModes();
        }

        if (_sequence.EnableFilterIntra && _mode == Av1IntraPredictor.DcMode && _paletteSize == 0 && Math.Max(_width4, _height4) <= 8
            && _symbols.ReadFlag(_cdfs, Av1DefaultCdfs.FilterIntra + (_size * Av1DefaultCdfs.FilterIntraLength)))
        {
            _filterMode = _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.FilterIntraMode, 5);
        }
    }

    private int ReadAngleDelta(int mode)
    {
        return _size >= Av1Sizes.Block8x8 && IsDirectional(mode)
            ? _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.AngleDelta + ((mode - Av1IntraPredictor.VerticalMode) * Av1DefaultCdfs.AngleDeltaLength), 7) - 3
            : 0;
    }

    private void ReadChromaMode()
    {
        bool chromaFromLuma = _lossless ? _uvBlockSize == Av1Sizes.Block4x4 : Math.Max(_width4, _height4) <= 8;
        _uvMode = chromaFromLuma
            ? _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.UvModeCflAllowed + (_mode * Av1DefaultCdfs.UvModeCflAllowedLength), 14)
            : _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.UvModeCflNotAllowed + (_mode * Av1DefaultCdfs.UvModeCflNotAllowedLength), 13);
        if (_uvMode == Av1IntraPredictor.ChromaFromLumaMode)
        {
            // Signs: 0 zero, 1 negative, 2 positive.
            int signs = _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.CflSign, 8) + 1;
            int signU = signs / 3;
            int signV = signs % 3;
            _cflAlphaU = ReadAlpha(signU, signV);
            _cflAlphaV = ReadAlpha(signV, signU);
        }

        _uvAngleDelta = ReadAngleDelta(_uvMode);
    }

    private int ReadAlpha(int sign, int otherSign)
    {
        if (sign == 0)
        {
            return 0;
        }

        int context = ((sign - 1) * 3) + otherSign;
        int alpha = 1 + _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.CflAlpha + (context * Av1DefaultCdfs.CflAlphaLength), 16);
        return sign == 1 ? -alpha : alpha;
    }

    // read_segment_id
    private void ReadSegment()
    {
        if (!_header.SegmentationEnabled)
        {
            return;
        }

        byte[] segments = _frame.SegmentIds;
        int at = (_row * _miColumns) + _column;
        int corner = _availableAbove && _availableLeft ? segments[at - _miColumns - 1] : -1;
        int above = _availableAbove ? segments[at - _miColumns] : -1;
        int left = _availableLeft ? segments[at - 1] : -1;
        int predicted = above < 0 ? Math.Max(left, 0) : left < 0 || corner == above ? above : left;
        if (_skip)
        {
            _segment = predicted;
            return;
        }

        int context = corner < 0 ? 0
            : corner == above && corner == left ? 2
            : corner == above || corner == left || above == left ? 1 : 0;
        int coded = _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.SegmentId + (context * Av1DefaultCdfs.SegmentIdLength), 8);
        int count = _header.LastActiveSegment + 1;
        int segment = Deinterleave(coded, predicted, count);
        if (segment < 0 || segment >= count)
        {
            throw new Av1TileException("An AV1 block names a segment that the frame does not have.");
        }

        _segment = segment;
    }

    // neg_deinterleave
    private static int Deinterleave(int coded, int reference, int count)
    {
        if (reference == 0)
        {
            return coded;
        }

        if (reference >= count - 1)
        {
            return count - coded - 1;
        }

        bool low = 2 * reference < count;
        if (coded <= 2 * (low ? reference : count - reference - 1))
        {
            return (coded & 1) != 0 ? reference + ((coded + 1) >> 1) : reference - (coded >> 1);
        }

        return low ? coded : count - (coded + 1);
    }

    private void ReadCdefIndex()
    {
        if (_skip || !_header.CdefEnabled)
        {
            return;
        }

        int row = _row >> 4;
        int column = _column >> 4;
        sbyte[] indices = _frame.CdefIndex;
        int columns = _frame.CdefColumns;
        if (indices[(row * columns) + column] != -1)
        {
            return;
        }

        sbyte index = (sbyte)_symbols.ReadLiteral(_header.CdefBits);
        int rowEnd = Math.Min(row + Math.Max(_height4 >> 4, 1), indices.Length / columns);
        int columnEnd = Math.Min(column + Math.Max(_width4 >> 4, 1), columns);
        for (int y = row; y < rowEnd; y++)
        {
            indices.AsSpan((y * columns) + column, columnEnd - column).Fill(index);
        }
    }

    // read_delta_qindex and read_delta_lf
    private void ReadDeltas()
    {
        int superblock = _sequence.Use128x128Superblock ? Av1Sizes.Block128x128 : Av1Sizes.Block64x64;
        if (!_readDeltas || (_size == superblock && _skip))
        {
            return;
        }

        int delta = ReadDelta(Av1DefaultCdfs.DeltaQ) << _header.DeltaQResolution;
        if (delta != 0)
        {
            _currentQIndex = Math.Clamp(_currentQIndex + delta, 1, 255);
        }

        if (!_header.DeltaLfPresent)
        {
            return;
        }

        int count = !_header.DeltaLfMulti ? 1 : _planeCount > 1 ? 4 : 2;
        for (int i = 0; i < count; i++)
        {
            // The first list is for a common delta, the others are for one of each level.
            int offset = Av1DefaultCdfs.DeltaLf + ((_header.DeltaLfMulti ? i + 1 : 0) * Av1DefaultCdfs.DeltaLfLength);
            delta = ReadDelta(offset) << _header.DeltaLfResolution;
            _deltaLf[i] = Math.Clamp(_deltaLf[i] + delta, -63, 63);
        }
    }

    private int ReadDelta(int offset)
    {
        int value = _symbols.ReadSymbol(_cdfs, offset, 4);
        if (value == 3)
        {
            int bits = _symbols.ReadLiteral(3) + 1;
            value = _symbols.ReadLiteral(bits) + (1 << bits) + 1;
        }

        return value != 0 && _symbols.ReadLiteral(1) != 0 ? -value : value;
    }

    // read_block_tx_size
    private void ReadBlockTransformSize()
    {
        int largest = Av1Sizes.LargestTransform(_size);
        if (_header.TxModeSelect && _size > Av1Sizes.Block4x4 && _copied && !_skip && !_lossless)
        {
            int width = 1 << (Av1Sizes.TxWidthLog2[largest] - 2);
            int height = 1 << (Av1Sizes.TxHeightLog2[largest] - 2);
            for (int row = _row; row < _row + _height4; row += height)
            {
                for (int column = _column; column < _column + _width4; column += width)
                {
                    ReadTransformTree(row, column, largest, 0);
                }
            }

            return;
        }

        _transformSize = _lossless ? Av1Sizes.Tx4x4 : largest;
        if (!_lossless && _size > Av1Sizes.Block4x4 && (!_skip || !_copied) && _header.TxModeSelect)
        {
            int depth = ReadTransformDepth(largest);
            for (int i = 0; i < depth; i++)
            {
                _transformSize = Av1Sizes.SplitTx[_transformSize];
            }
        }

        _aboveTxWidth.AsSpan(_column, _width4).Fill((byte)(1 << Av1Sizes.TxWidthLog2[_transformSize]));
        _leftTxHeight.AsSpan(_row & 31, _height4).Fill((byte)(1 << Av1Sizes.TxHeightLog2[_transformSize]));
        if (_copied)
        {
            for (int y = 0; y < _height4; y++)
            {
                _copyTransforms.AsSpan(y * 32, _width4).Fill((byte)_transformSize);
            }
        }
    }

    private int ReadTransformDepth(int largest)
    {
        int above = !_availableAbove ? 0 : _aboveCopyWidth[_column] != 0 ? _aboveCopyWidth[_column] : _aboveTxWidth[_column];
        int left = !_availableLeft ? 0 : _leftCopyHeight[_row & 31] != 0 ? _leftCopyHeight[_row & 31] : _leftTxHeight[_row & 31];
        int context = (above >= 1 << Av1Sizes.TxWidthLog2[largest] ? 1 : 0) + (left >= 1 << Av1Sizes.TxHeightLog2[largest] ? 1 : 0);
        return Av1Sizes.MaxTxDepth[_size] switch
        {
            4 => _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.Tx64x64 + (context * Av1DefaultCdfs.Tx64x64Length), 3),
            3 => _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.Tx32x32 + (context * Av1DefaultCdfs.Tx32x32Length), 3),
            2 => _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.Tx16x16 + (context * Av1DefaultCdfs.Tx16x16Length), 3),
            _ => _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.Tx8x8 + (context * Av1DefaultCdfs.Tx8x8Length), 2),
        };
    }

    // read_var_tx_size. The arrays of the neighbors follow each transform, so that they also serve the transforms within the block.
    private void ReadTransformTree(int row, int column, int transform, int depth)
    {
        if (row >= _miRows || column >= _miColumns)
        {
            return;
        }

        int widthLog2 = Av1Sizes.TxWidthLog2[transform];
        int heightLog2 = Av1Sizes.TxHeightLog2[transform];
        int width = 1 << (widthLog2 - 2);
        int height = 1 << (heightLog2 - 2);
        bool split = false;
        if (transform != Av1Sizes.Tx4x4 && depth < 2)
        {
            int above = row == _row && !_availableAbove ? 64 : _aboveTxWidth[column];
            int left = column == _column && !_availableLeft ? 64 : _leftTxHeight[row & 31];
            int largest = Math.Min(Math.Max(Av1Sizes.BlockWidthLog2[_size], Av1Sizes.BlockHeightLog2[_size]), (byte)4);
            int context = (Av1Sizes.SquareTransformUp(transform) != largest ? 3 : 0) + ((4 - largest) * 6)
                + (above < 1 << widthLog2 ? 1 : 0) + (left < 1 << heightLog2 ? 1 : 0);
            split = _symbols.ReadFlag(_cdfs, Av1DefaultCdfs.TxfmSplit + (context * Av1DefaultCdfs.TxfmSplitLength));
        }

        if (split)
        {
            int part = Av1Sizes.SplitTx[transform];
            int stepX = 1 << (Av1Sizes.TxWidthLog2[part] - 2);
            int stepY = 1 << (Av1Sizes.TxHeightLog2[part] - 2);
            for (int y = 0; y < height; y += stepY)
            {
                for (int x = 0; x < width; x += stepX)
                {
                    ReadTransformTree(row + y, column + x, part, depth + 1);
                }
            }

            return;
        }

        for (int y = 0; y < height; y++)
        {
            _copyTransforms.AsSpan(((row - _row + y) * 32) + column - _column, width).Fill((byte)transform);
        }

        _aboveTxWidth.AsSpan(column, width).Fill((byte)(1 << widthLog2));
        _leftTxHeight.AsSpan(row & 31, height).Fill((byte)(1 << heightLog2));
        _transformSize = transform;
    }
}
