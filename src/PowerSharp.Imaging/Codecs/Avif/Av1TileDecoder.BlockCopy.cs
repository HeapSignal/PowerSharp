// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <content>Intra block copy (AV1 specification, sections 5.11.26, 5.11.31, 7.10.2 and 7.11.3).</content>
internal sealed partial class Av1TileDecoder
{
    private const int MaxVectors = 8;

    private readonly int[] _vectors = new int[MaxVectors];
    private readonly int[] _weights = new int[MaxVectors];
    private int _vectorCount;
    private int _vector;

    private static int Pack(int row, int column)
    {
        return (row << 16) | (column & 0xFFFF);
    }

    // assign_mv
    private void ReadBlockVector()
    {
        FindVectors();
        int predicted = _vectors[0] != 0 ? _vectors[0] : _vectors[1];
        if (predicted == 0)
        {
            int size = _sequence.Use128x128Superblock ? 32 : 16;
            predicted = _row - size < _rowStart ? Pack(0, -((size * 4) + 256) * 8) : Pack(-(size * 4 * 8), 0);
        }

        int joint = _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.MvJoint, 4);
        int row = predicted >> 16;
        int column = (short)predicted;
        row += joint >= 2 ? ReadVectorComponent(0) : 0;
        column += (joint & 1) != 0 ? ReadVectorComponent(1) : 0;
        if (!IsValidVector(row, column))
        {
            throw new Av1TileException("An AV1 block is copied from a place that is not decoded.");
        }

