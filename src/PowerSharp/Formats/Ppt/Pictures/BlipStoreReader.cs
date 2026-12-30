// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Pictures;

/// <summary>An entry of the BLIP store (<c>OfficeArtFBSE</c>, [MS-ODRAW] 2.2.32, FR-PPT-170).</summary>
/// <param name="offset">The offset of the record in the document stream.</param>
/// <param name="windowsType">The type for Windows (<c>btWin32</c>).</param>
/// <param name="macintoshType">The type for the Macintosh (<c>btMacOS</c>).</param>
/// <param name="uid">The identifier of the pixels (<c>rgbUid</c>); not used to compare pictures.</param>
/// <param name="tag">The <c>tag</c>.</param>
/// <param name="size">The size of the blip in the stream (<c>size</c>).</param>
/// <param name="referenceCount">The number of references that the file states (<c>cRef</c>); the writer counts anew.</param>
/// <param name="delayOffset">The offset in the delay stream (<c>foDelay</c>).</param>
/// <param name="name">The name of the blip, or <see langword="null"/>.</param>
/// <param name="embedded">The blip inside the entry, or <see langword="null"/>.</param>
internal sealed class BlipEntry(
    long offset,
    byte windowsType,
    byte macintoshType,
    Guid uid,
    ushort tag,
    uint size,
    uint referenceCount,
    uint delayOffset,
    string? name,
    RecordEntry? embedded)
{
    public long Offset { get; } = offset;

    public byte WindowsType { get; } = windowsType;

    public byte MacintoshType { get; } = macintoshType;

    public Guid Uid { get; } = uid;

    public ushort Tag { get; } = tag;

    public uint Size { get; } = size;

    public uint ReferenceCount { get; } = referenceCount;

    public uint DelayOffset { get; } = delayOffset;

    public string? Name { get; } = name;

    public RecordEntry? Embedded { get; } = embedded;

    /// <summary>The size of the fixed part of the entry.</summary>
    internal const int FixedSize = 36;

    /// <summary>The <c>foDelay</c> of an entry without a blip.</summary>
    internal const uint NoDelayOffset = 0xFFFFFFFF;
}

/// <summary>What the blips of a presentation are read from and into.</summary>
/// <param name="Presentation">The presentation that receives the images.</param>
/// <param name="Reporter">The reporter of the load operation.</param>
/// <param name="Limits">The limits.</param>
/// <param name="OpenPictures">Opens the <c>Pictures</c> stream, or gives <see langword="null"/> when the file has none.</param>
/// <param name="Report">Receives the features that the model has no place for, or <see langword="null"/>.</param>
/// <param name="Kept">Reads the <c>Pictures</c> stream after the load, or <see langword="null"/> to copy the pictures into the blob store.</param>
internal sealed record BlipSources(
    Presentation Presentation,
    DiagnosticsReporter Reporter,
    PptLimits Limits,
    Func<Stream?> OpenPictures,
    PptLoadReportBuilder? Report = null,
    PptPictureSource? Kept = null);

/// <summary>
/// The BLIP store of a document: its entries, and the images that shapes, fills, lines and bullets refer to by the index of an entry, from 1. A
/// blip is read when something refers to it, once (FR-PPT-170 to FR-PPT-177).
/// </summary>
internal sealed class BlipStoreReader
{
    /// <summary>The name of the delay stream.</summary>
    internal const string PicturesName = "Pictures";

    private const int UidSize = 16;

    private readonly RecordReader? _reader;
    private readonly BlipSources _sources;
    private readonly IReadOnlyList<BlipEntry> _entries;
    private readonly Dictionary<uint, ImageReference?> _images = [];
    private readonly Dictionary<uint, ulong?> _patterns = [];

    private BlipStoreReader(RecordReader? reader, BlipSources sources, IReadOnlyList<BlipEntry> entries)
    {
        _reader = reader;
        _sources = sources;
        _entries = entries;
    }

    /// <summary>The entries in the order of the file.</summary>
    internal IReadOnlyList<BlipEntry> Entries => _entries;

