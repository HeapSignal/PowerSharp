// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using PowerSharp.Provenance.Verification;

namespace PowerSharp.Provenance.Binding;

/// <summary>
/// Which bytes of a ZIP archive the hashes of C2PA cover (C2PA 2.4, appendix A.6.2): each entry but the manifest from its local header to the end of its data descriptor, and the central directory
/// with its end record, without the CRC-32 of the manifest.
/// </summary>
internal sealed class ZipCollection
{
    private const int LocalHeaderLength = 30;
    private const int BufferSize = 81_920;

    private readonly DataHashRange[] _directory;

    private ZipCollection(IReadOnlyList<ZipCollectionEntry> entries, DataHashRange[] directory, bool isComplete)
    {
        Entries = entries;
        _directory = directory;
        IsComplete = isComplete;
    }

    /// <summary>Gets the entries without the manifest, in the order of the directory.</summary>
    public IReadOnlyList<ZipCollectionEntry> Entries { get; }

    /// <summary>Gets a value indicating whether the archive has no byte outside of its entries, its directory and the end record.</summary>
    public bool IsComplete { get; }

    /// <summary>Reads the headers of an archive.</summary>
    /// <param name="file">The archive: readable and seekable.</param>
    /// <returns>The ranges, or <see langword="null"/> when a header is damaged, two entries have one name or share bytes, or the header of the manifest is not the one of the directory.</returns>
    public static ZipCollection? Read(Stream file)
    {
        if (ZipManifest.ReadHeaders(file) is not { } archive)
        {
            return null;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        var entries = new List<ZipCollectionEntry>(archive.Headers.Count);
        var used = new List<DataHashRange>(archive.Headers.Count + 2) { archive.Directory, archive.End };
        DataHashRange[] directory = [archive.Directory, archive.End];
        foreach (ZipHeader header in archive.Headers)
        {
            bool isManifest = ZipManifest.IsManifest(header.Name);
            if (!names.Add(header.Name) || Measure(file, header, isManifest) is not { } range)
            {
                return null;
            }

            used.Add(range);
            if (isManifest)
            {
                if (directory.Length > 2)
                {
                    return null;
                }

                long checksum = header.Range.Start + 16;
                directory = [Between(archive.Directory.Start, checksum), Between(checksum + 4, archive.Directory.End), archive.End];
            }
            else
            {
                entries.Add(new ZipCollectionEntry(header.Name, range, header.Size));
            }
        }

        used.Sort(static (left, right) => left.Start != right.Start ? left.Start.CompareTo(right.Start) : left.End.CompareTo(right.End));
        long end = 0;
        bool isComplete = true;
        foreach (DataHashRange range in used)
        {
            if (range.Start < end)
            {
                return null;
            }

            isComplete &= range.Start == end;
            end = range.End;
        }

        return new ZipCollection(entries, directory, isComplete && end == file.Length);
    }

    /// <summary>Hashes one entry.</summary>
    public static byte[] Hash(Stream file, HashAlgorithmName algorithm, ZipCollectionEntry entry)
    {
        return Hash(file, algorithm, [entry.Range]);
    }

    /// <summary>Hashes the directory and the end record.</summary>
    public byte[] HashDirectory(Stream file, HashAlgorithmName algorithm)
    {
        return Hash(file, algorithm, _directory);
    }

    private static byte[] Hash(Stream file, HashAlgorithmName algorithm, IEnumerable<DataHashRange> ranges)
    {
        using var hash = IncrementalHash.CreateHash(algorithm);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            foreach (DataHashRange range in ranges)
            {
                file.Position = range.Start;
                long left = range.Length;
                while (left > 0)
                {
                    int count = (int)Math.Min(left, buffer.Length);
                    file.ReadExactly(buffer, 0, count);
                    hash.AppendData(buffer, 0, count);
                    left -= count;
                }
            }

            return hash.GetHashAndReset();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static DataHashRange Between(long start, long end)
    {
        return new DataHashRange(start, end - start);
    }

    private static DataHashRange? Measure(Stream file, ZipHeader header, bool isManifest)
    {
        Span<byte> local = stackalloc byte[LocalHeaderLength];
        if (header.Local < 0 || header.Compressed < 0 || header.Local > file.Length - LocalHeaderLength)
        {
            return null;
        }

        ZipManifest.Read(file, header.Local, local);
        int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(local[26..]);
        long data = header.Local + LocalHeaderLength + nameLength + BinaryPrimitives.ReadUInt16LittleEndian(local[28..]);
        if (!local.StartsWith("PK\u0003\u0004"u8) || data > file.Length - header.Compressed)
        {
            return null;
        }

        // No hash covers the entry of the manifest, so its header has to say what the directory says, which is covered. C2PA allows neither flags nor a descriptor there.
        if (isManifest)
        {
            byte[] name = new byte[nameLength];
            ZipManifest.Read(file, header.Local + LocalHeaderLength, name);
            if (data != header.Local + LocalHeaderLength + nameLength || !local[4..26].SequenceEqual(header.Fields.Span) || !name.AsSpan().SequenceEqual(header.RawName.Span))
            {
                return null;
            }
        }

        long end = data + header.Compressed;
        if ((BinaryPrimitives.ReadUInt16LittleEndian(local[6..]) & 8) != 0)
        {
            if (MeasureDescriptor(file, end, header) is not { } length)
            {
                return null;
            }

            end += length;
        }

        return Between(header.Local, end);
    }

    // The descriptor has the CRC-32 and both sizes, of 4 or 8 bytes, with or without a signature before them (PKWARE APPNOTE 4.3.9).
    private static int? MeasureDescriptor(Stream file, long start, ZipHeader header)
    {
        Span<byte> buffer = stackalloc byte[24];
        int available = (int)Math.Min(buffer.Length, file.Length - start);
        ZipManifest.Read(file, start, buffer[..available]);
        foreach (int signature in buffer.StartsWith("PK\u0007\u0008"u8) ? new[] { 4, 0 } : [0])
        {
            ReadOnlySpan<byte> fields = buffer[signature..available];
            if (fields.Length < 12 || BinaryPrimitives.ReadUInt32LittleEndian(fields) != header.Crc)
            {
                continue;
            }

            if (BinaryPrimitives.ReadUInt32LittleEndian(fields[4..]) == header.Compressed && BinaryPrimitives.ReadUInt32LittleEndian(fields[8..]) == header.Size)
            {
                return signature + 12;
            }

            if (fields.Length >= 20 && BinaryPrimitives.ReadInt64LittleEndian(fields[4..]) == header.Compressed && BinaryPrimitives.ReadInt64LittleEndian(fields[12..]) == header.Size)
            {
                return signature + 20;
            }
        }

        return null;
    }
}

/// <summary>One entry of an archive.</summary>
/// <param name="Name">The name of the entry.</param>
/// <param name="Range">The bytes that its hash covers.</param>
/// <param name="Size">The size of its content.</param>
internal readonly record struct ZipCollectionEntry(string Name, DataHashRange Range, long Size);
