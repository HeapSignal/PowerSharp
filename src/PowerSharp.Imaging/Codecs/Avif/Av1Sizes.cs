// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>The block and transform sizes of AV1 and what follows from them (specification, sections 3, 6.10.4 and 9.3).</summary>
internal static class Av1Sizes
{
    internal const int Block4x4 = 0;
    internal const int Block8x8 = 3;
    internal const int Block64x64 = 12;
    internal const int Block128x128 = 15;
    internal const int Invalid = 255;

    internal const int Tx4x4 = 0;
    internal const int Tx8x8 = 1;
    internal const int Tx16x16 = 2;
    internal const int Tx32x32 = 3;
    internal const int Tx64x64 = 4;

    /// <summary>Gets the base 2 logarithm of the width of a block in units of 4 samples.</summary>
    internal static ReadOnlySpan<byte> BlockWidthLog2 => [0, 0, 1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4, 5, 5, 0, 2, 1, 3, 2, 4];

    /// <summary>Gets the base 2 logarithm of the height of a block in units of 4 samples.</summary>
    internal static ReadOnlySpan<byte> BlockHeightLog2 => [0, 1, 0, 1, 2, 1, 2, 3, 2, 3, 4, 3, 4, 5, 4, 5, 2, 0, 3, 1, 4, 2];

    /// <summary>Gets the base 2 logarithm of the width of a transform in samples.</summary>
    internal static ReadOnlySpan<byte> TxWidthLog2 => [2, 3, 4, 5, 6, 2, 3, 3, 4, 4, 5, 5, 6, 2, 4, 3, 5, 4, 6];

    /// <summary>Gets the base 2 logarithm of the height of a transform in samples.</summary>
    internal static ReadOnlySpan<byte> TxHeightLog2 => [2, 3, 4, 5, 6, 3, 2, 4, 3, 5, 4, 6, 5, 4, 2, 5, 3, 6, 4];

    /// <summary>Gets the transform size one step down.</summary>
    internal static ReadOnlySpan<byte> SplitTx => [0, 0, 1, 2, 3, 0, 0, 1, 1, 2, 2, 3, 3, 5, 6, 7, 8, 9, 10];

    /// <summary>Gets how often the largest transform of a block can be split.</summary>
    internal static ReadOnlySpan<byte> MaxTxDepth => [0, 1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4, 4, 4, 4, 2, 2, 3, 3, 4, 4];

    private static ReadOnlySpan<byte> BlocksByLog2 =>
    [
        0, 1, 16, Invalid, Invalid, Invalid,
        2, 3, 4, 18, Invalid, Invalid,
        17, 5, 6, 7, 20, Invalid,
        Invalid, 19, 8, 9, 10, Invalid,
        Invalid, Invalid, 21, 11, 12, 13,
        Invalid, Invalid, Invalid, Invalid, 14, 15,
    ];

    private static ReadOnlySpan<byte> TransformsByLog2 =>
    [
        0, 5, 13, Invalid, Invalid,
        6, 1, 7, 15, Invalid,
        14, 8, 2, 9, 17,
        Invalid, 16, 10, 3, 11,
        Invalid, Invalid, 18, 12, 4,
    ];

    /// <summary>Finds the block of a size, or <see cref="Invalid"/>.</summary>
    /// <param name="widthLog2">The base 2 logarithm of the width in units of 4 samples.</param>
    /// <param name="heightLog2">The base 2 logarithm of the height in units of 4 samples.</param>
    internal static int FindBlock(int widthLog2, int heightLog2)
    {
        return BlocksByLog2[(widthLog2 * 6) + heightLog2];
    }

    /// <summary>Finds the transform of a size.</summary>
    /// <param name="widthLog2">The base 2 logarithm of the width in samples.</param>
    /// <param name="heightLog2">The base 2 logarithm of the height in samples.</param>
    internal static int FindTransform(int widthLog2, int heightLog2)
    {
        return TransformsByLog2[((widthLog2 - 2) * 5) + heightLog2 - 2];
    }

    /// <summary>Max_Tx_Size_Rect: the largest transform of a block.</summary>
    internal static int LargestTransform(int block)
    {
        return FindTransform(Math.Min(BlockWidthLog2[block] + 2, 6), Math.Min(BlockHeightLog2[block] + 2, 6));
    }

    /// <summary>Tx_Size_Sqr: the square transform that fits into this one.</summary>
    internal static int SquareTransform(int transform)
    {
        return Math.Min(TxWidthLog2[transform], TxHeightLog2[transform]) - 2;
    }

    /// <summary>Tx_Size_Sqr_Up: the square transform that holds this one.</summary>
    internal static int SquareTransformUp(int transform)
    {
        return Math.Max(TxWidthLog2[transform], TxHeightLog2[transform]) - 2;
    }
}
