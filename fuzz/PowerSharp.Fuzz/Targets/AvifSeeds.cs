// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Fuzz.Targets;

/// <summary>Small AVIF files for the campaigns: files of the tests of PowerSharp.Imaging (AvifFixtures), which avifenc made from drawn pictures.</summary>
internal static class AvifSeeds
{
    // Lossless 4:4:4 with the identity matrix.
    private const string Lossless =
        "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";

    // Colors and opacity in two items.
    private const string Alpha =
        "AAAAIGZ0eXBhdmlmAAAAAGF2aWZtaWYxbWlhZk1BMUEAAAGGbWV0YQAAAAAAAAAhaGRscgAAAAAAAAAAcGljdAAAAAAAAAAAAAAAAAAAAAAOcGl0bQAAAAAAAQAAACxpbG9jAAAAAEQAAAIAAQAAAAEAAAH8AAAC"
        + "XgACAAAAAQAAAa4AAABOAAAAQmlpbmYAAAAAAAIAAAAaaW5mZQIAAAAAAQAAYXYwMUNvbG9yAAAAABppbmZlAgAAAAACAABhdjAxQWxwaGEAAAAAGmlyZWYAAAAAAAAADmF1eGwAAgABAAEAAADDaXBycAAAAJ1p"
        + "cGNvAAAAFGlzcGUAAAAAAAAAMAAAACgAAAAQcGl4aQAAAAADCAgIAAAADGF2MUOBIAAAAAAAE2NvbHJuY2x4AAEADQAGgAAAAA5waXhpAAAAAAEIAAAADGF2MUOBABwAAAAAOGF1eEMAAAAAdXJuOm1wZWc6bXBl"
        + "Z0I6Y2ljcDpzeXN0ZW1zOmF1eGlsaWFyeTphbHBoYQAAAAAeaXBtYQAAAAAAAAACAAEEAQKDBAACBAEFhgcAAAK0bWRhdBIACgYYFW+dlUAyQhGADDEQtzLQxJmRpAH9mUzE6KReBa8EEFKIO0uwIxdZZ13nyRD5"
        + "F0mSoB8InYKdYo+EiQG8KYrI7CfdBrcL5nMLqRIACgk4FW+dtAQ0GkAyzgQTwmMmgggcnwgAAAB0yab7HWMzHNclNjwkymMWSZP+In22JolP0W/7siSRaLoF63SoEHXmzIvG3zpwVRM0Y0bK4o5jELDeXM1eI3lE"
        + "yzndolZANSCvJtBf+Q8bjat2P1Q+n86leU/kJVsMyYr+Md7fDAFkKkkbj+IvXlwEC4axmzCWtv38ofGbJEiUZVCyKhyRJtnFei8Ei3LybjbbRNXECGPfcAWm4pXc/FnuF1NQeXdj8W34Pge6hGuyi6Bi3Qwy7X8c"
        + "5PBU3l3GJjcrk9lcFtXzx4Fr9ZHuLOxv7HiurAa2xN7O76z5VsOPa+Lj9A+h7JquKeWAuDtXnhcnwb6iNJjUG1jX2jcygVCh/q0N+aG6VP54RjX2wxqaKoHO57/81dV6EHog0xPU3ZwxX8dZ3RXEeAxt0Gd8E8ni"
        + "Pz5gfsqRs4d6eaz/VnKVOU4aSh9kAYVU+rdDyG6BcdxMUiDK2ZBzBob+WHIiVU0Ee8MunbyJdebvuWfPtppaPALXNC//hhlX5/YhouiKENODBMrNAM9ZJHdFReu+NrK7DjZCMPsEnfkOCl1Hy5F5j5npdnBwK3ce"
        + "HbeDFym/9BiT3W7VDbhdJTaauOpdk5I5DW0smRVuwjjvosMN6KIyS3C0Qi8O09pwdy32XKOhtoyevnO4JE6yao75oxO3i2QuJgL1rzxnS04ATNZk1k/J6RgwwF5FM083VbS9atSpMZ2gxurY97gHRUSr+0Y4Oxge"
        + "ZmDjhUWSJZ1PY0Qy4ggwFeWtasbSUXGcYTaNEtXHl50Z1A==";

    // Two tiles side by side.
    private const string Grid =
        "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";