    /// <summary>Reads the entries of a BLIP store.</summary>
    /// <param name="reader">The reader of the document stream.</param>
    /// <param name="container">The <c>OfficeArtBStoreContainer</c>, or <see langword="null"/> when the document has none.</param>
    /// <param name="sources">Where the blips come from and go to.</param>
    /// <returns>The store.</returns>
    /// <exception cref="ResourceLimitExceededException">The store has more entries than <c>MaxBlipEntries</c>.</exception>
    internal static BlipStoreReader Read(RecordReader? reader, RecordEntry? container, BlipSources sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var entries = new List<BlipEntry>();
        if (reader is not null && container is RecordEntry store)
        {
            foreach (RecordEntry record in reader.Children(store))
            {
                PptLimits.Require(sources.Reporter, PptLimits.BlipEntriesId, sources.Limits.MaxBlipEntries, entries.Count + 1);
                entries.Add(ReadEntry(reader, record));
            }
        }

        return new BlipStoreReader(reader, sources, entries);
    }

    /// <summary>Gets the number of entries.</summary>
    internal int Count => _entries.Count;

    /// <summary>Gets the images that the shapes have asked for so far, by their indexes from 1.</summary>
    internal IReadOnlyDictionary<uint, ImageReference?> Images => _images;

    /// <summary>Gets the pattern masks that the shapes have asked for so far, by their indexes from 1.</summary>
    internal IReadOnlyDictionary<uint, ulong?> Patterns => _patterns;

    /// <summary>Gets the identifier of a picture, which PowerPoint keeps from the file that the picture came from.</summary>
    /// <param name="index">The index from 1.</param>
    /// <returns>The identifier, or an empty one.</returns>
    internal Guid GetId(uint index)
    {
        return index == 0 || index > (uint)_entries.Count ? Guid.Empty : _entries[(int)index - 1].Uid;
    }

    /// <summary>Gets the image of an entry.</summary>
    /// <param name="index">The index from 1, as <c>pib</c>, <c>fillBlip</c> and <c>lineFillBlip</c> hold it.</param>
    /// <returns>The image; <see langword="null"/> when the entry or its blip is missing or not readable, which is reported with PS2209.</returns>
    internal ImageReference? GetImage(uint index)
    {
        if (_images.TryGetValue(index, out ImageReference? known))
        {
            return known;
        }

        ImageReference? image = null;
        if (TryOpen(index, out OpenBlip blip))
        {
            using (blip.Content)
            {
                image = Register(blip);
            }
        }

        if (image is null)
        {
            ReportMissing(index);
        }

        // An index of a hostile file can be anything, but every one costs a shape that carries it.
        _images.Add(index, image);
        return image;
    }

    /// <summary>Gets the mask of an entry that holds the bitmap of a pattern fill.</summary>
    /// <param name="index">The index from 1.</param>
    /// <param name="mask">The mask as <see cref="PatternBitmap"/> reads it.</param>
    /// <returns><see langword="false"/> when the entry is missing or no 8 × 8 bitmap in black and white.</returns>
    internal bool TryGetPattern(uint index, out ulong mask)
    {
        if (!_patterns.TryGetValue(index, out ulong? known))
        {
            if (TryOpen(index, out OpenBlip blip))
            {
                using (blip.Content)
                {
                    known = ReadPattern(blip);
                }
            }

            _patterns.Add(index, known);
        }

        mask = known ?? 0;
        return known is not null;
    }

    /// <summary>Reads a blip that is not in the store, for example the picture of a bullet.</summary>
    /// <param name="reader">The reader of the record.</param>
    /// <param name="record">The blip, or an entry of the kind that the store has.</param>
    /// <returns>The image; <see langword="null"/> when the blip is not readable, which is reported with PS2209.</returns>
    internal ImageReference? ReadBlip(RecordReader reader, in RecordEntry record)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (TryOpen(reader, ReadEntry(reader, record), out OpenBlip blip))
        {
            using (blip.Content)
            {
                if (Register(blip) is { } image)
                {
                    return image;
                }
            }
        }

