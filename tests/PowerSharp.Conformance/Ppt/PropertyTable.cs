// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Node = PowerSharp.Conformance.Ppt.RecordTreeComparer.Node;

namespace PowerSharp.Conformance.Ppt;

/// <summary>
/// The property tables of a shape by what they say (T22.26.02). FR-PPT-322 has the writer leave out what is the default of the format, so a default that the source states and a property that it does not state are
/// the same. For a shape that follows one of the master they are not, because there the value of the master would count: such a table keeps its defaults.
/// </summary>
/// <remarks>
/// Not compared are the bit <c>fBid</c> of a property with complex data, which has a meaning for the index of a picture only, and <c>lTxid</c>: it is the address that the text had in the memory of the program that
/// wrote the file (each file of the corpus has other values, a multiple of 8 near to each other), and the text of a shape is found by its container.
/// </remarks>
internal static class PropertyTable
{
    private const int EntrySize = 6;
    private const int BlipBit = 0x4000;
    private const int TextId = 0x080;
    private const int MasterShape = 0x301;

    // [MS-ODRAW] 2.3: the values that count for a property that no table states. Lengths are in EMU, fractions have 16 bits behind the point.
    private static readonly Dictionary<int, uint> s_defaults = new()
    {
        [0x004] = 0,
        [0x081] = 91440,
        [0x082] = 45720,
        [0x083] = 91440,
        [0x084] = 45720,
        [0x085] = 0,
        [0x087] = 0,
        [0x088] = 0,
        [0x089] = 0,
        [0x0C2] = 1,
        [0x0C3] = 36 << 16,
        [0x0C4] = 1 << 16,
        [0x100] = 0,
        [0x101] = 0,
        [0x102] = 0,
        [0x103] = 0,
        [0x108] = 1 << 16,
        [0x109] = 0,
        [0x140] = 0,
        [0x141] = 0,
        [0x142] = 21600,
        [0x143] = 21600,
        [0x144] = 1,
        [0x180] = 0,
        [0x181] = 0xFFFFFF,
        [0x182] = 1 << 16,
        [0x183] = 0xFFFFFF,
        [0x184] = 1 << 16,
        [0x18B] = 0,
        [0x18C] = 0,
        [0x18D] = 0,
        [0x18E] = 0,
        [0x18F] = 0,
        [0x190] = 0,
        [0x1C0] = 0,
        [0x1C1] = 1 << 16,
        [0x1C4] = 0,
        [0x1CB] = 9525,
        [0x1CC] = 8 << 16,
        [0x1CD] = 0,
        [0x1CE] = 0,
        [0x1D0] = 0,
        [0x1D1] = 0,
        [0x1D2] = 1,
        [0x1D3] = 1,
        [0x1D4] = 1,
        [0x1D5] = 1,
        [0x1D6] = 2,
        [0x1D7] = 2,
        [0x200] = 0,
        [0x201] = 0x808080,
        [0x204] = 1 << 16,
        [0x205] = 25400,
        [0x206] = 25400,
        [0x304] = 1,
    };

    // The Boolean groups: the bits that are on when no table states them. Bits that are not known here stay in the comparison when they have their use bit.
    private static readonly Dictionary<int, (uint Known, uint On)> s_booleans = new()
    {
        [0x07F] = (0x01FF, 0),
        [0x0BF] = (0x001F, 0x0010),
        [0x13F] = (0x000F, 0),
        [0x17F] = (0x003F, 0x0039),
        [0x1BF] = (0x007F, 0x001C),
        [0x1FF] = (0x007F, 0x002C),
        [0x23F] = (0x0003, 0),

        // [MS-ODRAW] 2.3.15.15 and 2.3.16.28: a value MUST be ignored when its fUse bit is 0. What is stated with its bit stays in the comparison, also a default.
        [0x2BF] = (0, 0),
        [0x2FF] = (0, 0),

        [0x33F] = (0x0009, 0),
        [0x3BF] = (0x0003, 0x0001),
    };

    // The properties that hold an IMsoArray.
    private static readonly HashSet<int> s_arrays = [0x145, 0x146, 0x151, 0x152, 0x155, 0x156, 0x157, 0x197, 0x1CF, 0x383];

    /// <summary>Gets whether a record is a property table.</summary>
    /// <param name="type">Its type.</param>
    /// <returns><see langword="true"/> for the primary, the secondary and the tertiary table.</returns>
    public static bool IsTable(int type)
    {
        return type is 0xF00B or 0xF121 or 0xF122;
    }

