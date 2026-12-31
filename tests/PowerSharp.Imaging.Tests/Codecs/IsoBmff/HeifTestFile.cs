// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Imaging.Tests.Codecs.IsoBmff;

/// <summary>Writes files with a grid of pictures (ISO/IEC 23008-12, section 6.6.2.3) for tests.</summary>
internal sealed class HeifTestFile
{
    private readonly List<(string Type, int[] Properties, (int Offset, int Length)[] Extents)> _items = [];
    private readonly List<byte[]> _properties = [];
    private readonly List<byte> _data = [];

    /// <summary>Adds a property box and gives its number.</summary>
    internal int AddProperty(string type, params byte[] content)
    {
        _properties.Add(Box(type, content));
        return _properties.Count;
    }

    /// <summary>Adds data and gives where they are.</summary>
    internal (int Offset, int Length) AddData(params byte[] data)
    {
        _data.AddRange(data);
        return (_data.Count - data.Length, data.Length);
    }

    /// <summary>Adds an item and gives its number.</summary>
    internal int AddItem(string type, int[] properties, params (int Offset, int Length)[] extents)
    {
        _items.Add((type, properties, extents));
        return _items.Count;
    }

    /// <summary>Writes the file. Its picture is a grid of the items.</summary>
    internal byte[] WriteGrid(int columns, int width, int height, params int[] tiles)
    {
        (int, int) grid = AddData([0, 0, (byte)((tiles.Length / columns) - 1), (byte)(columns - 1), .. Two(width), .. Two(height)]);
        int primary = AddItem("grid", [], grid);
        byte[] start = Box("ftyp", [.. "avif"u8, 0, 0, 0, 0]);
        byte[] meta = WriteMeta(primary, tiles, 0);
        return [.. start, .. WriteMeta(primary, tiles, start.Length + meta.Length + 8), .. Box("mdat", [.. _data])];
    }

    private byte[] WriteMeta(int primary, int[] tiles, int start)
    {
        List<byte> locations = [0, 0, 0, 0, 0x44, 0, .. Two(_items.Count)];
        List<byte> infos = [0, 0, 0, 0, .. Two(_items.Count)];
        List<byte> links = [0, 0, 0, 0, .. Four(_items.Count)];
        for (int i = 0; i < _items.Count; i++)
        {
            (string type, int[] properties, (int Offset, int Length)[] extents) = _items[i];
            locations.AddRange([.. Two(i + 1), 0, 0, .. Two(extents.Length)]);
            foreach ((int offset, int length) in extents)
            {
                locations.AddRange([.. Four(start + offset), .. Four(length)]);
            }

            infos.AddRange(Box("infe", [2, 0, 0, 0, .. Two(i + 1), 0, 0, .. Encoding.ASCII.GetBytes(type), 0]));
            links.AddRange([.. Two(i + 1), (byte)properties.Length, .. properties.Select(static property => (byte)property)]);
        }

        byte[] reference = Box("dimg", [.. Two(primary), .. Two(tiles.Length), .. tiles.SelectMany(Two)]);
        return Box(
            "meta",
            [
                0, 0, 0, 0,
                .. Box("pitm", [0, 0, 0, 0, .. Two(primary)]),
                .. Box("iloc", [.. locations]),
                .. Box("iinf", [.. infos]),
                .. Box("iref", [0, 0, 0, 0, .. reference]),
                .. Box("iprp", [.. Box("ipco", [.. _properties.SelectMany(static property => property)]), .. Box("ipma", [.. links])]),
            ]);
    }

    private static byte[] Box(string type, byte[] content)
    {
        return [.. Four(content.Length + 8), .. Encoding.ASCII.GetBytes(type), .. content];
    }

    private static byte[] Two(int value)
    {
        return [(byte)(value >> 8), (byte)value];
    }

    private static byte[] Four(int value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }
}
