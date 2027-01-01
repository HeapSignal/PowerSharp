// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Pictures;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Collects the properties of a shape and writes them as property tables ([MS-ODRAW] 2.2.9 and 2.3, FR-PPT-323): sorted by identifier, Booleans with the bits that say which ones count, and
/// complex data behind the table.
/// </summary>
/// <remarks>
/// PowerPoint writes nearly everything to the primary table and never writes a secondary one. The tertiary table has the properties that came after PowerPoint 97, also single bits of a
/// Boolean group (measured on the decks of the corpus).
/// </remarks>
internal sealed class OfficeArtPropertyWriter
{
    private const ushort IdMask = 0x3FFF;
    private const ushort BlipFlag = 0x4000;
    private const ushort ComplexFlag = 0x8000;
    private const byte TableVersion = 3;

    // The Boolean properties of a set are its last property, and each set has 64 ([MS-ODRAW] 2.3).
    private const ushort SetMask = 0x3F;

    private readonly SortedDictionary<ushort, Entry> _entries = [];

    // A shape that nobody has changed keeps the softness of its shadow in the table where the file had it.
    private bool _hasSoftnessInPrimary;

    /// <summary>Gets the number of properties, a Boolean group counting as one.</summary>
    internal int Count => _entries.Count;

    /// <summary>Gets whether a property is set.</summary>
    /// <param name="id">The property.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal bool Has(ushort id)
    {
        return _entries.ContainsKey(id);
    }

    /// <summary>Sets a number.</summary>
    /// <param name="id">The property.</param>
    /// <param name="value">The number.</param>
    internal void Set(ushort id, uint value)
    {
        _entries[id] = new Entry(id, value, null);
    }

    /// <summary>Sets a signed number.</summary>
    /// <param name="id">The property.</param>
    /// <param name="value">The number.</param>
    internal void Set(ushort id, int value)
    {
        Set(id, unchecked((uint)value));
    }

    /// <summary>Sets a signed number that differs from its default.</summary>
    /// <param name="id">The property.</param>
    /// <param name="value">The number.</param>
    /// <param name="standard">The default, which is not written.</param>
    internal void Set(ushort id, int value, int standard)
    {
        if (value != standard)
        {
            Set(id, value);
        }
    }

    /// <summary>Sets the reference to a picture of the store.</summary>
    /// <param name="id">The property.</param>
    /// <param name="index">The index of the picture, from 1.</param>
    internal void SetBlip(ushort id, uint index)
    {
        _entries[id] = new Entry((ushort)(id | BlipFlag), index, null);
    }

    /// <summary>Sets a text, which gets a NUL at its end.</summary>
    /// <param name="id">The property.</param>
    /// <param name="value">The text; it ends at a NUL of its own.</param>
    internal void SetString(ushort id, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        int end = value.IndexOf('\0', StringComparison.Ordinal);
        string text = end < 0 ? value : value[..end];
        byte[] data = new byte[checked((text.Length + 1) * sizeof(char))];
        _ = Encoding.Unicode.GetBytes(text, data);
        SetData(id, data);
    }

    /// <summary>Sets a complex property to data that has a form of its own.</summary>
    /// <param name="id">The property.</param>
    /// <param name="data">The data.</param>
    internal void SetComplex(ushort id, ReadOnlyMemory<byte> data)
    {
        SetData(id, data.ToArray());
    }

    /// <summary>Gets the data of a complex property.</summary>
    /// <param name="id">The property.</param>
    /// <returns>The data, or <see langword="null"/> for a property that is not there or has none.</returns>
    internal ReadOnlyMemory<byte>? GetComplex(ushort id)
    {
        return _entries.TryGetValue(id, out Entry entry) && entry.Data is { } data ? new ReadOnlyMemory<byte>(data) : default(ReadOnlyMemory<byte>?);
    }

