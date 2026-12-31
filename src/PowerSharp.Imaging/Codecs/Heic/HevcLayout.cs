// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>The coding tree blocks of a picture and the tiles that they belong to (clause 6.5.1).</summary>
internal sealed class HevcLayout
{
    private HevcLayout(int columns, int rows)
    {
        Columns = columns;
        Rows = rows;
        ToTileScan = new int[columns * rows];
        FromTileScan = new int[columns * rows];
        Tile = new int[columns * rows];
    }

    /// <summary>Gets PicWidthInCtbsY.</summary>
    internal int Columns { get; }

    /// <summary>Gets PicHeightInCtbsY.</summary>
    internal int Rows { get; }

    internal int Count => ToTileScan.Length;

    /// <summary>Gets CtbAddrRsToTs: the turn of each block in decoding order.</summary>
    internal int[] ToTileScan { get; }

    /// <summary>Gets CtbAddrTsToRs: the block for each turn.</summary>
    internal int[] FromTileScan { get; }

    /// <summary>Gets the tile of each block, by the place of the block in the picture.</summary>
    internal int[] Tile { get; }

    /// <summary>Makes the layout of a picture.</summary>
    /// <returns>The layout, or <see langword="null"/> when the tiles do not fit in the picture.</returns>
    internal static HevcLayout? Create(HevcSequenceParameters sequence, HevcPictureParameters picture)
    {
        int size = 1 << sequence.Log2CodingTree;
        var layout = new HevcLayout((sequence.Width + size - 1) >> sequence.Log2CodingTree, (sequence.Height + size - 1) >> sequence.Log2CodingTree);
        int[]? columns = MakeBounds(layout.Columns, picture.TileColumns, picture.UniformTiles, picture.ColumnWidths);
        int[]? rows = MakeBounds(layout.Rows, picture.TileRows, picture.UniformTiles, picture.RowHeights);
        if (columns is null || rows is null)
        {
            return null;
        }

        int turn = 0;
        for (int tileRow = 0; tileRow < picture.TileRows; tileRow++)
        {
            for (int tileColumn = 0; tileColumn < picture.TileColumns; tileColumn++)
            {
                for (int y = rows[tileRow]; y < rows[tileRow + 1]; y++)
                {
                    for (int x = columns[tileColumn]; x < columns[tileColumn + 1]; x++)
                    {
                        int address = (y * layout.Columns) + x;
                        layout.ToTileScan[address] = turn;
                        layout.FromTileScan[turn++] = address;
                        layout.Tile[address] = (tileRow * picture.TileColumns) + tileColumn;
                    }
                }
            }
        }

        return layout;
    }

    private static int[]? MakeBounds(int length, int count, bool uniform, ReadOnlySpan<int> sizes)
    {
        int[] bounds = new int[count + 1];
        for (int i = 1; i <= count; i++)
        {
            bounds[i] = uniform ? (int)((long)i * length / count)
                : i == count ? length
                : bounds[i - 1] + sizes[i - 1];
            if (bounds[i] <= bounds[i - 1])
            {
                return null;
            }
        }

        return bounds;
    }
}
