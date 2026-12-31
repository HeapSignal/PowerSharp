// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace PowerSharp.Imaging.Codecs.IsoBmff;

/// <summary>A box inside the data of a file: its type and where its content is.</summary>
/// <param name="Type">The four characters of the type, the first in the highest byte.</param>
/// <param name="Start">The offset of the content.</param>
/// <param name="Length">The bytes of the content.</param>
internal readonly record struct IsoBmffBox(uint Type, int Start, int Length);

/// <summary>A property of an item.</summary>
/// <param name="Box">The box of the property.</param>
/// <param name="Essential">Whether a reader that does not know the property has to leave the item alone.</param>
internal readonly record struct IsoBmffProperty(IsoBmffBox Box, bool Essential);

/// <summary>An item: a coded picture, a derived picture or metadata.</summary>
/// <param name="id">The number of the item.</param>
internal sealed class IsoBmffItem(uint id)
{
    internal uint Id { get; } = id;

    internal uint Type { get; set; }

    /// <summary>Gets or sets where the extents count from: 0 the file, 1 the <c>idat</c> box.</summary>
    internal int ConstructionMethod { get; set; }

    internal List<(long Offset, long Length)> Extents { get; } = [];

    internal List<IsoBmffProperty> Properties { get; } = [];

    /// <summary>Gets the references that start at this item.</summary>
    internal List<(uint Type, uint[] Targets)> References { get; } = [];

    /// <summary>Finds the first property of a type.</summary>
    internal bool TryGetProperty(uint type, out IsoBmffBox box)
    {
        foreach (IsoBmffProperty property in Properties)
        {
            if (property.Box.Type == type)
            {
                box = property.Box;
                return true;
            }
        }

        box = default;
        return false;
    }

    /// <summary>Gets the items that a reference of this type names.</summary>
    internal ReadOnlySpan<uint> GetReferences(uint type)
    {
        foreach ((uint kind, uint[] targets) in References)
        {
            if (kind == type)
            {
                return targets;
            }
        }

        return [];
    }
}

/// <summary>
/// Reads the items of a still picture in an ISO base media file (ISO/IEC 14496-12), with the item properties of HEIF as AVIF 1.1 uses
/// them. It knows no codec, so AVIF and HEIC share it.
/// </summary>
/// <remarks>All sizes and counts are checked against the data that are there; no list is made from a claimed count.</remarks>
internal sealed class IsoBmffReader
{
    /// <summary>More items than pictures of any camera have; it bounds the work for hostile files.</summary>
    private const int MaxItems = 4096;
    private const int MaxProperties = 4096;
    private const int MaxLinks = 65536;

    private readonly byte[] _data;
    private readonly int _length;
    private readonly Dictionary<uint, IsoBmffItem> _items = [];
    private readonly List<IsoBmffBox> _properties = [];
    private IsoBmffBox _itemData;
    private int _links;
    private long _counted;

    private IsoBmffReader(byte[] data, int length)
    {
        _data = data;
        _length = length;
    }

    /// <summary>Gets the number of the item that is the picture.</summary>
    internal uint PrimaryItem { get; private set; }

    internal IReadOnlyDictionary<uint, IsoBmffItem> Items => _items;

    /// <summary>Makes the number of a box type.</summary>
    internal static uint Code(ReadOnlySpan<byte> type)
    {
        return BinaryPrimitives.ReadUInt32BigEndian(type);
    }

    /// <summary>Reads the items of a file.</summary>
    /// <param name="data">The buffer that holds the file.</param>
    /// <param name="length">The bytes of the file.</param>
    /// <param name="error">What is wrong, or <see langword="null"/>.</param>
    /// <returns>The reader with the items, or <see langword="null"/>.</returns>
    internal static IsoBmffReader? Read(byte[] data, int length, out string? error)
    {
        var reader = new IsoBmffReader(data, length);
        error = null;
        int position = 0;
        while (reader.TryReadBox(ref position, length, out IsoBmffBox box))
        {
            if (box.Type == Code("meta"u8))
            {
                error = reader.ReadMeta(box);
                return error is null ? reader : null;
            }
        }

        error = "The file has no meta box.";
        return null;
    }

    /// <summary>Gets the content of a box.</summary>
    internal ReadOnlySpan<byte> GetContent(IsoBmffBox box)
    {
        return _data.AsSpan(box.Start, box.Length);
    }

    /// <summary>
    /// Counts data that are decoded: those of a picture and those of its opacity are each no more than the file.
    /// </summary>
    /// <returns>Whether the file can have so many.</returns>
    internal bool TryCount(long bytes)
    {
        _counted += bytes;
        return _counted <= 2L * _length;
    }

