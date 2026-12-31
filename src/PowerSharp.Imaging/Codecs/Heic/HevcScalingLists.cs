// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>The scaling factors of clause 7.4.5 for intra blocks: for each size and component a matrix in rows.</summary>
internal sealed class HevcScalingLists
{
    private const int Sizes = 4;
    private const int Lists = 6;
    private const int ListLength = 64;
    private const int Components = 3;

    private readonly byte[] _lists = new byte[Sizes * Lists * ListLength];
    private readonly byte[] _direct = new byte[Sizes * Lists];
    private readonly byte[]?[] _factors = new byte[Sizes * Components][];

    private HevcScalingLists()
    {
        for (int size = 0; size < Sizes; size++)
        {
            for (int list = 0; list < Lists; list++)
            {
                SetDefault(size, list);
            }
        }
    }

    /// <summary>Makes the lists that count when the parameter sets bring none (tables 7-5 and 7-6).</summary>
    internal static HevcScalingLists CreateDefault()
    {
        var lists = new HevcScalingLists();
        lists.Expand();
        return lists;
    }

    /// <summary>Reads scaling_list_data( ) of clause 7.3.4.</summary>
    /// <param name="reader">The reader at the first field.</param>
    /// <returns>The lists, or <see langword="null"/> when a list names a source that does not exist.</returns>
    internal static HevcScalingLists? Read(ref HevcBitReader reader)
    {
        var lists = new HevcScalingLists();
        for (int size = 0; size < Sizes; size++)
        {
            int step = size == 3 ? 3 : 1;
            for (int list = 0; list < Lists; list += step)
            {
                if (!lists.ReadList(ref reader, size, list, step))
                {
                    return null;
                }
            }
        }

        // The equations 7-50 and 7-51: chroma blocks of 32x32 samples take the lists of 16x16.
        foreach (int list in (ReadOnlySpan<int>)[1, 2, 4, 5])
        {
            lists.List(2, list).CopyTo(lists.List(3, list));
            lists._direct[(3 * Lists) + list] = lists._direct[(2 * Lists) + list];
        }

        lists.Expand();
        return lists;
    }

    /// <summary>Gets the factors for a transform block of an intra coding unit.</summary>
    /// <param name="log2Size">The binary logarithm of the block's size, 2 to 5.</param>
    /// <param name="component">The component: 0, 1 or 2.</param>
    internal ReadOnlySpan<byte> GetFactors(int log2Size, int component)
    {
        return _factors[((log2Size - 2) * Components) + component];
    }

    private Span<byte> List(int size, int list)
    {
        return _lists.AsSpan(((size * Lists) + list) * ListLength, ListLength);
    }

    private void SetDefault(int size, int list)
    {
        if (size == 0)
        {
            List(size, list).Fill(16);
        }
        else
        {
            (list < 3 ? HevcTables.DefaultScalingIntra : HevcTables.DefaultScalingInter).CopyTo(List(size, list));
        }

        _direct[(size * Lists) + list] = 16;
    }

    private bool ReadList(ref HevcBitReader reader, int size, int list, int step)
    {
        if (!reader.ReadFlag())
        {
            long source = list - ((long)reader.ReadUnsigned() * step);
            if (source < 0)
            {
                return false;
            }

            if (source == list)
            {
                SetDefault(size, list);
            }
            else
            {
                List(size, (int)source).CopyTo(List(size, list));
                _direct[(size * Lists) + list] = _direct[(size * Lists) + (int)source];
            }

            return true;
        }

        int next = 8;
        if (size > 1)
        {
            next = (reader.ReadSigned() + 8) & 255;
            _direct[(size * Lists) + list] = (byte)next;
        }

        Span<byte> values = List(size, list)[..Math.Min(ListLength, 16 << (size * 2))];
        for (int i = 0; i < values.Length; i++)
        {
            next = (next + reader.ReadSigned()) & 255;
            values[i] = (byte)next;
        }

        return true;
    }

    private void Expand()
    {
        for (int size = 0; size < Sizes; size++)
        {
            int width = 4 << size;
            int listWidth = Math.Min(width, 8);
            int repeat = width / listWidth;
            ReadOnlySpan<byte> scan = HevcScan.GetOrder(size == 0 ? 2 : 3, HevcScan.Diagonal);
            for (int component = 0; component < Components; component++)
            {
                byte[] factors = new byte[width * width];
                ReadOnlySpan<byte> list = List(size, component);
                for (int i = 0; i < scan.Length; i++)
                {
                    int x = scan[i] & 15;
                    int y = scan[i] >> 4;
                    for (int row = 0; row < repeat; row++)
                    {
                        factors.AsSpan((((y * repeat) + row) * width) + (x * repeat), repeat).Fill(list[i]);
                    }
                }

                if (size > 1)
                {
                    factors[0] = _direct[(size * Lists) + component];
                }

                _factors[(size * Components) + component] = factors;
            }
        }
    }
}
