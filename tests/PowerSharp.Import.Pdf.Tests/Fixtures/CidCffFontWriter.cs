// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>Writes a CID-keyed CFF font (Adobe Technical Note #5176, chapter 18) with one font dictionary. Each glyph is a square whose side is 100 units for each place in the font.</summary>
/// <param name="cids">The CIDs of the glyphs after the first, which is that of CID 0.</param>
internal sealed class CidCffFontWriter(params int[] cids)
{
    private const int TopOffsets = 4;

    public byte[] Write()
    {
        byte[] header = [1, 0, 4, 4];
        byte[] names = Index("TestCid"u8.ToArray());
        byte[] strings = Index("Adobe"u8.ToArray(), "Identity"u8.ToArray());
        byte[] subroutines = [0, 0];
        byte[] charStrings = Index([.. Enumerable.Range(0, cids.Length + 1).Select(Square)]);

        // The size of the top dictionary does not depend on the offsets in it, because all of them take five bytes.
        int start = header.Length + names.Length + Index(Top(new int[TopOffsets])).Length + strings.Length + subroutines.Length;
        byte[] charset = [0, .. cids.SelectMany(static cid => Short(cid))];
        byte[] select = [0, .. new byte[cids.Length + 1]];
        byte[] privateDictionary = [.. Number(500), 20];
        int charsetStart = start;
        int selectStart = charsetStart + charset.Length;
        int charStringsStart = selectStart + select.Length;
        int privateStart = charStringsStart + charStrings.Length;
        int arrayStart = privateStart + privateDictionary.Length;
        byte[] array = Index([.. Number(privateDictionary.Length), .. Number(privateStart), 18]);
        return
        [
            .. header, .. names, .. Index(Top([charsetStart, selectStart, charStringsStart, arrayStart])), .. strings, .. subroutines, .. charset, .. select, .. charStrings, .. privateDictionary, .. array,
        ];
    }

    // ROS, the box of the font, charset, FDSelect, CharStrings and FDArray.
    private static byte[] Top(int[] offsets)
    {
        return
        [
            .. Number(391), .. Number(392), .. Number(0), 12, 30, .. Number(0), .. Number(0), .. Number(1000), .. Number(1000), 5, .. Number(offsets[0]), 15, .. Number(offsets[1]), 12, 37,
            .. Number(offsets[2]), 17, .. Number(offsets[3]), 12, 36,
        ];
    }

    private static byte[] Square(int glyph)
    {
        int side = glyph * 100;
        return glyph == 0 ? [14] : [.. Word(0), .. Word(0), 21, .. Word(side), .. Word(side), .. Word(-side), 6, 14];
    }

    // A number of a charstring in three bytes.
    private static byte[] Word(int value)
    {
        return [28, .. Short(value)];
    }

    private static byte[] Number(int value)
    {
        byte[] bytes = new byte[5];
        bytes[0] = 29;
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(1), value);
        return bytes;
    }

    private static byte[] Short(int value)
    {
        return [(byte)(value >> 8), (byte)value];
    }

    private static byte[] Index(params byte[][] items)
    {
        List<byte> bytes = [.. Short(items.Length), 2];
        int position = 1;
        foreach (byte[] item in items.Prepend([]))
        {
            position += item.Length;
            bytes.AddRange(Short(position));
        }

        return [.. bytes, .. items.SelectMany(static item => item)];
    }
}
