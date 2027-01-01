// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;

namespace PowerSharp.Graphics.Building;

/// <summary>Hashes the canonical form of a resource; <see cref="StructuralHasher.Hash"/> outside tests.</summary>
/// <param name="canonical">The canonical form written by <see cref="StructuralHasher"/>.</param>
/// <returns>The hash.</returns>
internal delegate ulong CanonicalHashFunction(ReadOnlySpan<byte> canonical);

/// <summary>
/// One resource table of a builder that stores structurally equal resources once (spec 03 section 4, FR-DLS-011, FR-DLS-014): the
/// values in ID order and an index from the hash of their canonical form to the values that have it.
/// </summary>
/// <typeparam name="T">The resource type of the table.</typeparam>
/// <remarks>
/// <para>
/// <see cref="Find"/> writes the canonical form of a value with <see cref="StructuralHasher"/>, hashes it with <see cref="System.IO.Hashing.XxHash3"/> and
/// compares the value with every stored value of the same hash: by reference first, then by their full canonical forms, byte by byte,
/// and by <see cref="StructuralHasher.SameOutsideCanonicalForm"/>. A hash collision therefore never merges two different resources,
/// and floats compare by their bit patterns, so interning cannot change output (FR-DLS-014). A value without a canonical form (a
/// pending resource type of a later story) is never found and is stored each time it is added, as before interning existed.
/// </para>
/// <para>
/// The caller checks its limits between <see cref="Find"/> and <see cref="Add"/>, so a value that is stored already never counts
/// against a limit again. IDs are the positions in the table, assigned in order of first use; the hash only decides which stored
/// values are compared, never an ID, so the same sequence of calls always gives the same IDs and the same table.
/// </para>
/// <para>Not thread-safe; the builders of one page share the instance.</para>
/// </remarks>
internal sealed class ResourceInterner<T>
    where T : class
{
    private const int RecentCount = 4;

    private const int FirstBuckets = 16;

    private const int NotIndexed = -2;

    private readonly PooledBuffer<T> _values = new();

    // For each stored value, its hash and the position of the previous stored value in the same bucket, or -1. _heads has the last stored value of
    // each bucket plus 1, so the values of one bucket form a chain. All tables are pooled: a page can have many thousand shapes.
    private readonly PooledBuffer<(ulong Hash, int Previous)> _links = new();
    private int[] _heads = [];
    private int _bucketMask = -1;

    // The last few values that were found or stored. A chart draws the symbol of each point with the same objects, which need no canonical form then.
    private readonly (T? Value, int Index)[] _recent = new (T?, int)[RecentCount];
    private int _nextRecent;
    private readonly CanonicalHashFunction _hash;

    /// <summary>Creates an empty table.</summary>
    /// <param name="hash">The hash of a canonical form, or <see langword="null"/> for <see cref="StructuralHasher.Hash"/>. Tests pass a weak hash to force collisions.</param>
    internal ResourceInterner(CanonicalHashFunction? hash = null)
    {
        _hash = hash ?? StructuralHasher.Hash;
    }

    /// <summary>Gets the number of stored values.</summary>
    internal int Count => _values.Count;

    /// <summary>Gets the stored value at a position.</summary>
    /// <param name="index">The position, which is the index of the resource ID.</param>
    internal T this[int index] => _values[index];

    /// <summary>Gets the stored values in ID order; valid until the next <see cref="Add"/>.</summary>
    /// <returns>The values.</returns>
    internal ReadOnlySpan<T> AsSpan()
    {
        return _values.AsSpan();
    }

    /// <summary>Makes room for a number of values at once.</summary>
    /// <param name="count">The number that is expected; a hint.</param>
    internal void EnsureCapacity(int count)
    {
        _values.EnsureCapacity(count);
        _links.EnsureCapacity(count);
    }

    /// <summary>Removes the values, for the next page.</summary>
    internal void Clear()
    {
        if (_heads.Length != 0)
        {
            ArrayPool<int>.Shared.Return(_heads);
            (_heads, _bucketMask) = ([], -1);
        }

        _values.Clear();
        _links.Clear();
        Array.Clear(_recent);
    }

    /// <summary>Looks for a stored value that is structurally equal to a value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The result, with the position of the stored value when it was found; pass it to <see cref="Add"/> otherwise.</returns>
    internal Lookup Find(T value)
    {
        foreach ((T? known, int index) in _recent)
        {
            if (ReferenceEquals(known, value))
            {
                return new Lookup(index, 0, true);
            }
        }

        var probe = new StructuralHasher(stackalloc byte[StructuralHasher.ScratchLength]);
        try
        {
            return probe.TryWrite(value) ? FindEqual(value, probe.Written) : new Lookup(-1, 0, false);
        }
        finally
        {
            probe.Dispose();
        }
    }

    private Lookup FindEqual(T value, ReadOnlySpan<byte> canonical)
    {
        ulong hash = _hash(canonical);
        if (_bucketMask >= 0)
        {
            // The stored values are pairwise different, so at most one of them matches.
            ReadOnlySpan<(ulong Hash, int Previous)> links = _links.AsSpan();
            for (int index = _heads[(int)hash & _bucketMask] - 1; index >= 0; index = links[index].Previous)
            {
                if (links[index].Hash == hash && Matches(value, canonical, _values[index]))
                {
                    Remember(value, index);
                    return new Lookup(index, hash, true);
                }
            }
        }

        return new Lookup(-1, hash, true);
    }

    /// <summary>Stores a value that <see cref="Find"/> did not find and returns its position.</summary>
    /// <param name="value">The value passed to <see cref="Find"/>.</param>
    /// <param name="lookup">The result of that call, with no position.</param>
    /// <returns>The position of the value, which is the index of its resource ID.</returns>
    internal int Add(T value, Lookup lookup)
    {
        int index = _values.Count;
        _values.Add(value);
        if (lookup.IsInterned)
        {
            if (index > _bucketMask)
            {
                GrowBuckets();
            }

            ref int head = ref _heads[(int)lookup.Hash & _bucketMask];
            _links.Add((lookup.Hash, head - 1));
            head = index + 1;
            Remember(value, index);
        }
        else
        {
            // Not in a bucket, which a hash and position of this kind tell.
            _links.Add((0, NotIndexed));
        }

        return index;
    }

    // As many buckets as values, a power of 2.
    private void GrowBuckets()
    {
        int count = Math.Max(FirstBuckets, 2 * (_bucketMask + 1));
        int[] heads = ArrayPool<int>.Shared.Rent(count);
        heads.AsSpan(0, count).Clear();
        for (int i = 0; i < _links.Count; i++)
        {
            (ulong hash, int previous) = _links[i];
            if (previous != NotIndexed)
            {
                ref int head = ref heads[(int)hash & (count - 1)];
                _links[i] = (hash, head - 1);
                head = i + 1;
            }
        }

        if (_heads.Length != 0)
        {
            ArrayPool<int>.Shared.Return(_heads);
        }

        (_heads, _bucketMask) = (heads, count - 1);
    }

    private void Remember(T value, int index)
    {
        _recent[_nextRecent] = (value, index);
        _nextRecent = (_nextRecent + 1) % RecentCount;
    }

    private static bool Matches(T value, ReadOnlySpan<byte> canonical, T stored)
    {
        if (ReferenceEquals(value, stored))
        {
            return true;
        }

        var other = new StructuralHasher(stackalloc byte[StructuralHasher.ScratchLength]);
        try
        {
            return other.TryWrite(stored)
                && canonical.SequenceEqual(other.Written)
                && StructuralHasher.SameOutsideCanonicalForm(value, stored);
        }
        finally
        {
            other.Dispose();
        }
    }

    /// <summary>The result of <see cref="Find"/>.</summary>
    /// <param name="Index">The position of the structurally equal stored value, or -1 when there is none.</param>
    /// <param name="Hash">The hash of the canonical form of the value; 0 when it has none or was not needed to find it.</param>
    /// <param name="IsInterned"><see langword="true"/> when the value has a canonical form and is indexed when it is added.</param>
    internal readonly record struct Lookup(int Index, ulong Hash, bool IsInterned)
    {
        /// <summary>Gets a value that tells whether a structurally equal value is stored.</summary>
        internal bool Found => Index >= 0;
    }
}
