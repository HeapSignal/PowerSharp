// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Collections;

/// <summary>
/// A table whose keys are of a value type, filled once and then only read. It is a hash table with nothing but what such a table needs: a
/// <see cref="Dictionary{TKey, TValue}"/> or a <see cref="System.Collections.Frozen.FrozenDictionary{TKey, TValue}"/> of an enumeration takes 10 to 30 KB of a NativeAOT program
/// for each type of key and value (T35.08.05, NFR-NFR-141).
/// </summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
/// <typeparam name="TValue">The type of the values.</typeparam>
/// <param name="capacity">How many keys the table can take before it grows.</param>
/// <remarks>The file is compiled into <c>PowerSharp.Packaging</c> and <c>PowerSharp</c> too, which see no internal types of this assembly.</remarks>
internal sealed class KeyTable<TKey, TValue>(int capacity = 16)
    where TKey : struct
{
    private TKey[] _keys = new TKey[capacity];
    private TValue[] _values = new TValue[capacity];

    // The place after the first key of each bucket, and after the next key of the same bucket; 0 ends the chain.
    private int[] _first = new int[(capacity * 2) + 1];
    private int[] _next = new int[capacity];

    /// <summary>Gets the number of keys.</summary>
    public int Count { get; private set; }

    /// <summary>Gets the keys in the order in which they were added.</summary>
    public ReadOnlySpan<TKey> Keys => _keys.AsSpan(0, Count);

    /// <summary>Gets the value of a key, or adds a key.</summary>
    /// <param name="key">The key.</param>
    /// <exception cref="KeyNotFoundException">The table does not have the key.</exception>
    /// <exception cref="ArgumentException">The key to add is there already.</exception>
    public TValue this[TKey key]
    {
        get => TryGetValue(key, out TValue? value) ? value : throw new KeyNotFoundException("The table does not have the key " + key + ".");
        set => Add(key, value);
    }

    /// <summary>Adds a key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">Its value.</param>
    /// <exception cref="ArgumentException">The table has the key.</exception>
    public void Add(TKey key, TValue value)
    {
        if (!TryAdd(key, value))
        {
            throw new ArgumentException("The table has the key " + key + " already.", nameof(key));
        }
    }

    /// <summary>Adds a key that the table does not have.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">Its value.</param>
    /// <returns><see langword="false"/> when the table has the key; its value stays.</returns>
    public bool TryAdd(TKey key, TValue value)
    {
        if (IndexOf(key) >= 0)
        {
            return false;
        }

        if (Count == _keys.Length)
        {
            Grow();
        }

        _keys[Count] = key;
        _values[Count] = value;
        Link(Count++);
        return true;
    }

    /// <summary>Gets whether the table has a key.</summary>
    /// <param name="key">The key.</param>
    public bool ContainsKey(TKey key)
    {
        return IndexOf(key) >= 0;
    }

    /// <summary>Finds a key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">Receives its value.</param>
    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        int index = IndexOf(key);
        value = index < 0 ? default : _values[index];
        return index >= 0;
    }

    /// <summary>Gets the value of a key, or the default value when the table does not have it.</summary>
    /// <param name="key">The key.</param>
    public TValue? GetValueOrDefault(TKey key)
    {
        return TryGetValue(key, out TValue? value) ? value : default;
    }

    private int IndexOf(TKey key)
    {
        int index = Bucket(key) - 1;
        while (index >= 0 && !EqualityComparer<TKey>.Default.Equals(_keys[index], key))
        {
            index = _next[index] - 1;
        }

        return index;
    }

    private void Grow()
    {
        int capacity = Math.Max(4, Count * 2);
        var keys = new TKey[capacity];
        var values = new TValue[capacity];
        Array.Copy(_keys, keys, Count);
        Array.Copy(_values, values, Count);
        _keys = keys;
        _values = values;
        _first = new int[(capacity * 2) + 1];
        _next = new int[capacity];
        for (int i = 0; i < Count; i++)
        {
            Link(i);
        }
    }

    private void Link(int index)
    {
        ref int first = ref Bucket(_keys[index]);
        _next[index] = first;
        first = index + 1;
    }

    private ref int Bucket(TKey key)
    {
        return ref _first[(int)((uint)EqualityComparer<TKey>.Default.GetHashCode(key) % (uint)_first.Length)];
    }
}