    // 10 bits with PQ.
    private const string Deep =
        "AAAAIGZ0eXBhdmlmAAAAAGF2aWZtaWYxbWlhZk1BMUEAAAD4bWV0YQAAAAAAAAAhaGRscgAAAAAAAAAAcGljdAAAAAAAAAAAAAAAAAAAAAAOcGl0bQAAAAAAAQAAAB5pbG9jAAAAAEQAAAEAAQAAAAEAAAEgAAAC"
        + "XgAAAChpaW5mAAAAAAABAAAAGmluZmUCAAAAAAEAAGF2MDFDb2xvcgAAAAB3aXBycAAAAFdpcGNvAAAAFGlzcGUAAAAAAAAAMAAAACgAAAAQcGl4aQAAAAADCgoKAAAADGF2MUOBIEAAAAAAE2NvbHJuY2x4AAkA"
        + "EAAJgAAAAAxjbGxpA+gBkAAAABhpcG1hAAAAAAAAAAEAAQUBAoMEBQAAAmZtZGF0EgAKCTgVb528JEAmQDLOBBPCYyaBxyivCAAAAHTB7mvc/GKO+KkQOcpVEM/nyH21lGMC0uDJnL9cVZfAlCImTVbbzsoipZWL"
        + "NPwtSxRGm+wpaImHSB3SNTjggUKuxTm8qPrfpL4NMs9x1NHjstBR5C64ZJFw1ZTekuiymCFlw9OkzLDA6GbWCUh3KjwMNAij+R7w2WMepV46eaci1vGwkVBRC2SDpaZwisQzilQX5W5h9INSpSs36vuZ9Knm/sJE"
        + "e/JdVro2qf0kfAQ4JW64GsX1TLz6ewkE20tB56FfF9ujLeT+9/DvlqMoH8VMMKio91rE/VjPGSlSy3DGf1pZEPkSnk8XQq3qkh7pIdaK1AXKFbUhFoNr+4CkWCTGp44ZAUmRd3tilRBZaEP9c+xH9dEk8Z8CHtzE"
        + "8tNGfxhnORrP26/PpqGSUAFDO8Z87WBWknE/6nU3wcGYuPaeXrbWRKhF1ZL1gjYYBqrGMnzS5/SjvfiGhCq9mlpc27Ora++iMHtVdSruhwI9JKz3laifW7HL2j8sOvT02MLblnzf6vdtL2Ndzcbh83vFRDk/1jS5"
        + "DfJFadYeil10QCzriOwSMQHVC/jwhvX6L5wZre3HMkLl+FbUBZyN/vyg1fiFXPUqctTQXx8ok4zLu/S8NMeLhSL2A//XNI5CXsctzZnYqE76+W+9wSOc7JIpoVBF6KdRkQK8dtUq0q0sq5vKNtirK02NrQMnY3UJ"
        + "OfnqU31oHYunY6PknkAstuX4BK3y24REddPrXwqCwPvqusxs0a2BBNS3JanppKAYAG+QckLA";

    internal static ReadOnlyMemory<byte>[] All()
    {
        return [Convert.FromBase64String(Lossless), Convert.FromBase64String(Alpha), Convert.FromBase64String(Grid), Convert.FromBase64String(Deep)];
    }

    /// <summary>Makes a file that is short and takes long: a grid of 64 by 64 tiles that are all the same item.</summary>
    internal static ReadOnlyMemory<byte> Slow()
    {
        byte[] seed = Convert.FromBase64String(Lossless);
        int data = seed.AsSpan().IndexOf("mdat"u8) + 4;
        byte[] tile = seed[data..];
        const int Side = 64;
        byte[] grid = [0, 0, Side - 1, Side - 1, .. Short(Side * 32), .. Short(Side * 24)];
        byte[] type = Box("ftyp", [.. "avif"u8, 0, 0, 0, 0, .. "avifmif1"u8]);
        byte[] tiles = [.. Enumerable.Repeat(Short(2), Side * Side).SelectMany(static id => id)];

        // The offset of the tile depends on the length of the boxes before it, which does not depend on the offset.
        byte[] meta = Meta(0, tile.Length, grid, tiles);
        meta = Meta(type.Length + meta.Length + 8, tile.Length, grid, tiles);
        return (byte[])[.. type, .. meta, .. Box("mdat", tile)];
    }

    private static byte[] Meta(int offset, int length, byte[] grid, byte[] tiles)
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
                .. Box("iinf", [0, 0, 0, 0, .. Short(2), .. Info(1, "grid"), .. Info(2, "av01")]),
                .. Box("iref", [0, 0, 0, 0, .. Box("dimg", [.. Short(1), .. Short(tiles.Length / 2), .. tiles])]),
                .. Box("idat", grid),
            ]);
    }

    private static byte[] Info(int id, string type)
    {
        return Box("infe", [2, 0, 0, 0, .. Short(id), 0, 0, .. Encoding.ASCII.GetBytes(type), 0]);
    }

    private static byte[] Box(string type, byte[] content)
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