    /// <summary>Sets an array (<c>IMsoArray</c>, [MS-ODRAW] 2.2.51).</summary>
    /// <param name="id">The property.</param>
    /// <param name="elementSize">The size of an element in bytes.</param>
    /// <param name="elements">The elements.</param>
    internal void SetArray(ushort id, int elementSize, ReadOnlySpan<byte> elements)
    {
        ushort count = checked((ushort)(elements.Length / elementSize));
        byte[] data = new byte[OfficeArtProperties.ArrayHeaderSize + elements.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(data, count);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(2), count);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(4), (ushort)elementSize);
        elements.CopyTo(data.AsSpan(OfficeArtProperties.ArrayHeaderSize));
        SetData(id, data);
    }

    /// <summary>Sets one Boolean of a group and the bit that says that it counts.</summary>
    /// <param name="group">The property with the Booleans of the set.</param>
    /// <param name="bit">The number of the Boolean, from 0 for the lowest bit.</param>
    /// <param name="value">The Boolean.</param>
    internal void SetBoolean(ushort group, int bit, bool value)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)bit, 15u);
        uint use = 0x1_0000u << bit;
        uint on = value ? 1u << bit : 0;
        uint before = _entries.TryGetValue(group, out Entry entry) ? entry.Value : 0;
        Set(group, (before & ~(use | (1u << bit))) | use | on);
    }

    /// <summary>
    /// Adds the properties that a load kept because the model has no place for them (FR-PPT-154). What the model says stays, for Booleans bit by bit.
    /// </summary>
    /// <param name="table">The property table with its header, as <c>OfficeArtProperties.EncodeUnmapped</c> makes it.</param>
    /// <param name="isWanted">Whether a property still fits the shape.</param>
    /// <param name="keepsPictures">Whether the indexes of pictures are those of this save, and not of the file that was read.</param>
    internal void AddPreserved(ReadOnlySpan<byte> table, Func<ushort, bool> isWanted, bool keepsPictures = false)
    {
        ArgumentNullException.ThrowIfNull(isWanted);
        if (!PreservedRecords.IsWholeRecord(table) || PreservedRecords.GetType(table) != RecordType.OfficeArtFOPT)
        {
            return;
        }

        ReadOnlySpan<byte> body = table[RecordHeader.Size..];
        int count = Math.Min(BinaryPrimitives.ReadUInt16LittleEndian(table) >> 4, body.Length / OfficeArtProperties.EntrySize);
        int position = count * OfficeArtProperties.EntrySize;
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> source = body[(i * OfficeArtProperties.EntrySize)..];
            ushort raw = BinaryPrimitives.ReadUInt16LittleEndian(source);
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(source[2..]);
            byte[]? data = null;
            if ((raw & ComplexFlag) != 0)
            {
                int length = (int)Math.Min(value, (uint)(body.Length - position));
                data = body.Slice(position, length).ToArray();
                position += length;
            }

            ushort id = (ushort)(raw & IdMask);
            if ((raw & BlipFlag) != 0 && data is null && !keepsPictures)
            {
                // The index of a picture of the file that was read.
                continue;
            }

            if (!isWanted(id))
            {
                continue;
            }

            if ((id & SetMask) != SetMask || data is not null)
            {
                _ = _entries.TryAdd(id, new Entry(raw, data is null ? value : (uint)data.Length, data));
                continue;
            }

            uint own = _entries.TryGetValue(id, out Entry known) ? known.Value : 0;
            uint free = (value >> 16) & ~(own >> 16) & 0xFFFF;
            if (free != 0)
            {
                Set(id, own | (free << 16) | (value & free));
            }
        }
    }

    /// <summary>Makes the properties that a shape had in the file that was read, with the numbers that this save gives.</summary>
    /// <param name="records">What the binary shape said.</param>
    /// <param name="masterId">The identifier of the shape of the master that the shape follows, or 0.</param>
    /// <param name="objectId">The identifier of the external object of the shape, or 0.</param>
    /// <param name="addPicture">Adds a picture to the store, with its index in the file that was read.</param>
    /// <param name="keepsMaster">Tells whether the identifier of a master shape that the shape had, and that is not <paramref name="masterId"/>, stays; <see langword="null"/> when none does.</param>
    /// <returns>The properties, or <see langword="null"/> when they name something that this save does not have.</returns>
    internal static OfficeArtPropertyWriter? Create(PptShapeRecords records, uint masterId, uint objectId, Func<ImageReference, uint, uint> addPicture, Func<uint, bool>? keepsMaster = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(addPicture);
        byte[] table = [.. records.Properties];
        foreach ((int offset, uint source, ImageReference picture) in records.Pictures)
        {
            uint index = addPicture(picture, source);
            if (index == 0)
            {
                return null;
            }

            BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(offset), index);
        }

        var properties = new OfficeArtPropertyWriter { _hasSoftnessInPrimary = records.HasSoftnessInPrimary };
        properties.AddPreserved(table, static _ => true, keepsPictures: true);
        foreach ((ushort id, uint value) in (ReadOnlySpan<(ushort, uint)>)[(PropertyIds.MasterShape, masterId), (PropertyIds.PictureId, objectId)])
        {
            if (properties.Has(id))
            {
                if (id == PropertyIds.MasterShape && keepsMaster is not null && properties._entries[id].Value is var known && known != value && keepsMaster(known))
                {
                    continue;
                }

                if (value == 0)
                {
                    return null;
                }

                properties.Set(id, value);
            }
        }

        return properties;
    }

    /// <summary>Writes the primary table, also an empty one, and the tertiary table when it has properties.</summary>
    /// <param name="writer">The writer, in the container of the shape.</param>
    internal void Write(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        var primary = new List<Entry>(_entries.Count);
        var tertiary = new List<Entry>();
        foreach ((ushort id, Entry entry) in _entries)
        {
            uint late = id == PropertyIds.ShadowSoftness && _hasSoftnessInPrimary ? 0 : GetTertiaryBits(id);
            if (late == 0)
            {
                primary.Add(entry);
                continue;
            }

            uint mask = late | (late << 16);
            if ((entry.Value & ~mask & 0xFFFF_0000) != 0)
            {
                primary.Add(entry with { Value = entry.Value & ~mask });
            }

            if (late == 0xFFFF || (entry.Value & mask & 0xFFFF_0000) != 0)
            {
                tertiary.Add(late == 0xFFFF ? entry : entry with { Value = entry.Value & mask });
            }
        }

        WriteTable(writer, RecordType.OfficeArtFOPT, primary);
        if (tertiary.Count > 0)
        {
            WriteTable(writer, RecordType.OfficeArtTertiaryFOPT, tertiary);
        }
    }

    // The Booleans of a group that belong to the tertiary table; all bits for a property that belongs there as a whole.
    private static uint GetTertiaryBits(ushort id)
    {
        return id switch
        {
            PropertyIds.ProtectionBooleans => 0xFE00,
            PropertyIds.FillBooleans => 0xFFE0,
            PropertyIds.LineBooleans => 0xFFC0,
            PropertyIds.ShadowBooleans => 0xFFFC,
            PropertyIds.ShapeBooleans => 0xFFC0,
            PropertyIds.GroupShapeBooleans => 0xFC00,
            PropertyIds.ShadowSoftness => 0xFFFF,
            >= 0x039F and <= PropertyIds.MetroBlob => 0xFFFF,
            _ => 0,
        };
    }

    private static void WriteTable(RecordWriter writer, RecordType type, List<Entry> entries)
    {
        writer.BeginAtom((ushort)type, TableVersion, (ushort)entries.Count);
        foreach (Entry entry in entries)
        {
            writer.WriteUInt16(entry.RawId);
            writer.WriteUInt32(entry.Value);
        }

        foreach (Entry entry in entries)
        {
            if (entry.Data is { } data)
            {
                writer.Write(data);
            }
        }

        writer.EndAtom();
    }

    private void SetData(ushort id, byte[] data)
    {
        _entries[id] = new Entry((ushort)(id | ComplexFlag), (uint)data.Length, data);
    }

    private readonly struct Entry(ushort rawId, uint value, byte[]? data)
    {
        public ushort RawId { get; } = rawId;

        public uint Value { get; init; } = value;

        public byte[]? Data { get; } = data;
    }
}
