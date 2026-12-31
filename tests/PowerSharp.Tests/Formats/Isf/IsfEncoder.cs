// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Tests.Formats.Isf;

/// <summary>Writes streams of the Ink Serialized Format 1.0 after its description, apart from the reader under test. The numbers of the tags are literals from its Appendix A.</summary>
internal static class IsfEncoder
{
    /// <summary>The known groups of the default Huffman tables: the lowest and the highest size, and the bits with the sign. The numbers were read from the strokes in <c>isf-samples.json</c>.</summary>
    internal static readonly IReadOnlyDictionary<int, (int Lowest, int Highest, int Bits)[]> HuffmanGroups = new Dictionary<int, (int, int, int)[]>
    {
        [2] = [(1, 1, 1), (2, 2, 1), (3, 3, 1), (4, 5, 2), (6, 13, 4), (14, 141, 8), (142, 8333, 14), (8334, 2_105_485, 22), (2_105_486, int.MaxValue, 32)],
        [3] = [(1, 2, 2), (3, 4, 2), (5, 8, 3), (9, 24, 5), (25, 152, 8), (153, 2200, 12), (2201, 34_968, 16), (34_969, 8_423_576, 24), (8_423_577, int.MaxValue, 32)],
        [4] = [(1, 4, 3), (5, 12, 4), (13, 28, 5), (29, 156, 8), (157, 2204, 12), (2205, 34_972, 16), (34_973, 8_423_580, 24), (8_423_581, int.MaxValue, 32)],
        [5] = [(1, 8, 4), (9, 40, 6), (41, 168, 8), (169, 2216, 12), (2217, 34_984, 16), (34_985, 8_423_592, 24), (8_423_593, int.MaxValue, 32)],
        [6] = [(1, 32, 6), (33, 160, 8), (161, 2208, 12), (2209, 34_976, 16), (34_977, 8_423_584, 24), (8_423_585, int.MaxValue, 32)],
        [7] = [(1, 64, 7), (65, 192, 8), (193, 2240, 12), (2241, 35_008, 16), (35_009, 8_423_616, 24), (8_423_617, int.MaxValue, 32)],
    };

    internal const byte InkSpaceRectangle = 0;
    internal const byte GuidTable = 1;
    internal const byte AttributesTable = 2;
    internal const byte AttributesBlock = 3;
    internal const byte DescriptorTable = 4;
    internal const byte DescriptorBlock = 5;
    internal const byte Buttons = 6;
    internal const byte NoX = 7;
    internal const byte AttributesIndex = 9;
    internal const byte Stroke = 10;
    internal const byte StrokePropertyList = 11;
    internal const byte DescriptorIndex = 13;
    internal const byte TransformTable = 15;
    internal const byte TransformIndex = 23;
    internal const byte MetricTable = 24;
    internal const byte MetricBlock = 25;
    internal const byte MetricIndex = 26;
    internal const byte NormalPressure = 56;
    internal const byte XTilt = 59;
    internal const byte Color = 68;
    internal const byte PenWidth = 69;
    internal const byte PenHeight = 70;
    internal const byte PenTip = 71;
    internal const byte WordAlternates = 74;
    internal const byte InkMetrics = 76;
    internal const byte Transparency = 80;
    internal const byte RasterOperation = 87;
    internal const byte Custom = 100;

    /// <summary>The version, the size and what follows it.</summary>
    internal static byte[] Stream(params byte[][] items)
    {
        byte[] body = [.. items.SelectMany(static item => item)];
        return [0, .. Number((ulong)body.Length), .. body];
    }

    /// <summary>A tag, the size of the data and the data.</summary>
    internal static byte[] Item(byte tag, params byte[][] data)
    {
        return [tag, .. Sized(data)];
    }

    internal static byte[] Sized(params byte[][] data)
    {
        byte[] body = [.. data.SelectMany(static part => part)];
        return [.. Number((ulong)body.Length), .. body];
    }

    /// <summary>A tag with numbers, which have no size.</summary>
    internal static byte[] Numbers(byte tag, params ulong[] values)
    {
        return [tag, .. values.SelectMany(Number)];
    }

    internal static byte[] Singles(byte tag, params float[] values)
    {
        return [tag, .. values.SelectMany(static value => BitConverter.IsLittleEndian ? BitConverter.GetBytes(value) : [.. BitConverter.GetBytes(value).Reverse()])];
    }

    /// <summary>A stroke: the number of points and the arrays, which are packed already.</summary>
    internal static byte[] Points(int count, params byte[][] arrays)
    {
        return Item(Stroke, [Number((ulong)count), .. arrays]);
    }

    internal static byte[] Number(ulong value)
    {
        var bytes = new List<byte>();
        while (value >= 128)
        {
            bytes.Add((byte)(value | 128));
            value >>= 7;
        }

        bytes.Add((byte)value);
        return [.. bytes];
    }

    internal static byte[] Signed(long value)
    {
        return Number(((ulong)Math.Abs(value) << 1) | (value < 0 ? 1u : 0u));
    }

    /// <summary>The values as they are, each with a number of bits.</summary>
    internal static byte[] Pack(int bits, params int[] values)
    {
        return [(byte)(bits & 31), .. Bits(bits, values.Select(static value => (long)value))];
    }

    /// <summary>The first value, the first difference and the differences of the differences.</summary>
    internal static byte[] PackDelta(int bits, params int[] values)
    {
        var second = new List<long>();
        for (int i = 2; i < values.Length; i++)
        {
            second.Add((long)values[i] - (2L * values[i - 1]) + values[i - 2]);
        }

        byte[] plain = [.. values.Length > 0 ? Signed(values[0]) : [], .. values.Length > 1 ? Signed((long)values[1] - values[0]) : []];
        return [(byte)(0x20 | (bits & 31)), .. plain, .. Bits(bits, second)];
    }

    /// <summary>The differences of the differences, with two points at 0 in front, in the code words of a default Huffman table.</summary>
    internal static byte[] PackHuffman(int table, params int[] values)
    {
        int[] padded = [0, 0, .. values];
        return PackHuffmanDifferences(table, values.Select((_, i) => padded[i + 2] - (2 * padded[i + 1]) + padded[i]));
    }

    /// <summary>Numbers in the code words of a default Huffman table.</summary>
    internal static byte[] PackHuffmanDifferences(int table, IEnumerable<int> second)
    {
        return [(byte)(0x80 | table), .. Bytes(string.Concat(second.Select(value => CodeWord(table, value))))];
    }

    private static string CodeWord(int table, int value)
    {
        if (value == 0)
        {
            return "0";
        }

        int size = Math.Abs(value);
        (int Lowest, int Highest, int Bits)[] groups = HuffmanGroups[table];
        int group = Array.FindIndex(groups, item => size <= item.Highest);
        return new string('1', group + 1) + "0" + Convert.ToString(size - groups[group].Lowest, 2).PadLeft(groups[group].Bits - 1, '0')[^(groups[group].Bits - 1)..] + (value < 0 ? "1" : "0");
    }

    // A character for each bit, which is slow and plain.
    private static byte[] Bits(int bits, IEnumerable<long> values)
    {
        return Bytes(string.Concat(values.Select(value => Convert.ToString(value, 2).PadLeft(64, '0')[^bits..])));
    }

    private static byte[] Bytes(string text)
    {
        text = text.PadRight((text.Length + 7) / 8 * 8, '0');
        return [.. Enumerable.Range(0, text.Length / 8).Select(i => Convert.ToByte(text.Substring(i * 8, 8), 2))];
    }
}
