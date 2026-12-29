// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Collections;

/// <summary>
/// A table from names to values of a value type that is filled once and then only read. It finds a name as fast as a
/// <see cref="FrozenDictionary{TKey, TValue}"/>, but one of those for each value type takes 15 to 30 KB of a NativeAOT program and this takes under 1 KB:
/// the values are boxed, so that all tables share the code of a dictionary of objects (T35.08.05, NFR-NFR-141).
/// </summary>
/// <typeparam name="TValue">The type of the values. For a reference type, a dictionary shares its code by itself.</typeparam>
/// <param name="comparer">How names are compared.</param>
/// <remarks>The file is compiled into <c>PowerSharp.Packaging</c> and <c>PowerSharp</c> too, which see no internal types of this assembly.</remarks>
internal sealed class NameTable<TValue>(StringComparer comparer)
    where TValue : struct
{
    private readonly BoxedNames _names = new(comparer);

    /// <summary>Gets the number of names.</summary>
    public int Count => _names.Count;

    /// <summary>Gets the names, in no particular order.</summary>
    public IEnumerable<string> Names => _names.Names;

    /// <summary>Gets the value of a name, or gives the name a value in place of any that it has.</summary>
    /// <param name="name">The name.</param>
    /// <exception cref="KeyNotFoundException">The table does not have the name.</exception>
    public TValue this[string name]
    {
        get => (TValue)(_names.Find(name) ?? throw new KeyNotFoundException("The table does not have the name " + name + "."));
        set => _names.Set(name, value);
    }

    /// <summary>Adds a name.</summary>
    /// <param name="name">The name.</param>
    /// <param name="value">Its value.</param>
    /// <exception cref="ArgumentException">The table has the name.</exception>
    public void Add(string name, TValue value)
    {
        _names.Add(name, value);
    }

    /// <summary>Adds a name that the table does not have.</summary>
    /// <param name="name">The name.</param>
    /// <param name="value">Its value.</param>
    /// <returns><see langword="false"/> when the table has the name; its value stays.</returns>
    public bool TryAdd(string name, TValue value)
    {
        return _names.TryAdd(name, value);
    }

    /// <summary>Gets whether the table has a name.</summary>
    /// <param name="name">The name.</param>
    public bool ContainsKey(string name)
    {
        return _names.Find(name) is not null;
    }

    /// <summary>Finds a name.</summary>
    /// <param name="name">The name.</param>
    /// <param name="value">Receives its value.</param>
    public bool TryGetValue(string name, out TValue value)
    {
        return Unbox(_names.Find(name), out value);
    }

    /// <summary>Finds a name that is a part of a text.</summary>
    /// <param name="name">The name.</param>
    /// <param name="value">Receives its value.</param>
    public bool TryGetValue(ReadOnlySpan<char> name, out TValue value)
    {
        return Unbox(_names.Find(name), out value);
    }

    /// <summary>Gets the value of a name, or another one when the table does not have it.</summary>
    /// <param name="name">The name.</param>
    /// <param name="missing">The value for a name that the table does not have.</param>
    public TValue GetValueOrDefault(string name, TValue missing = default)
    {
        return Unbox(_names.Find(name), out TValue value) ? value : missing;
    }

    /// <summary>Finds the name of a value that only one name has.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The name, or <see langword="null"/> when no name has the value.</returns>
    public string? FindName(TValue value)
    {
        return _names.FindName(value);
    }

    private static bool Unbox(object? found, out TValue value)
    {
        if (found is null)
        {
            value = default;
            return false;
        }

        value = (TValue)found;
        return true;
    }
}

/// <summary>The part of a <see cref="NameTable{TValue}"/> that does not depend on the type of the values.</summary>
internal sealed class BoxedNames(StringComparer comparer)
{
    private readonly Dictionary<string, object> _names = new(comparer);
    private FrozenDictionary<string, object>? _frozen;

    public int Count => _names.Count;

    public IEnumerable<string> Names => _names.Keys;

    // Two threads that come first both freeze the same content.
    private FrozenDictionary<string, object> Frozen => _frozen ??= _names.ToFrozenDictionary(_names.Comparer);

    public void Add(string name, object value)
    {
        _names.Add(name, value);
        _frozen = null;
    }

    public bool TryAdd(string name, object value)
    {
        _frozen = null;
        return _names.TryAdd(name, value);
    }

    public void Set(string name, object value)
    {
        _names[name] = value;
        _frozen = null;
    }

    public object? Find(string name)
    {
        return Frozen.GetValueOrDefault(name);
    }

    public object? Find(ReadOnlySpan<char> name)
    {
        return Frozen.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out object? value) ? value : null;
    }

    public string? FindName(object value)
    {
        foreach (KeyValuePair<string, object> pair in _names)
        {
            if (value.Equals(pair.Value))
            {
                return pair.Key;
            }
        }

        return null;
    }
}