        DocumentReports.Report(_sources.Reporter, DiagnosticDescriptors.MissingOrUnreadableBlip, record.Offset, "blip");
        return null;
    }

    private static BlipEntry ReadEntry(RecordReader reader, in RecordEntry record)
    {
        // The store may hold a blip without the entry around it ([MS-ODRAW] 2.2.22).
        if (IsBlip((RecordType)record.Header.Type))
        {
            return new BlipEntry(record.Offset, 0, 0, default, 0, 0, 0, BlipEntry.NoDelayOffset, null, record);
        }

        if (record.Header.Type != (ushort)RecordType.OfficeArtFBSE || !reader.TryGetBody(record, BlipEntry.FixedSize, out ReadOnlySequence<byte> body))
        {
            return new BlipEntry(record.Offset, 0, 0, default, 0, 0, 0, BlipEntry.NoDelayOffset, null, null);
        }

        Span<byte> bytes = stackalloc byte[BlipEntry.FixedSize];
        body.Slice(0, BlipEntry.FixedSize).CopyTo(bytes);
        int nameLength = (int)Math.Min(bytes[33], body.Length - BlipEntry.FixedSize);
        string? name = null;
        if (nameLength >= 2)
        {
            name = Encoding.Unicode.GetString(body.Slice(BlipEntry.FixedSize, nameLength & ~1).ToArray()).TrimEnd('\0');
        }

        RecordEntry? embedded = null;
        long rest = record.BodyOffset + BlipEntry.FixedSize + nameLength;
        if (record.EndOffset - rest > RecordHeader.Size)
        {
            foreach (RecordEntry child in reader.Walk(rest, record.EndOffset))
            {
                embedded = IsBlip((RecordType)child.Header.Type) ? child : null;
                break;
            }
        }

        return new BlipEntry(
            record.Offset,
            bytes[0],
            bytes[1],
            new Guid(bytes.Slice(2, UidSize)),
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[18..]),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[20..]),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[24..]),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[28..]),
            string.IsNullOrEmpty(name) ? null : name,
            embedded);
    }

    private static bool IsBlip(RecordType type)
    {
        return type is RecordType.OfficeArtBlipEMF
            or RecordType.OfficeArtBlipWMF
            or RecordType.OfficeArtBlipPICT
            or RecordType.OfficeArtBlipJPEG
            or RecordType.OfficeArtBlipPNG
            or RecordType.OfficeArtBlipDIB
            or RecordType.OfficeArtBlipTIFF
            or CmykJpeg;
    }

    // The second type of a JPEG blip, for colors in CMYK ([MS-ODRAW] 2.2.23).
    private const RecordType CmykJpeg = (RecordType)0xF02A;

    private static bool IsMetafile(RecordType type)
    {
        return type is RecordType.OfficeArtBlipEMF or RecordType.OfficeArtBlipWMF or RecordType.OfficeArtBlipPICT;
    }

    // The values of recInstance that mean two identifiers ([MS-ODRAW] 2.2.24 to 2.2.30) are the odd ones.
    private static int GetUidLength(RecordHeader header)
    {
        return (header.Instance & 1) == 0 ? UidSize : 2 * UidSize;
    }

    private bool TryOpen(uint index, out OpenBlip blip)
    {
        blip = default;
        if (index == 0 || index > (uint)_entries.Count)
        {
            return false;
        }

        return TryOpen(_reader!, _entries[(int)index - 1], out blip);
    }

    private bool TryOpen(RecordReader reader, BlipEntry entry, out OpenBlip blip)
    {
        if (entry.Embedded is RecordEntry embedded)
        {
            return TryOpen(reader, embedded, out blip);
        }

        blip = default;
        return entry.DelayOffset != BlipEntry.NoDelayOffset && TryOpenDelayed(entry.DelayOffset, out blip);
    }

    private static bool TryOpen(RecordReader reader, in RecordEntry record, out OpenBlip blip)
    {
        blip = default;
        if (!IsBlip((RecordType)record.Header.Type) || record.IsClamped)
        {
            return false;
        }

        blip = new OpenBlip(record.Header, new MemoryStream(reader.Body(record).ToArray(), false), record.BodyLength, new DiagnosticLocation(RecordReader.DefaultPartName, record.Offset));
        return true;
    }

    private bool TryOpenDelayed(uint offset, out OpenBlip blip)
    {
        blip = default;
        Stream? pictures = _sources.OpenPictures();
        if (pictures is null)
        {
            return false;
        }

        bool isOpen = false;
        try
        {
            if (offset > pictures.Length - RecordHeader.Size)
            {
                return false;
            }

            Span<byte> bytes = stackalloc byte[RecordHeader.Size];
            pictures.Position = offset;
            pictures.ReadExactly(bytes);
            if (!RecordHeader.TryRead(bytes, out RecordHeader header) || !IsBlip((RecordType)header.Type) || header.Version != 0 || header.Length > pictures.Length - pictures.Position)
            {
                return false;
            }

            blip = new OpenBlip(header, new StreamPart(pictures, header.Length), header.Length, new DiagnosticLocation(PicturesName, offset)) { Start = pictures.Position };
            isOpen = true;
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            return false;
        }
        finally
        {
            if (!isOpen)
            {
                pictures.Dispose();
            }
        }
    }

    private ImageReference? Register(in OpenBlip blip)
    {
        try
        {
            var type = (RecordType)blip.Header.Type;
            return IsMetafile(type) ? RegisterMetafile(blip, type) : RegisterBitmap(blip, type);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            return null;
        }
    }

    private ImageReference? RegisterMetafile(in OpenBlip blip, RecordType type)
    {
        int uids = GetUidLength(blip.Header);
        if (blip.Length < uids + MetafileHeader.Size)
        {
            return null;
        }

        Span<byte> bytes = stackalloc byte[(2 * UidSize) + MetafileHeader.Size];
        bytes = bytes[..(uids + MetafileHeader.Size)];
        blip.Content.ReadExactly(bytes);
        ReadOnlySpan<byte> headerBytes = bytes[uids..];
        var header = MetafileHeader.Read(headerBytes);
        if (type == RecordType.OfficeArtBlipPICT)
        {
            return RegisterPict(blip, headerBytes, bytes.Length);
        }

        string contentType = type == RecordType.OfficeArtBlipEMF ? "image/x-emf" : "image/x-wmf";
        long length = Math.Min(header.StoredSize, blip.Length - bytes.Length);
        if (header.StoredSize == 0 || blip.Length == bytes.Length)
        {
            return null;
        }

        byte[] placeable = type == RecordType.OfficeArtBlipWMF ? header.CreatePlaceableHeader() : [];
        if (header.Compression == MetafileCompression.None)
        {
            BlobId plain = Store(blip, placeable, bytes.Length, length);
            _ = _sources.Presentation.Images.RegisterLoaded(plain, contentType);
            return new ImageReference(plain, contentType);
        }

        BlobId id = Store(blip, [], bytes.Length, length);
        var deferred = new MetafileBlip(_sources.Presentation.Blobs, id, header, _sources.Limits, _sources.Reporter, blip.Location, placeable).ToDeferredImage();
        _ = _sources.Presentation.Images.RegisterLoaded(deferred, contentType);
        return new ImageReference(deferred, contentType, null);
    }

    // The model has no reader for QuickDraw pictures; the bytes stay as they are, with the header that tells how to read them (FR-PPT-175).
    private ImageReference RegisterPict(in OpenBlip blip, ReadOnlySpan<byte> header, int skipped)
    {
        BlobId id = Store(blip, header.ToArray(), skipped, blip.Length - skipped);
        const string ContentType = "image/x-pict";
        _ = _sources.Presentation.Images.RegisterLoaded(id, ContentType);
        if (_sources.Reporter.IsEnabled(DiagnosticDescriptors.PICTPictureKeptWithoutDecoding))
        {
            _sources.Reporter.Report(DiagnosticDescriptors.PICTPictureKeptWithoutDecoding, blip.Location, default, "pict@" + blip.Location.ByteOffset?.ToString(CultureInfo.InvariantCulture));
        }

        _sources.Report?.PictPicture(null);
        return new ImageReference(id, ContentType);
    }

    private ImageReference? RegisterBitmap(in OpenBlip blip, RecordType type)
    {
        // One byte (tag) stands between the identifiers and the image.
        int skipped = GetUidLength(blip.Header) + 1;
        if (blip.Length <= skipped)
        {
            return null;
        }

        Span<byte> uids = stackalloc byte[(2 * UidSize) + 1];
        blip.Content.ReadExactly(uids[..skipped]);
        BlobId id;
        string contentType;
        if (type == RecordType.OfficeArtBlipDIB)
        {
            long length = blip.Length - skipped;
            int read = (int)Math.Min(BitmapBlip.PrefixSize, length);
            byte[] prefix = new byte[BitmapBlip.FileHeaderSize + read];
            blip.Content.ReadExactly(prefix.AsSpan(BitmapBlip.FileHeaderSize));
            if (!BitmapBlip.TryCreateFileHeader(prefix.AsSpan(BitmapBlip.FileHeaderSize), length, prefix))
            {
                return null;
            }

            id = Store(blip, prefix, skipped + read, length - read);
            contentType = "image/bmp";
        }
        else
        {
            id = Store(blip, [], skipped, blip.Length - skipped);
            contentType = type switch
            {
                RecordType.OfficeArtBlipPNG => "image/png",
                RecordType.OfficeArtBlipTIFF => "image/tiff",
                _ => "image/jpeg",
            };
        }

        _ = _sources.Presentation.Images.RegisterLoaded(id, contentType);
        return new ImageReference(id, contentType);
    }

    // Registers the next bytes of a blip as a file: where the source can be read after the load they stay there, otherwise they are copied.
    private BlobId Store(in OpenBlip blip, byte[] prefix, int skipped, long length)
    {
        BlobStore blobs = _sources.Presentation.Blobs;
        using var content = new PrefixedStream(prefix, new StreamPart(blip.Content, length));
        return blip.Start is { } start && _sources.Kept is { } kept ? kept.Add(blobs, content, prefix, start + skipped, length) : blobs.Add(content);
    }

    private static ulong? ReadPattern(in OpenBlip blip)
    {
        var type = (RecordType)blip.Header.Type;
        int skipped = GetUidLength(blip.Header) + 1;
        if (type is not (RecordType.OfficeArtBlipPNG or RecordType.OfficeArtBlipDIB) || blip.Length <= skipped || blip.Length - skipped > PatternBitmap.MaxBytes)
        {
            return null;
        }

        try
        {
            byte[] bytes = new byte[(int)blip.Length];
            blip.Content.ReadExactly(bytes);
            ReadOnlySpan<byte> image = bytes.AsSpan(skipped);
            return (type == RecordType.OfficeArtBlipPNG ? PatternBitmap.TryReadPng(image, out ulong mask) : PatternBitmap.TryReadDib(image, out mask)) ? mask : null;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            return null;
        }
    }

    private void ReportMissing(uint index)
    {
        if (_sources.Reporter.IsEnabled(DiagnosticDescriptors.MissingOrUnreadableBlip))
        {
            var location = new DiagnosticLocation(RecordReader.DefaultPartName, RecordPath: string.Create(CultureInfo.InvariantCulture, $"OfficeArtBStoreContainer/rgfb[{index}]"));
            _sources.Reporter.Report(DiagnosticDescriptors.MissingOrUnreadableBlip, location, default, index.ToString(CultureInfo.InvariantCulture));
        }
    }

    private readonly record struct OpenBlip(RecordHeader Header, Stream Content, long Length, DiagnosticLocation Location)
    {
        /// <summary>Gets the offset of the content in the <c>Pictures</c> stream, or <see langword="null"/> for a blip of the document stream.</summary>
        public long? Start { get; init; }
    }
}