    /// <summary>Puts the extents of an item together.</summary>
    /// <returns>The data, or <see langword="null"/> when a part of them is not in the file.</returns>
    internal byte[]? GetData(IsoBmffItem item)
    {
        long start = 0;
        long end = _length;
        if (item.ConstructionMethod == 1)
        {
            start = _itemData.Start;
            end = start + _itemData.Length;
        }
        else if (item.ConstructionMethod != 0)
        {
            return null;
        }

        long total = 0;
        foreach ((long offset, long length) in item.Extents)
        {
            // A length of 0 stands for the rest.
            long size = length == 0 ? end - start - offset : length;
            if (offset < 0 || size < 0 || offset > end - start || size > end - start - offset)
            {
                return null;
            }

            total += size;
        }

        // Extents that overlap could name the same data again and again.
        if (total > end - start)
        {
            return null;
        }

        byte[] result = new byte[total];
        int position = 0;
        foreach ((long offset, long length) in item.Extents)
        {
            int size = (int)(length == 0 ? end - start - offset : length);
            _data.AsSpan((int)(start + offset), size).CopyTo(result.AsSpan(position));
            position += size;
        }

        return result;
    }

    private bool TryReadBox(ref int position, int end, out IsoBmffBox box)
    {
        box = default;
        if (end - position < 8)
        {
            return false;
        }

        long size = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(position));
        uint type = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(position + 4));
        int header = 8;
        if (size == 1)
        {
            if (end - position < 16)
            {
                return false;
            }

            size = BinaryPrimitives.ReadInt64BigEndian(_data.AsSpan(position + 8));
            header = 16;
        }
        else if (size == 0)
        {
            size = end - position;
        }

        if (size < header || size > end - position)
        {
            return false;
        }

        box = new IsoBmffBox(type, position + header, (int)size - header);
        position += (int)size;
        return true;
    }

    private string? ReadMeta(IsoBmffBox meta)
    {
        if (meta.Length < 4)
        {
            return "The meta box is too short.";
        }

        int end = meta.Start + meta.Length;
        int position = meta.Start + 4;
        IsoBmffBox properties = default;
        while (TryReadBox(ref position, end, out IsoBmffBox box))
        {
            var fields = new Fields(GetContent(box));
            if (box.Type == Code("pitm"u8))
            {
                PrimaryItem = fields.Read(fields.ReadVersion() == 0 ? 2 : 4);
            }
            else if (box.Type == Code("iloc"u8))
            {
                ReadLocations(ref fields);
            }
            else if (box.Type == Code("iinf"u8))
            {
                ReadInfos(box);
            }
            else if (box.Type == Code("iref"u8))
            {
                ReadReferences(box);
            }
            else if (box.Type == Code("iprp"u8))
            {
                properties = box;
            }
            else if (box.Type == Code("idat"u8))
            {
                _itemData = box;
            }
        }

        if (properties.Length > 0)
        {
            ReadProperties(properties);
        }

        return _items.ContainsKey(PrimaryItem) ? null : "The file has no primary item.";
    }

    private IsoBmffItem? GetItem(uint id)
    {
        if (_items.TryGetValue(id, out IsoBmffItem? item))
        {
            return item;
        }

        if (_items.Count >= MaxItems)
        {
            return null;
        }

        item = new IsoBmffItem(id);
        _items.Add(id, item);
        return item;
    }

    private void ReadLocations(ref Fields fields)
    {
        int version = fields.ReadVersion();
        if (version > 2)
        {
            return;
        }

        uint sizes = fields.Read(2);
        int offsetSize = (int)(sizes >> 12);
        int lengthSize = (int)((sizes >> 8) & 15);
        int baseSize = (int)((sizes >> 4) & 15);
        int indexSize = version > 0 ? (int)(sizes & 15) : 0;
        uint count = fields.Read(version < 2 ? 2 : 4);
        for (uint i = 0; i < count && !fields.Overrun; i++)
        {
            uint id = fields.Read(version < 2 ? 2 : 4);
            int method = version > 0 ? (int)(fields.Read(2) & 15) : 0;
            uint source = fields.Read(2);
            long start = fields.ReadLong(baseSize);
            uint extents = fields.Read(2);
            IsoBmffItem? item = GetItem(id);
            if (item is null || fields.Overrun)
            {
                return;
            }

            // Data in another file are not read.
            item.ConstructionMethod = source == 0 ? method : -1;
            item.Extents.Clear();
            for (uint j = 0; j < extents; j++)
            {
                _ = fields.ReadLong(indexSize);
                long offset = fields.ReadLong(offsetSize);
                long length = fields.ReadLong(lengthSize);
                if (fields.Overrun || ++_links > MaxLinks)
                {
                    return;
                }

                // Offsets of 64 bits can wrap; negative ones are refused when the data are read.
                item.Extents.Add((unchecked(start + offset), length));
            }
        }
    }

    private void ReadInfos(IsoBmffBox box)
    {
        var fields = new Fields(GetContent(box));
        int position = box.Start + (fields.ReadVersion() == 0 ? 6 : 8);
        while (TryReadBox(ref position, box.Start + box.Length, out IsoBmffBox entry))
        {
            if (entry.Type != Code("infe"u8))
            {
                continue;
            }

            var info = new Fields(GetContent(entry));
            int version = info.ReadVersion();
            if (version < 2)
            {
                continue;
            }

            uint id = info.Read(version == 2 ? 2 : 4);
            _ = info.Read(2);
            uint type = info.Read(4);
            if (!info.Overrun && GetItem(id) is { } item)
            {
                item.Type = type;
            }
        }
    }

    private void ReadReferences(IsoBmffBox box)
    {
        var fields = new Fields(GetContent(box));
        int size = fields.ReadVersion() == 0 ? 2 : 4;
        int position = box.Start + 4;
        while (TryReadBox(ref position, box.Start + box.Length, out IsoBmffBox entry))
        {
            var reference = new Fields(GetContent(entry));
            uint from = reference.Read(size);
            int count = (int)reference.Read(2);
            if (reference.Overrun || count > (entry.Length - size - 2) / size || (_links += count) > MaxLinks || GetItem(from) is not { } item)
            {
                continue;
            }

            uint[] targets = new uint[count];
            for (int i = 0; i < targets.Length; i++)
            {
                targets[i] = reference.Read(size);
            }

            item.References.Add((entry.Type, targets));
        }
    }

    private void ReadProperties(IsoBmffBox box)
    {
        int end = box.Start + box.Length;
        int position = box.Start;
        while (TryReadBox(ref position, end, out IsoBmffBox part))
        {
            if (part.Type == Code("ipco"u8))
            {
                int inner = part.Start;
                while (_properties.Count < MaxProperties && TryReadBox(ref inner, part.Start + part.Length, out IsoBmffBox property))
                {
                    _properties.Add(property);
                }
            }
            else if (part.Type == Code("ipma"u8))
            {
                ReadAssociations(part);
            }
        }
    }

    private void ReadAssociations(IsoBmffBox box)
    {
        var fields = new Fields(GetContent(box));
        uint versionAndFlags = fields.Read(4);
        bool wide = (versionAndFlags & 1) != 0;
        uint count = fields.Read(4);
        for (uint i = 0; i < count && !fields.Overrun; i++)
        {
            uint id = fields.Read(versionAndFlags >> 24 == 0 ? 2 : 4);
            uint links = fields.Read(1);
            IsoBmffItem? item = GetItem(id);
            for (uint j = 0; j < links; j++)
            {
                uint link = fields.Read(wide ? 2 : 1);
                bool essential = (link & (wide ? 0x8000u : 0x80u)) != 0;
                int index = (int)(link & (wide ? 0x7FFFu : 0x7Fu));
                if (fields.Overrun || item is null || ++_links > MaxLinks)
                {
                    return;
                }

                if (index > 0 && index <= _properties.Count)
                {
                    item.Properties.Add(new IsoBmffProperty(_properties[index - 1], essential));
                }
            }
        }
    }

    /// <summary>Reads the numbers of a box, the highest byte first; behind the end they are 0.</summary>
    /// <param name="data">The content of the box.</param>
    internal ref struct Fields(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _position;

        internal bool Overrun { get; private set; }

        internal readonly int Position => _position;

        /// <summary>Reads the version of a full box and leaves its flags out.</summary>
        internal int ReadVersion()
        {
            return (int)(Read(4) >> 24);
        }

        internal uint Read(int size)
        {
            return (uint)ReadLong(size);
        }

        internal long ReadLong(int size)
        {
            if (size > _data.Length - _position)
            {
                Overrun = true;
                _position = _data.Length;
                return 0;
            }

            ulong value = 0;
            for (int i = 0; i < size; i++)
            {
                value = (value << 8) | _data[_position++];
            }

            return (long)value;
        }
    }
}
