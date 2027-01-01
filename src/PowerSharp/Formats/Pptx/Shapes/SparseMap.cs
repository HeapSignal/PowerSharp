// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// A table by the object itself, for what few shapes have. It makes its dictionary with the first entry: every page has a score of such tables, and nearly all stay empty. It is a field of its owner, so
/// the field is not read-only.
/// </summary>
/// <typeparam name="TKey">The type of the keys, compared by reference.</typeparam>
/// <typeparam name="TValue">The type of the values.</typeparam>
internal struct SparseMap<TKey, TValue>
    where TKey : class
{
    private Dictionary<TKey, TValue>? _entries;

    /// <summary>Gets the number of entries.</summary>
    public readonly int Count => _entries?.Count ?? 0;

    /// <summary>Gives a value to a key, in place of the one it may have.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    public void Set(TKey key, TValue value)
    {
        (_entries ??= new Dictionary<TKey, TValue>(ReferenceEqualityComparer.Instance))[key] = value;
    }

    /// <summary>Gives a value to a key that has none.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    /// <exception cref="ArgumentException">The key has a value.</exception>
    public void Add(TKey key, TValue value)
    {
        (_entries ??= new Dictionary<TKey, TValue>(ReferenceEqualityComparer.Instance)).Add(key, value);
    }

    /// <summary>Returns an enumerator over the entries.</summary>
    public readonly IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
    {
        return _entries is null ? ((IEnumerable<KeyValuePair<TKey, TValue>>)[]).GetEnumerator() : _entries.GetEnumerator();
    }

    /// <summary>Gets the value of a key, or the default.</summary>
    /// <param name="key">The key.</param>
    public readonly TValue? GetValueOrDefault(TKey key)
    {
        return TryGetValue(key, out TValue? value) ? value : default;
    }

    /// <summary>Tells whether a key has a value.</summary>
    /// <param name="key">The key.</param>
    public readonly bool ContainsKey(TKey key)
    {
        return _entries is not null && _entries.ContainsKey(key);
    }

    /// <summary>Gets the value of a key when it has one.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    public readonly bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        if (_entries is null)
        {
            value = default;
            return false;
        }

        return _entries.TryGetValue(key, out value);
    }

    /// <summary>Takes the value of a key away.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    public readonly bool Remove(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        if (_entries is null)
        {
            value = default;
            return false;
        }

        return _entries.Remove(key, out value);
    }
}
