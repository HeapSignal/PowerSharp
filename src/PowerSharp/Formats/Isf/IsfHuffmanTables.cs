// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formats.Isf;

/// <summary>
/// The default tables of the Huffman coding of the Ink Serialized Format, as far as they are known. The format description says that they are "hard coded" and does not print them, so they were found
/// from strokes with known points that Windows saved (D-200, T22.28.03; <c>eng/windows/office/New-InkSamples.ps1</c>), and from nothing else.
/// </summary>
/// <remarks>
/// <para>
/// A code word is a number of one bits that names the group, a zero bit, and the bits of the group: how far the size of the number is above the lowest size of the group, then the sign, 1 for a negative
/// number. Group 0 is the number 0 and has no bits. The groups follow each other without a gap, so the number of bits gives the lowest size of the next one.
/// </para>
/// <para>
/// 413 strokes have one solution in this form, and it gives every point of them. The last group of each table has 32 bits, so tables 2 to 7 have a code word for every difference of 32-bit numbers. No stroke has
/// used tables 0 and 1, not even very short ones and ones that hardly bend, which were made for that. What they mean is not guessed.
/// </para>
/// </remarks>
internal static class IsfHuffmanTables
{
    /// <summary>Gets the bits of each known group of a table, the sign included.</summary>
    /// <param name="index">The number of the table.</param>
    /// <returns>The bits from group 0 on; empty for a table that is not known.</returns>
    internal static ReadOnlySpan<byte> GetGroups(int index)
    {
        return index switch
        {
            2 => [0, 1, 1, 1, 2, 4, 8, 14, 22, 32],
            3 => [0, 2, 2, 3, 5, 8, 12, 16, 24, 32],
            4 => [0, 3, 4, 5, 8, 12, 16, 24, 32],
            5 => [0, 4, 6, 8, 12, 16, 24, 32],
            6 => [0, 6, 8, 12, 16, 24, 32],
            7 => [0, 7, 8, 12, 16, 24, 32],
            _ => [],
        };
    }
}
