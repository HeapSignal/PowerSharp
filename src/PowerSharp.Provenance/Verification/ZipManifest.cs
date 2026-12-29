// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Unicode;
using PowerSharp.Formats.Pptx.CustomParts;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Embedding;

namespace PowerSharp.Provenance.Verification;

/// <summary>
/// Finds the manifest store in a package of the PPTX family by the headers of its ZIP archive (spec 40 FR-ENH-162): the entry that C2PA defines, or the part that earlier builds wrote. It needs the
/// exact bytes that hold the store and its two CRC-32 fields, which the readers of packages do not tell, and it reads nothing but the directory and that one entry.
/// </summary>
internal static class ZipManifest
{
    private const int EndRecordLength = 22;
    private const int DirectoryHeaderLength = 46;
    private const int LocalHeaderLength = 30;
    private const int MaxDirectoryLength = 64 * 1024 * 1024;

    private static readonly string s_name = PowerSharpPartTypes.ProvenancePart.ToZipItemName();
    private static readonly string s_earlierName = PowerSharpPartTypes.EarlierProvenancePart.ToZipItemName();

    /// <summary>Tells whether a file starts like a ZIP archive.</summary>
    internal static bool IsZip(Stream file)
    {
        if (file.Length < EndRecordLength)
        {
            return false;
        }

        Span<byte> start = stackalloc byte[4];
        Read(file, 0, start);
        return start.SequenceEqual("PK\u0003\u0004"u8);
    }

