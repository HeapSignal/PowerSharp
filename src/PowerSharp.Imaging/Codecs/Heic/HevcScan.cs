// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>The orders in which the places of a block are coded (clause 6.5.3 to 6.5.5). A place is a byte: the row above, the column below.</summary>
internal static class HevcScan
{
    internal const int Diagonal = 0;
    internal const int Horizontal = 1;
    internal const int Vertical = 2;

    private static readonly byte[] s_single = [0];
    private static readonly byte[] s_diagonal2 = MakeDiagonal(2);
    private static readonly byte[] s_diagonal4 = MakeDiagonal(4);
    private static readonly byte[] s_diagonal8 = MakeDiagonal(8);
    private static readonly byte[] s_horizontal2 = MakeRows(2, swap: false);
    private static readonly byte[] s_horizontal4 = MakeRows(4, swap: false);
    private static readonly byte[] s_vertical2 = MakeRows(2, swap: true);
    private static readonly byte[] s_vertical4 = MakeRows(4, swap: true);

    /// <summary>Gets ScanOrder: the places of a square block in coding order.</summary>
    /// <param name="log2Size">The binary logarithm of the block's size: up to 3 for the diagonal order, up to 2 for the others.</param>
    /// <param name="order">scanIdx: <see cref="Diagonal"/>, <see cref="Horizontal"/> or <see cref="Vertical"/>.</param>
    internal static ReadOnlySpan<byte> GetOrder(int log2Size, int order)
    {
        return (log2Size, order) switch
        {
            (0, _) => s_single,
            (1, Diagonal) => s_diagonal2,
            (1, Horizontal) => s_horizontal2,
            (1, _) => s_vertical2,
            (2, Diagonal) => s_diagonal4,
            (2, Horizontal) => s_horizontal4,
            (2, _) => s_vertical4,
            _ => s_diagonal8,
        };
    }

    private static byte[] MakeDiagonal(int size)
    {
        byte[] order = new byte[size * size];
        int count = 0;
        for (int diagonal = 0; diagonal < (2 * size) - 1; diagonal++)
        {
            for (int x = Math.Max(0, diagonal - size + 1); x <= Math.Min(diagonal, size - 1); x++)
            {
                order[count++] = (byte)(((diagonal - x) << 4) | x);
            }
        }

        return order;
    }

    private static byte[] MakeRows(int size, bool swap)
    {
        byte[] order = new byte[size * size];
        for (int i = 0; i < order.Length; i++)
        {
            int along = i % size;
            int across = i / size;
            order[i] = (byte)(swap ? (along << 4) | across : (across << 4) | along);
        }

        return order;
    }
}
