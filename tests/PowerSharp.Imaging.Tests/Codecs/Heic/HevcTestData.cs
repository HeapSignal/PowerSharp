// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

extern alias heic;

using System.Buffers.Binary;
using System.Security.Cryptography;
using heic::PowerSharp.Imaging.Heic;
using heic::PowerSharp.Imaging.Codecs.IsoBmff;

namespace PowerSharp.Imaging.Tests.Codecs.Heic;

/// <summary>HEVC streams as the decoder takes them, and what comes out of it.</summary>
internal static class HevcTestData
{
    private const int LastSliceType = 31;

    /// <summary>Turns a stream with start codes into the content of an <c>hvcC</c> box and the data of an item.</summary>
    internal static (byte[] Configuration, byte[] Data) Wrap(byte[] stream)
    {
        List<byte> configuration = [1, .. new byte[20], 3, 0];
        List<byte> data = [];
        byte[] length = new byte[4];
        foreach (Range range in Split(stream))
        {
            byte[] unit = stream[range];
            int type = (unit[0] >> 1) & 63;
            BinaryPrimitives.WriteInt32BigEndian(length, unit.Length);
            if (type > LastSliceType)
            {
                configuration[22]++;
                configuration.AddRange([(byte)type, 0, 1, length[2], length[3], .. unit]);
            }
            else
            {
                data.AddRange([.. length, .. unit]);
            }
        }

        return ([.. configuration], [.. data]);
    }

    internal static HevcResult Decode(byte[] stream)
    {
        (byte[] configuration, byte[] data) = Wrap(stream);
        return Decode(configuration, data);
    }

    // A damaged size must not make the tests slow; HeicDecoder has the limits of the request in this place.
    internal static HevcResult Decode(byte[] configuration, byte[] data)
    {
        try
        {
            return HevcIntraDecoder.Decode(
                configuration,
                data,
                static (width, height, bytes) =>
                {
                    if (bytes > 1 << 22)
                    {
                        throw new InsufficientMemoryException("Too large for this test.");
                    }
                },
                CancellationToken.None);
        }
        catch (InsufficientMemoryException problem)
        {
            return new HevcResult(HevcStatus.Invalid, null, problem.Message);
        }
    }

    /// <summary>Gets the SHA-256 of the planes one after the other, with two bytes for each sample of more than 8 bits.</summary>
    internal static string Hash(HevcPicture picture)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        bool two = Math.Max(picture.LumaDepth, picture.ChromaDepth) > 8;
        foreach (HeifPlane plane in picture.Planes)
        {
            byte[] row = new byte[plane.Width * (two ? 2 : 1)];
            for (int y = 0; y < plane.Height; y++)
            {
                ReadOnlySpan<ushort> samples = plane.GetRow(y);
                for (int x = 0; x < samples.Length; x++)
                {
                    if (two)
                    {
                        BinaryPrimitives.WriteUInt16LittleEndian(row.AsSpan(x * 2), samples[x]);
                    }
                    else
                    {
                        row[x] = (byte)samples[x];
                    }
                }

                hash.AppendData(row);
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static List<Range> Split(byte[] stream)
    {
        List<Range> units = [];
        int start = -1;
        for (int i = 0; i + 3 <= stream.Length; i++)
        {
            if (stream[i] == 0 && stream[i + 1] == 0 && stream[i + 2] == 1)
            {
                Add(i);
                i += 2;
                start = i + 1;
            }
        }

        Add(stream.Length);
        return units;

        // The zeros before a start code belong to no unit.
        void Add(int end)
        {
            while (end > start && start >= 0 && stream[end - 1] == 0)
            {
                end--;
            }

            if (start >= 0)
            {
                units.Add(start..end);
            }
        }
    }
}