    /// <summary>Tells whether an entry is a manifest store. The names of parts do not depend on the case.</summary>
    internal static bool IsManifest(string name)
    {
        return name.Equals(s_name, StringComparison.OrdinalIgnoreCase) || name.Equals(s_earlierName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads the central directory.</summary>
    /// <param name="file">The archive: readable and seekable.</param>
    /// <returns>The headers, their bytes and those of the end record, or <see langword="null"/> when there is no directory.</returns>
    internal static ZipHeaders? ReadHeaders(Stream file)
    {
        if (ReadDirectory(file) is not { } directory)
        {
            return null;
        }

        var headers = new List<ZipHeader>();
        ReadOnlyMemory<byte> content = directory.Content;
        int at = 0;
        while (ReadLength(content.Span[at..]) is var length and > 0)
        {
            ReadOnlyMemory<byte> header = content.Slice(at, length);
            ReadOnlySpan<byte> fields = header.Span;
            (long compressed, long size, long local) = ReadPlace(fields);
            ReadOnlyMemory<byte> name = header.Slice(DirectoryHeaderLength, BinaryPrimitives.ReadUInt16LittleEndian(fields[28..]));
            headers.Add(new ZipHeader(DecodeName(name.Span), name, header[6..28], BinaryPrimitives.ReadUInt32LittleEndian(fields[16..]), compressed, size, local, new DataHashRange(directory.Start + at, length)));
            at += length;
        }

        return new ZipHeaders(headers, new DataHashRange(directory.Start, at), directory.End);
    }

    /// <summary>Finds the store.</summary>
    /// <param name="file">The archive: readable and seekable.</param>
    /// <param name="maxSize">The most bytes of a store.</param>
    /// <returns>What was found. A damaged archive has nothing.</returns>
    internal static ManifestReader.Extraction Find(Stream file, int maxSize)
    {
        if (ReadDirectory(file) is not { } directory)
        {
            return default;
        }

        ManifestReader.Extraction found = default;
        ReadOnlySpan<byte> content = directory.Content;
        int at = 0;
        while (ReadLength(content[at..]) is var length and > 0)
        {
            ReadOnlySpan<byte> header = content.Slice(at, length);
            if (IsManifest(DecodeName(header.Slice(DirectoryHeaderLength, BinaryPrimitives.ReadUInt16LittleEndian(header[28..])))))
            {
                if (found.Location != ManifestLocation.None)
                {
                    return ManifestReader.Failed(ManifestLocation.Pptx, "The package has more than one manifest store.");
                }

                found = ReadEntry(file, header, directory.Start + at, maxSize);
                if (found.Error is not null)
                {
                    return found;
                }
            }

            at += length;
        }

        return found;
    }

    private static ManifestReader.Extraction ReadEntry(Stream file, ReadOnlySpan<byte> header, long headerStart, int maxSize)
    {
        int flags = BinaryPrimitives.ReadUInt16LittleEndian(header[8..]);
        int method = BinaryPrimitives.ReadUInt16LittleEndian(header[10..]);
        uint crc = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);
        (long compressed, long size, long local) = ReadPlace(header);
        if (size > maxSize)
        {
            return ManifestReader.TooLarge(ManifestLocation.Pptx, size, maxSize);
        }

        Span<byte> start = stackalloc byte[LocalHeaderLength];
        if ((flags & 1) != 0 || method is not (0 or 8) || size < 0 || compressed < 0 || compressed > maxSize || (method == 0 && size != compressed) || local < 0 || local > file.Length - LocalHeaderLength)
        {
            return Damaged();
        }

        Read(file, local, start);
        long data = local + LocalHeaderLength + BinaryPrimitives.ReadUInt16LittleEndian(start[26..]) + BinaryPrimitives.ReadUInt16LittleEndian(start[28..]);
        uint localCrc = BinaryPrimitives.ReadUInt32LittleEndian(start[14..]);
        bool hasDescriptor = (BinaryPrimitives.ReadUInt16LittleEndian(start[6..]) & 8) != 0;
        if (!start.StartsWith("PK\u0003\u0004"u8) || data > file.Length - compressed || (localCrc != crc && !(hasDescriptor && localCrc == 0)))
        {
            return Damaged();
        }

        byte[] stored = new byte[(int)compressed];
        Read(file, data, stored);
        byte[]? store = method == 0 ? stored : Inflate(stored, (int)size);
        if (store is null || Crc32.Compute(store) != crc)
        {
            return Damaged();
        }

        // Both checksums were compared with the store, so a signature can leave them out.
        return new ManifestReader.Extraction(store, ManifestLocation.Pptx, data, compressed, null)
        {
            Checksums = [new DataHashRange(local + 14, 4), new DataHashRange(headerStart + 16, 4)],
        };
    }

    // The length of a header of the directory, or 0 when there is none.
    private static int ReadLength(ReadOnlySpan<byte> header)
    {
        if (header.Length < DirectoryHeaderLength || !header.StartsWith("PK\u0001\u0002"u8))
        {
            return 0;
        }

        int length = DirectoryHeaderLength + BinaryPrimitives.ReadUInt16LittleEndian(header[28..]) + BinaryPrimitives.ReadUInt16LittleEndian(header[30..]) + BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
        return length > header.Length ? 0 : length;
    }

    private static (long Compressed, long Size, long Local) ReadPlace(ReadOnlySpan<byte> header)
    {
        long compressed = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
        long size = BinaryPrimitives.ReadUInt32LittleEndian(header[24..]);
        long local = BinaryPrimitives.ReadUInt32LittleEndian(header[42..]);
        if (compressed == uint.MaxValue || size == uint.MaxValue || local == uint.MaxValue)
        {
            ReadZip64(header.Slice(DirectoryHeaderLength + BinaryPrimitives.ReadUInt16LittleEndian(header[28..]), BinaryPrimitives.ReadUInt16LittleEndian(header[30..])), ref size, ref compressed, ref local);
        }

        return (compressed, size, local);
    }

    // Every byte string gives another name, also one that is no UTF-8.
    private static string DecodeName(ReadOnlySpan<byte> name)
    {
        return (Utf8.IsValid(name) ? Encoding.UTF8 : Encoding.Latin1).GetString(name);
    }

    private static ManifestReader.Extraction Damaged()
    {
        return ManifestReader.Failed(ManifestLocation.Pptx, "The entry of the manifest in the package is damaged.");
    }

    // The fields that do not fit into the header follow in this order, each only when it is needed (PKWARE APPNOTE 4.5.3).
    private static void ReadZip64(ReadOnlySpan<byte> extra, ref long size, ref long compressed, ref long local)
    {
        while (extra.Length >= 4)
        {
            int length = BinaryPrimitives.ReadUInt16LittleEndian(extra[2..]);
            if (length > extra.Length - 4)
            {
                return;
            }

            if (BinaryPrimitives.ReadUInt16LittleEndian(extra) == 1)
            {
                ReadOnlySpan<byte> fields = extra.Slice(4, length);
                Take(ref fields, ref size);
                Take(ref fields, ref compressed);
                Take(ref fields, ref local);
                return;
            }

            extra = extra[(4 + length)..];
        }

        static void Take(ref ReadOnlySpan<byte> fields, ref long value)
        {
            if (value == uint.MaxValue && fields.Length >= 8)
            {
                value = BinaryPrimitives.ReadInt64LittleEndian(fields);
                fields = fields[8..];
            }
        }
    }

    private static byte[]? Inflate(byte[] stored, int size)
    {
        byte[] store = new byte[size];
        try
        {
            using var inflater = new DeflateStream(new MemoryStream(stored, writable: false), CompressionMode.Decompress);
            return inflater.ReadAtLeast(store, size, throwOnEndOfStream: false) == size && inflater.ReadByte() < 0 ? store : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    // The end record is the last thing of the archive, behind it only its comment.
    private static (byte[] Content, long Start, DataHashRange End)? ReadDirectory(Stream file)
    {
        byte[] tail = new byte[(int)Math.Min(file.Length, EndRecordLength + ushort.MaxValue)];
        long tailStart = file.Length - tail.Length;
        Read(file, tailStart, tail);
        for (int i = tail.Length - EndRecordLength; i >= 0; i--)
        {
            ReadOnlySpan<byte> record = tail.AsSpan(i);
            if (!record.StartsWith("PK\u0005\u0006"u8) || BinaryPrimitives.ReadUInt16LittleEndian(record[20..]) != record.Length - EndRecordLength)
            {
                continue;
            }

            long length = BinaryPrimitives.ReadUInt32LittleEndian(record[12..]);
            long start = BinaryPrimitives.ReadUInt32LittleEndian(record[16..]);
            if (length == uint.MaxValue || start == uint.MaxValue || BinaryPrimitives.ReadUInt16LittleEndian(record[10..]) == ushort.MaxValue)
            {
                ReadZip64End(file, tailStart + i, ref length, ref start);
            }

            if (length > MaxDirectoryLength || length < 0 || start < 0 || start > file.Length - length)
            {
                return null;
            }

            byte[] content = new byte[(int)length];
            Read(file, start, content);
            return (content, start, new DataHashRange(tailStart + i, record.Length));
        }

        return null;
    }

    private static void ReadZip64End(Stream file, long endRecord, ref long length, ref long start)
    {
        const int LocatorLength = 20;
        const int RecordLength = 56;
        Span<byte> buffer = stackalloc byte[RecordLength];
        if (endRecord < LocatorLength)
        {
            return;
        }

        Read(file, endRecord - LocatorLength, buffer[..LocatorLength]);
        long record = BinaryPrimitives.ReadInt64LittleEndian(buffer[8..]);
        if (!buffer.StartsWith("PK\u0006\u0007"u8) || record < 0 || record > file.Length - RecordLength)
        {
            return;
        }

        Read(file, record, buffer);
        if (buffer.StartsWith("PK\u0006\u0006"u8))
        {
            length = BinaryPrimitives.ReadInt64LittleEndian(buffer[40..]);
            start = BinaryPrimitives.ReadInt64LittleEndian(buffer[48..]);
        }
    }

    /// <summary>Reads some bytes of a file.</summary>
    internal static void Read(Stream file, long position, Span<byte> buffer)
    {
        file.Position = position;
        file.ReadExactly(buffer);
    }
}

/// <summary>The central directory of an archive.</summary>
/// <param name="Headers">Its headers.</param>
/// <param name="Directory">The bytes of the headers.</param>
/// <param name="End">The bytes of the end record with its comment.</param>
internal readonly record struct ZipHeaders(IReadOnlyList<ZipHeader> Headers, DataHashRange Directory, DataHashRange End);

/// <summary>A header of the central directory.</summary>
/// <param name="Name">The name of the entry.</param>
/// <param name="RawName">Its bytes.</param>
/// <param name="Fields">The fields that the local header repeats in the same order: from the version that is needed to the size of the content.</param>
/// <param name="Crc">The CRC-32 of the content.</param>
/// <param name="Compressed">The number of bytes in the archive.</param>
/// <param name="Size">The size of the content.</param>
/// <param name="Local">Where the local header is.</param>
/// <param name="Range">The bytes of the header.</param>
internal readonly record struct ZipHeader(string Name, ReadOnlyMemory<byte> RawName, ReadOnlyMemory<byte> Fields, uint Crc, long Compressed, long Size, long Local, DataHashRange Range);