    /// <summary>Replaces the tables of a shape by their properties in the order of the identifiers. A table that says nothing is taken away.</summary>
    /// <param name="shape">The container of the shape.</param>
    public static void Normalize(Node shape)
    {
        var tables = shape.Children.Where(static child => IsTable(child.Type)).ToDictionary(static child => child, static child => Read(child));
        bool follows = tables.Values.Any(static table => table.ContainsKey(MasterShape));
        for (int i = shape.Children.Count - 1; i >= 0; i--)
        {
            if (!tables.TryGetValue(shape.Children[i], out SortedDictionary<int, byte[]>? table))
            {
                continue;
            }

            if (!follows)
            {
                foreach (int id in table.Keys.Where(id => IsDefault(id, table[id])).ToArray())
                {
                    _ = table.Remove(id);
                }
            }

            if (table.Count == 0)
            {
                shape.Children.RemoveAt(i);
            }
            else
            {
                shape.Children[i] = shape.Children[i] with { Data = Write(table) };
            }
        }
    }

    /// <summary>Lists the properties that differ.</summary>
    /// <param name="expected">The normalized table of the source.</param>
    /// <param name="actual">The normalized table that was written.</param>
    /// <returns>Each property with both values.</returns>
    public static string Describe(byte[] expected, byte[] actual)
    {
        string[] left = Encoding.UTF8.GetString(expected).Split('\n');
        string[] right = Encoding.UTF8.GetString(actual).Split('\n');
        return "-" + string.Join(" -", left.Except(right).Select(Shorten)) + " +" + string.Join(" +", right.Except(left).Select(Shorten));
    }

    private static uint SizeOf(int element)
    {
        return element == 0xFFF0 ? 4u : (uint)element;
    }

    private static string Shorten(string line)
    {
        return line.Length > 60 ? line[..60] + "~" : line;
    }

    private static bool IsDefault(int id, byte[] value)
    {
        return value.Length == sizeof(uint) && BinaryPrimitives.ReadUInt32LittleEndian(value) == (s_booleans.ContainsKey(id) ? 0 : s_defaults.GetValueOrDefault(id, uint.MaxValue));
    }

    private static SortedDictionary<int, byte[]> Read(Node node)
    {
        var table = new SortedDictionary<int, byte[]>();
        byte[] data = node.Data;
        int count = Math.Min(node.Instance, data.Length / EntrySize);
        int complex = count * EntrySize;
        bool follows = Enumerable.Range(0, count).Any(i => (BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i * EntrySize)) & 0x3FFF) == MasterShape);
        for (int i = 0; i < count; i++)
        {
            int raw = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i * EntrySize));
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((i * EntrySize) + 2));
            int id = raw & 0x3FFF;
            if ((raw & 0x8000) != 0)
            {
                int length = (int)Math.Min(value, (uint)(data.Length - complex));
                if (s_arrays.Contains(id) && complex + 6 <= data.Length
                    && BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(complex)) * SizeOf(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(complex + 4))) == value)
                {
                    // LibreOffice states the length of the elements without the six bytes in front of them, which are there.
                    length = Math.Min(length + 6, data.Length - complex);
                }

                byte[] content = data[complex..(complex + length)];
                table[id] = PackageContent.TryRead(content, out byte[]? package) ? package : content;
                complex += length;
            }
            else if (s_booleans.TryGetValue(id, out (uint Known, uint On) group))
            {
                // Without the bit that says so a value does not count, and a stated default says nothing.
                uint used = value >> 16;
                used &= follows ? uint.MaxValue : ~(group.Known & ~(value ^ group.On));
                table[id] = BitConverter.GetBytes((used << 16) | (value & used));
            }
            else if (id != TextId)
            {
                // For a plain value the bit says that it is the number of a picture, which is another statement than the same number without it.
                table[raw & (0x3FFF | BlipBit)] = BitConverter.GetBytes(value);
            }
        }

        return table;
    }

    private static byte[] Write(SortedDictionary<int, byte[]> table)
    {
        return Encoding.UTF8.GetBytes(string.Join('\n', table.Select(static entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Key:X3}={Text(entry.Value)}"))));
    }

    private static string Text(byte[] value)
    {
        return value.Length == sizeof(uint) ? BinaryPrimitives.ReadUInt32LittleEndian(value).ToString("X", CultureInfo.InvariantCulture) : Convert.ToHexString(value);
    }
}