        _vector = Pack(row, column);
    }

    // read_mv_component for whole samples
    private int ReadVectorComponent(int component)
    {
        bool negative = _symbols.ReadFlag(_cdfs, Av1DefaultCdfs.MvSign + (component * Av1DefaultCdfs.MvSignLength));
        int kind = _symbols.ReadSymbol(_cdfs, Av1DefaultCdfs.MvClass + (component * Av1DefaultCdfs.MvClassLength), 11);
        int size;
        if (kind == 0)
        {
            size = _symbols.ReadFlag(_cdfs, Av1DefaultCdfs.MvClass0Bit + (component * Av1DefaultCdfs.MvClass0BitLength)) ? 2 : 1;
        }
        else
        {
            size = 1 + (1 << kind);
            for (int i = 0; i < kind; i++)
            {
                int offset = Av1DefaultCdfs.MvBit + (((component * 10) + i) * Av1DefaultCdfs.MvBitLength);
                size += _symbols.ReadFlag(_cdfs, offset) ? 1 << i : 0;
            }
        }

        return negative ? -size * 8 : size * 8;
    }

    // is_mv_valid
    private bool IsValidVector(int row, int column)
    {
        if (Math.Abs(row) >= 1 << 14 || Math.Abs(column) >= 1 << 14 || ((row | column) & 7) != 0)
        {
            return false;
        }

        int top = (_row * 4) + (row >> 3);
        int left = (_column * 4) + (column >> 3);
        int bottom = top + (_height4 * 4);
        int right = left + (_width4 * 4);
        if (_hasChroma)
        {
            left -= _width4 == 1 && _subX != 0 ? 4 : 0;
            top -= _height4 == 1 && _subY != 0 ? 4 : 0;
        }

        if (top < _rowStart * 4 || left < _columnStart * 4 || bottom > _rowEnd * 4 || right > _columnEnd * 4)
        {
            return false;
        }

        // Blocks may be copied from all superblocks above and, in the same row, from those that are 256 samples behind.
        const int Delay = 4;
        int height = _sequence.Use128x128Superblock ? 128 : 64;
        int activeRow = _row * 4 / height;
        int activeColumn = (_column * 4) >> 6;
        int sourceRow = (bottom - 1) / height;
        int sourceColumn = (right - 1) >> 6;
        int perRow = ((_columnEnd - _columnStart - 1) >> 4) + 1;
        if ((sourceRow * perRow) + sourceColumn >= (activeRow * perRow) + activeColumn - Delay)
        {
            return false;
        }

        int gradient = 1 + Delay + (_sequence.Use128x128Superblock ? 1 : 0);
        return sourceRow <= activeRow && sourceColumn < activeColumn - Delay + (gradient * (activeRow - sourceRow));
    }

    // find_mv_stack, for blocks that refer to their own frame
    private void FindVectors()
    {
        _vectorCount = 0;
        _vectors.AsSpan().Clear();
        ScanRow(-1);
        ScanColumn(-1);
        if (Math.Max(_width4, _height4) <= 16)
        {
            ScanPoint(-1, _width4);
        }

        int nearest = _vectorCount;
        ScanPoint(-1, -1);
        ScanRow(-3);
        ScanColumn(-3);
        if (_height4 > 1)
        {
            ScanRow(-5);
        }

        if (_width4 > 1)
        {
            ScanColumn(-5);
        }

        SortVectors(0, nearest);
        SortVectors(nearest, _vectorCount);
        for (int i = 0; i < _vectorCount; i++)
        {
            // clamp_mv_row and clamp_mv_col, with MV_BORDER of 128
            int borderY = 128 + (_height4 * 32);
            int borderX = 128 + (_width4 * 32);
            int row = Math.Clamp(_vectors[i] >> 16, -(_row * 32) - borderY, ((_miRows - _height4 - _row) * 32) + borderY);
            int column = Math.Clamp((int)(short)_vectors[i], -(_column * 32) - borderX, ((_miColumns - _width4 - _column) * 32) + borderX);
            _vectors[i] = Pack(row, column);
        }
    }

    private void ScanRow(int delta)
    {
        int end = Math.Min(Math.Min(_width4, _miColumns - _column), 16);
        int offset = 0;
        int least = _width4 >= 16 ? 4 : 1;
        if (delta < -1)
        {
            delta += _row & 1;
            offset = 1 - (_column & 1);
            least = Math.Max(least, 2);
        }

        for (int i = 0; i < end;)
        {
            int row = _row + delta;
            int column = _column + offset + i;
            if (!IsInside(row, column))
            {
                break;
            }

            int size = _frame.BlockSizes[(row * _miColumns) + column];
            if (size == Av1Sizes.Invalid)
            {
                break;
            }

            int length = Math.Max(Math.Min(_width4, 1 << Av1Sizes.BlockWidthLog2[size]), least);
            AddVector(row, column, length * 2);
            i += length;
        }
    }

    private void ScanColumn(int delta)
    {
        int end = Math.Min(Math.Min(_height4, _miRows - _row), 16);
        int offset = 0;
        int least = _height4 >= 16 ? 4 : 1;
        if (delta < -1)
        {
            offset = 1 - (_row & 1);
            delta += _column & 1;
            least = Math.Max(least, 2);
        }

        for (int i = 0; i < end;)
        {
            int row = _row + offset + i;
            int column = _column + delta;
            if (!IsInside(row, column))
            {
                break;
            }

            int size = _frame.BlockSizes[(row * _miColumns) + column];
            if (size == Av1Sizes.Invalid)
            {
                break;
            }

            int length = Math.Max(Math.Min(_height4, 1 << Av1Sizes.BlockHeightLog2[size]), least);
            AddVector(row, column, length * 2);
            i += length;
        }
    }

    private void ScanPoint(int deltaRow, int deltaColumn)
    {
        int row = _row + deltaRow;
        int column = _column + deltaColumn;
        if (IsInside(row, column) && _frame.BlockSizes[(row * _miColumns) + column] != Av1Sizes.Invalid)
        {
            AddVector(row, column, 4);
        }
    }

    // add_ref_mv_candidate and the search of the stack; a valid vector is never 0.
    private void AddVector(int row, int column, int weight)
    {
        int vector = _frame.MotionVectors[(row * _miColumns) + column];
        if (vector == 0)
        {
            return;
        }

        int index = _vectors.AsSpan(0, _vectorCount).IndexOf(vector);
        if (index >= 0)
        {
            _weights[index] += weight;
        }
        else if (_vectorCount < MaxVectors)
        {
            _vectors[_vectorCount] = vector;
            _weights[_vectorCount++] = weight;
        }
    }

    private void SortVectors(int start, int end)
    {
        for (int i = start + 1; i < end; i++)
        {
            for (int j = i; j > start && _weights[j - 1] < _weights[j]; j--)
            {
                (_weights[j - 1], _weights[j]) = (_weights[j], _weights[j - 1]);
                (_vectors[j - 1], _vectors[j]) = (_vectors[j], _vectors[j - 1]);
            }
        }
    }

    // Vectors are whole luma samples, so chroma lies between two samples at most, where the bilinear filter takes their mean.
    private void PredictCopy()
    {
        int planes = _hasChroma ? _planeCount : 1;
        for (int plane = 0; plane < planes; plane++)
        {
            int subX = plane == 0 ? 0 : _subX;
            int subY = plane == 0 ? 0 : _subY;
            Av1Plane target = _frame.Planes[plane];
            int x = (_column >> subX) * 4;
            int y = (_row >> subY) * 4;
            int width = Math.Min(Math.Max(_width4 >> subX, 1) * 4, target.Stride - x);
            int height = Math.Min(Math.Max(_height4 >> subY, 1) * 4, (target.Samples.Length / target.Stride) - y);
            CopyBlock(target, x, y, width, height, _vector, subX, subY, _miColumns, _miRows);
        }
    }

    /// <summary>Copies a block of a plane from the place that is a vector away.</summary>
    internal static void CopyBlock(Av1Plane target, int x, int y, int width, int height, int vector, int subX, int subY, int miColumns, int miRows)
    {
        int moveY = vector >> 19;
        int moveX = (short)vector >> 3;
        int sourceY = y + (moveY >> subY);
        int sourceX = x + (moveX >> subX);
        bool halfY = (moveY & subY) != 0;
        bool halfX = (moveX & subX) != 0;

        // Sections 7.11.3.1 and 7.11.3.4: a copy may take the samples between the edge of the picture and the end of the last blocks.
        int lastX = ((miColumns * 4) >> subX) - 1;
        int lastY = ((miRows * 4) >> subY) - 1;
        for (int i = 0; i < height; i++)
        {
            Span<ushort> row = target.Samples.AsSpan(((y + i) * target.Stride) + x, width);
            ReadOnlySpan<ushort> first = target.Samples.AsSpan(Math.Clamp(sourceY + i, 0, lastY) * target.Stride, lastX + 1);
            ReadOnlySpan<ushort> second = target.Samples.AsSpan(Math.Clamp(sourceY + i + (halfY ? 1 : 0), 0, lastY) * target.Stride, lastX + 1);
            for (int j = 0; j < row.Length; j++)
            {
                int left = Math.Clamp(sourceX + j, 0, lastX);
                int right = Math.Clamp(sourceX + j + (halfX ? 1 : 0), 0, lastX);
                row[j] = (ushort)((first[left] + first[right] + second[left] + second[right] + 2) >> 2);
            }
        }
    }
}
