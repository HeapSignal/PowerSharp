// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>The identifiers of a drawing.</summary>
/// <param name="group">The group shape around the shapes.</param>
/// <param name="background">The background.</param>
/// <param name="shapes">The shapes, in the order in which they were asked for.</param>
/// <param name="last">The greatest identifier that is used.</param>
internal sealed class DrawingShapeIds(uint group, uint background, uint[] shapes, uint last)
{
    public uint Group { get; } = group;

    public uint Background { get; } = background;

    public uint[] Shapes { get; } = shapes;

    public uint Last { get; } = last;
}

/// <summary>
/// Gives the shapes of a file their identifiers and writes the <c>OfficeArtFDGGBlock</c> that says which drawing has which ones.
/// </summary>
/// <remarks>
/// Identifiers come in clusters of 1024, and a cluster belongs to one drawing. A drawing starts a cluster with its group shape and keeps the second identifier for the background; the
/// cluster <c>n</c> has the identifiers from <c>1024 n</c> (measured). A drawing with more shapes gets further ones. A page of a PPT file that was read keeps the cluster that it had there, so
/// that its shapes keep their identifiers whatever pages come or go; other pages get the free clusters in order. A shape keeps the identifier that is asked for when that lies in the clusters
/// of its drawing (FR-PPT-322).
/// </remarks>
internal sealed class ShapeIdAllocator
{
    private const int ClusterSize = 1024;
    private const int Reserved = 2;

    // A damaged file can name any cluster, and the table has an entry for each one below the last.
    private const int MinHonoredClusters = 1024;
    private const int HonoredClustersPerPage = 16;

    // The drawings by the number of their cluster less one, and the greatest number of identifiers that is used in it. A cluster that is not there yet has no drawing.
    private readonly List<(int Drawing, int Used)> _clusters = [];
    private readonly Dictionary<int, int> _claims = [];
    private readonly HashSet<int> _claimed = [];
    private readonly HashSet<int> _reserved = [];
    private readonly int _honored;
    private int _nextFree;
    private int _drawings;
    private long _shapes;

    /// <summary>Initializes an allocator for pages of which none had identifiers before.</summary>
    internal ShapeIdAllocator()
    {
    }

    /// <summary>Initializes an allocator.</summary>
    /// <param name="pages">The pages of the file.</param>
    /// <param name="records">What is known of the binary file that was read, or <see langword="null"/>.</param>
    internal ShapeIdAllocator(IReadOnlyCollection<PptPageEntry> pages, PptSourceRecords? records)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (records is null)
        {
            return;
        }

