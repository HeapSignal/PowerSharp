// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Pictures;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>
/// The pictures of picture bullets: the <c>BlipCollection9Container</c> of the document (FR-PPT-098). A picture is read when a bullet first names it.
/// </summary>
internal sealed class BulletPictures
{
    private const int HeaderLength = 2;
    private const int IdLength = 16;

    private readonly Dictionary<int, RecordEntry> _records = [];
    private readonly Dictionary<int, ImageReference?> _pictures = [];
    private readonly Dictionary<int, Guid> _ids = [];
    private readonly RecordReader _reader;
    private readonly BlipStoreReader _blips;

    /// <summary>Lists the pictures.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="collection">The collection, or <see langword="null"/>.</param>
    /// <param name="blips">Turns picture records into images of the presentation.</param>
    internal BulletPictures(RecordReader reader, RecordEntry? collection, BlipStoreReader blips)
    {
        _reader = reader;
        _blips = blips;
        if (collection is not { } container)
        {
            return;
        }

        foreach (RecordEntry entity in reader.Children(container))
        {
            if (entity.Header.Type == (ushort)RecordType.BlipEntity9Atom)
            {
                _ = _records.TryAdd(entity.Header.Instance, entity);
            }
        }
    }

    /// <summary>Gets the pictures, in the order of the file, or none when a bullet has not named one of them or it cannot be read.</summary>
    /// <returns>The pictures with the identifiers that they have in the file.</returns>
    internal IReadOnlyList<(Guid Id, ImageReference Picture)> List()
    {
        var pictures = new List<(Guid, ImageReference)>(_records.Count);
        for (int i = 0; i < _records.Count; i++)
        {
            if (!_pictures.TryGetValue(i, out ImageReference? picture) || picture is not { } known || !_ids.TryGetValue(i, out Guid id))
            {
                return [];
            }

            pictures.Add((id, known));
        }

        return pictures;
    }

    /// <summary>Gets a picture.</summary>
    /// <param name="index">The index that <c>bulletBlipRef</c> holds.</param>
    /// <returns>The picture, or <see langword="null"/> when there is none or it cannot be read.</returns>
    internal ImageReference? Get(int index)
    {
        if (_pictures.TryGetValue(index, out ImageReference? known))
        {
            return known;
        }

        ImageReference? picture = null;
        if (_records.TryGetValue(index, out RecordEntry entity) && _reader.TryGetBody(entity, HeaderLength, out ReadOnlySequence<byte> _))
        {
            foreach (RecordEntry blip in _reader.Walk(entity.BodyOffset + HeaderLength, entity.EndOffset))
            {
                picture = _blips.ReadBlip(_reader, blip);
                if (_reader.TryGetBody(blip, IdLength, out ReadOnlySequence<byte> body))
                {
                    _ids[index] = new Guid(body.Slice(0, IdLength).ToArray());
                }

                break;
            }
        }

        _pictures.Add(index, picture);
        return picture;
    }
}
