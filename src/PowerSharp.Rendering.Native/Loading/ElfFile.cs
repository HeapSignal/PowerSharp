// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;

namespace PowerSharp.Rendering.Native.Loading;

/// <summary>
/// Finds an ELF library that is cut off, such as half of a download. The loader of Linux maps the segments that the header names without a look at the length of the file, and touching a page behind
/// its end kills the process (SIGBUS), so nothing could fall back to the managed backend (NFR-NFR-156). The loaders of the other systems refuse such a file themselves.
/// </summary>
internal static class ElfFile
{
    private const int HeaderBytes = 64;
    private const int LoadSegment = 1;

    /// <summary>Tells whether the file at a path is an ELF file that is shorter than its loaded segments need.</summary>
    /// <param name="path">The path. A name without a folder is searched for by the system and is not looked at.</param>
    /// <returns><see langword="true"/> when the file is an ELF file and cut off; <see langword="false"/> for every other file and for none.</returns>
    internal static bool IsCutOff(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
        {
            return false;
        }

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return IsCutOff(stream);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The system's loader says what is wrong with it.
            return false;
        }
    }

    /// <summary>Tells whether a stream holds an ELF file that is shorter than its loaded segments need.</summary>
    /// <param name="stream">A stream that can seek, at its start.</param>
    /// <returns><see langword="true"/> when it is an ELF file and cut off.</returns>
    internal static bool IsCutOff(Stream stream)
    {
        Span<byte> header = stackalloc byte[HeaderBytes];
        int read = stream.ReadAtLeast(header, HeaderBytes, throwOnEndOfStream: false);
        if (read < 4 || !header[..4].SequenceEqual("\u007fELF"u8))
        {
            return false;
        }

        bool wide = header[4] == 2;
        bool bigEndian = header[5] == 2;
        if (read < (wide ? HeaderBytes : 52))
        {
            return true;
        }

        // ELF header: e_phoff, e_phentsize and e_phnum; the fields of an address or an offset have the width of the class.
        long length = stream.Length;
        ulong table = wide ? U64(header[32..], bigEndian) : U32(header[28..], bigEndian);
        int entryBytes = U16(header[(wide ? 54 : 42)..], bigEndian);
        int entries = U16(header[(wide ? 56 : 44)..], bigEndian);
        if (entryBytes < (wide ? 56 : 32))
        {
            // Not a table of segments; the system's loader refuses it.
            return false;
        }

        if (!Fits(table, (ulong)entryBytes * (ulong)entries, length))
        {
            return true;
        }

        Span<byte> entry = stackalloc byte[56];
        entry = entry[..(wide ? 56 : 32)];
        for (int i = 0; i < entries; i++)
        {
            stream.Position = (long)table + ((long)i * entryBytes);
            stream.ReadExactly(entry);
            if (U32(entry, bigEndian) != LoadSegment)
            {
                continue;
            }

            // p_offset and p_filesz.
            ulong offset = wide ? U64(entry[8..], bigEndian) : U32(entry[4..], bigEndian);
            ulong bytes = wide ? U64(entry[32..], bigEndian) : U32(entry[16..], bigEndian);
            if (!Fits(offset, bytes, length))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Fits(ulong offset, ulong bytes, long length)
    {
        return offset <= (ulong)length && bytes <= (ulong)length - offset;
    }

    private static ushort U16(ReadOnlySpan<byte> data, bool bigEndian)
    {
        return bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(data) : BinaryPrimitives.ReadUInt16LittleEndian(data);
    }

    private static uint U32(ReadOnlySpan<byte> data, bool bigEndian)
    {
        return bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(data) : BinaryPrimitives.ReadUInt32LittleEndian(data);
    }

    private static ulong U64(ReadOnlySpan<byte> data, bool bigEndian)
    {
        return bigEndian ? BinaryPrimitives.ReadUInt64BigEndian(data) : BinaryPrimitives.ReadUInt64LittleEndian(data);
    }
}