        _honored = (int)Math.Min(Math.Max(MinHonoredClusters, (long)pages.Count * HonoredClustersPerPage), int.MaxValue / ClusterSize / 2);
        foreach (PptPageEntry page in pages)
        {
            long cluster = ((long)records.FindDrawing(page.Page) / ClusterSize) - 1;
            if (cluster >= 0 && cluster < _honored && _claimed.Add((int)cluster))
            {
                _claims.Add(page.DrawingNumber, (int)cluster);
            }
        }
    }

    /// <summary>Gives the shapes of a drawing their identifiers.</summary>
    /// <param name="drawing">The number of the drawing, from 1.</param>
    /// <param name="wanted">The identifier that each shape has in the file that was read or in the model, or 0; group shapes count too, the one around the drawing and the background do not.</param>
    /// <param name="background">The identifier that the background has in the file that was read, or 0.</param>
    /// <returns>The identifiers.</returns>
    internal DrawingShapeIds Allocate(int drawing, ReadOnlySpan<uint> wanted, uint background = 0)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(drawing, 1);
        int first = _claims.TryGetValue(drawing, out int claimed) ? claimed : FindFree(0);
        var own = new List<int> { first };
        var taken = new Dictionary<int, BitArray> { [first] = new BitArray(ClusterSize) };
        taken[first][0] = true;

        // PowerPoint gives the background the second identifier, and LibreOffice the last one.
        int behind = (background / ClusterSize) - 1L == first && background % ClusterSize != 0 ? (int)(background % ClusterSize) : 1;
        taken[first][behind] = true;
        Use(first, drawing);
        int count = (int)(((long)wanted.Length + Reserved + ClusterSize - 1) / ClusterSize);
        int beyond = first;
        uint[] ids = new uint[wanted.Length];

        // Further clusters are those that the shapes ask for, and then the next free ones.
        for (int i = 0; i < ids.Length && own.Count < count; i++)
        {
            long cluster = (wanted[i] / ClusterSize) - 1L;
            if (cluster >= 0 && cluster < _honored && IsFree((int)cluster))
            {
                Add((int)cluster);
            }
        }

        while (own.Count < count)
        {
            Add(beyond = FindFree(beyond + 1));
        }

        for (int i = 0; i < ids.Length; i++)
        {
            int place = (int)(wanted[i] % ClusterSize);
            long cluster = (wanted[i] / ClusterSize) - 1L;
            if (cluster >= 0 && cluster <= int.MaxValue && taken.TryGetValue((int)cluster, out BitArray? places) && !places[place])
            {
                places[place] = true;
                ids[i] = wanted[i];
            }
        }

        int at = 0;
        int next = 1;
        for (int i = 0; i < ids.Length; i++)
        {
            if (ids[i] != 0)
            {
                continue;
            }

            while (next == ClusterSize || taken[own[at]][next])
            {
                (at, next) = next == ClusterSize ? (at + 1, 0) : (at, next + 1);
            }

            taken[own[at]][next] = true;
            ids[i] = ToId(own[at], next);
        }

        uint last = 0;
        foreach (int cluster in own)
        {
            int used = 0;
            BitArray places = taken[cluster];
            for (int i = 0; i < ClusterSize; i++)
            {
                used = places[i] ? i + 1 : used;
            }

            last = used == 0 ? last : Math.Max(last, ToId(cluster, used - 1));
            _clusters[cluster] = (drawing, used);
        }

        _drawings++;
        _shapes += ids.Length + 1L;
        return new DrawingShapeIds(ToId(first, 0), ToId(first, behind), ids, last);

        void Add(int cluster)
        {
            own.Add(cluster);
            taken.Add(cluster, new BitArray(ClusterSize));
            Use(cluster, drawing);
        }
    }

    /// <summary>Writes the <c>OfficeArtFDGGBlock</c>.</summary>
    /// <param name="writer">The writer, in the <c>OfficeArtDggContainer</c>.</param>
    internal void Write(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.BeginAtom((ushort)RecordType.OfficeArtFDGGBlock);
        writer.WriteUInt32(_clusters.Count == 0 ? 0 : (uint)((_clusters.Count * ClusterSize) + _clusters[^1].Used));
        writer.WriteUInt32((uint)_clusters.Count + 1);
        writer.WriteUInt32((uint)Math.Min(_shapes, uint.MaxValue));
        writer.WriteUInt32((uint)_drawings);
        foreach ((int drawing, int used) in _clusters)
        {
            // The cluster of a page that the presentation no longer has stays, without identifiers, with a drawing that exists.
            writer.WriteUInt32((uint)Math.Max(drawing, 1));
            writer.WriteUInt32((uint)used);
        }

        writer.EndAtom();
    }

    /// <summary>
    /// Keeps an identifier that no shape of the file has from being given to one. The placeholders of old files name shapes of masters that are gone, and must not
    /// follow a new shape by chance.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <returns><see langword="false"/> when a drawing has its cluster.</returns>
    internal bool TryReserve(uint id)
    {
        int cluster = (int)(id / ClusterSize) - 1;
        if (cluster < 0 || (!_reserved.Contains(cluster) && !IsFree(cluster)))
        {
            return false;
        }

        _ = _reserved.Add(cluster);
        _ = _claimed.Add(cluster);
        return true;
    }

    private static uint ToId(int cluster, int place)
    {
        return (uint)((((long)cluster + 1) * ClusterSize) + place);
    }

    private bool IsFree(int cluster)
    {
        return !_claimed.Contains(cluster) && (cluster >= _clusters.Count || _clusters[cluster].Drawing == 0);
    }

    private int FindFree(int from)
    {
        // All clusters before the first free one stay taken.
        while (!IsFree(_nextFree))
        {
            _nextFree++;
        }

        int cluster = Math.Max(from, _nextFree);
        while (!IsFree(cluster))
        {
            cluster++;
        }

        return cluster;
    }

    private void Use(int cluster, int drawing)
    {
        if (((long)cluster + 2) * ClusterSize > int.MaxValue)
        {
            throw new InvalidOperationException("The presentation has more shapes than a file has identifiers.");
        }

        while (_clusters.Count <= cluster)
        {
            _clusters.Add((0, 0));
        }

        _clusters[cluster] = (drawing, 0);
    }
}
