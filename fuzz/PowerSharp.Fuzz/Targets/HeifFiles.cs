// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Fuzz.Targets;

/// <summary>Writes files in the container that AVIF and HEIC share.</summary>
internal static class HeifFiles
{
    private const int Side = 64;

    /// <summary>Makes a file that is short and takes long: a grid of 64 by 64 tiles that are all the same item.</summary>
    /// <param name="brand">The major brand.</param>
    /// <param name="coding">The type of the item.</param>
    /// <param name="tile">The data of the item.</param>
    /// <param name="properties">The <c>iprp</c> box, or nothing.</param>
    /// <param name="width">The columns of a tile.</param>
    /// <param name="height">The rows of a tile.</param>
    /// <returns>The file.</returns>
    internal static byte[] Grid(string brand, string coding, byte[] tile, byte[] properties, int width, int height)
    {
        byte[] grid = [0, 0, Side - 1, Side - 1, .. Short(Side * width), .. Short(Side * height)];
        byte[] type = Box("ftyp", [.. Encoding.ASCII.GetBytes(brand), 0, 0, 0, 0, .. Encoding.ASCII.GetBytes(brand), .. "mif1"u8]);
        byte[] tiles = [.. Enumerable.Repeat(Short(2), Side * Side).SelectMany(static id => id)];

        // The offset of the tile depends on the length of the boxes before it, which does not depend on the offset.
        byte[] meta = Meta(coding, properties, 0, tile.Length, grid, tiles);
        meta = Meta(coding, properties, type.Length + meta.Length + 8, tile.Length, grid, tiles);
        return [.. type, .. meta, .. Box("mdat", tile)];
    }

    private static byte[] Meta(string coding, byte[] properties, int offset, int length, byte[] grid, byte[] tiles)
    {
        byte[] locations =
        [
            1, 0, 0, 0, 0x44, 0, .. Short(2),
            .. Short(1), .. Short(1), .. Short(0), .. Short(1), .. Long(0), .. Long(grid.Length),
            .. Short(2), .. Short(0), .. Short(0), .. Short(1), .. Long(offset), .. Long(length),
        ];
        return Box(
            "meta",
            [
                0, 0, 0, 0,
                .. Box("hdlr", [0, 0, 0, 0, 0, 0, 0, 0, .. "pict"u8, .. new byte[13]]),
                .. Box("pitm", [0, 0, 0, 0, .. Short(1)]),
                .. Box("iloc", locations),
                .. Box("iinf", [0, 0, 0, 0, .. Short(2), .. Info(1, "grid"), .. Info(2, coding)]),
                .. Box("iref", [0, 0, 0, 0, .. Box("dimg", [.. Short(1), .. Short(tiles.Length / 2), .. tiles])]),
                .. properties,
                .. Box("idat", grid),
            ]);
    }

    private static byte[] Info(int id, string type)
    {
        return Box("infe", [2, 0, 0, 0, .. Short(id), 0, 0, .. Encoding.ASCII.GetBytes(type), 0]);
    }

    internal static byte[] Box(string type, byte[] content)
    {
        return [.. Long(content.Length + 8), .. Encoding.ASCII.GetBytes(type), .. content];
    }

    private static byte[] Short(int value)
    {
        return [(byte)(value >> 8), (byte)value];
    }

    private static byte[] Long(int value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }
}
