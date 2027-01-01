// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Collects what the shapes and texts of a save refer to by number: the external objects (hyperlinks, media, OLE objects and controls share one row of
/// identifiers) and the sounds. It writes the <c>ExObjListContainer</c> and the <c>SoundCollectionContainer</c> ([MS-PPT] 2.10.1, 2.4.16.1).
/// </summary>
internal sealed class ExternalObjectWriter
{
    private const ushort CollectionInstance = 5;
    private const string SoundExtension = ".WAV";

    private readonly SortedSet<uint> _keptLinks = [];
    private readonly SortedDictionary<uint, Action<RecordWriter, uint>> _objects = [];
    private readonly SortedDictionary<uint, (string Name, ReadOnlyMemory<byte> Data)> _sounds = [];
    private readonly Dictionary<(string Name, int Length, int Hash), List<uint>> _places = [];
    private readonly PptSourceRecords? _records;
    private uint _lastObject;
    private uint _lastSound;

    /// <summary>Initializes a new instance of the <see cref="ExternalObjectWriter"/> class.</summary>
    /// <param name="records">What the file that was read said, or <see langword="null"/>. Its objects and sounds keep their identifiers, and new ones get higher ones.</param>
    internal ExternalObjectWriter(PptSourceRecords? records = null)
    {
        // Damaged files have identifiers up to the highest number.
        const uint Highest = int.MaxValue;
        _records = records is { LastObjectId: < Highest, LastSoundId: < Highest } ? records : null;
        _lastObject = _records?.LastObjectId ?? 0;
        _lastSound = _records?.LastSoundId ?? 0;
    }

    /// <summary>Adds an object.</summary>
    /// <param name="write">Writes its container; it gets the identifier, and is called when the document is written.</param>
    /// <param name="owner">The frame, the control or the link.</param>
    /// <returns>The identifier, from 1.</returns>
    internal uint Add(Action<RecordWriter, uint> write, object owner)
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentNullException.ThrowIfNull(owner);
        uint id = _records?.FindObject(owner) ?? 0;
        if (id == 0 || !_objects.TryAdd(id, write))
        {
            id = ++_lastObject;
            _objects.Add(id, write);
        }

        return id;
    }

    /// <summary>Adds the entry of a link as it was in the file that was read, for records that name it.</summary>
    /// <param name="id">Its identifier.</param>
    /// <returns>The identifier.</returns>
    internal uint Keep(uint id)
    {
        _ = _keptLinks.Add(id);
        return id;
    }

    /// <summary>Finds the length that an embedded sound had in the file that was read.</summary>
    /// <param name="owner">The frame of the sound.</param>
    /// <param name="sound">The identifier of the sound.</param>
    /// <returns>The length in milliseconds, or <see langword="null"/>.</returns>
    internal int? FindLength(object owner, uint sound)
    {
        return _records?.FindLength(owner, sound);
    }

    /// <summary>Adds a sound. A sound with the same name and bytes is one sound.</summary>
    /// <param name="name">The name.</param>
    /// <param name="data">The bytes of a WAV file; none for a sound that the file only names.</param>
    /// <returns>The identifier, from 1.</returns>
    internal uint AddSound(string name, ReadOnlyMemory<byte> data)
    {
        ArgumentNullException.ThrowIfNull(name);
        var hash = default(HashCode);
        hash.AddBytes(data.Span);
        (string, int, int) key = (name, data.Length, hash.ToHashCode());
        if (!_places.TryGetValue(key, out List<uint>? places))
        {
            places = [];
            _places.Add(key, places);
        }

        foreach (uint place in places)
        {
            if (_sounds[place].Data.Span.SequenceEqual(data.Span))
            {
                return place;
            }
        }

        uint id = _records?.FindSound(name, data.Span) ?? 0;
        if (id == 0 || !_sounds.TryAdd(id, (name, data)))
        {
            id = ++_lastSound;
            _sounds.Add(id, (name, data));
        }

        places.Add(id);
        return id;
    }

    /// <summary>Writes the <c>ExObjListContainer</c> when there are objects.</summary>
    /// <param name="writer">The writer, in the document container.</param>
    internal void WriteList(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        foreach ((uint id, byte[] link) in _records?.UnusedLinks ?? new Dictionary<uint, byte[]>())
        {
            _ = _objects.TryAdd(id, (target, _) => target.WriteRecord(link));
        }

        foreach (uint id in _keptLinks)
        {
            if (_records?.FindLinkEntry(id) is { } entry)
            {
                _ = _objects.TryAdd(id, (target, _) => target.WriteRecord(entry));
            }
        }

        if (_objects.Count == 0)
        {
            return;
        }

        writer.BeginContainer((ushort)RecordType.ExternalObjectList);
        writer.BeginAtom((ushort)RecordType.ExternalObjectListAtom);
        writer.WriteUInt32(_lastObject);
        writer.EndAtom();
        foreach ((uint id, Action<RecordWriter, uint> write) in _objects)
        {
            write(writer, id);
        }

        writer.EndContainer();
    }

    /// <summary>Writes the <c>SoundCollectionContainer</c> when there are sounds.</summary>
    /// <param name="writer">The writer, in the document container.</param>
    internal void WriteSounds(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_sounds.Count == 0)
        {
            return;
        }

        writer.BeginContainer((ushort)RecordType.SoundCollection, CollectionInstance);
        writer.BeginAtom((ushort)RecordType.SoundCollectionAtom);
        writer.WriteUInt32(_lastSound);
        writer.EndAtom();
        foreach ((uint id, (string name, ReadOnlyMemory<byte> data)) in _sounds)
        {
            writer.BeginContainer((ushort)RecordType.Sound);
            ProgTagWriter.WriteString(writer, SoundCollectionReader.NameInstance, name);
            ProgTagWriter.WriteString(writer, SoundCollectionReader.ExtensionInstance, SoundExtension);
            ProgTagWriter.WriteString(writer, SoundCollectionReader.IdInstance, id.ToString(CultureInfo.InvariantCulture));
            if (!data.IsEmpty)
            {
                writer.WriteAtom((ushort)RecordType.SoundDataBlob, data.Span);
            }

            writer.EndContainer();
        }

        writer.EndContainer();
    }
}
