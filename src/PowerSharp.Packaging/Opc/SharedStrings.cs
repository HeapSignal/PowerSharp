// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Threading;

namespace PowerSharp.Packaging.Opc;

/// <summary>Gives one string for equal relationship types and content types: a package names a dozen of them, each hundreds of times.</summary>
internal static class SharedStrings
{
    // More types than packages use, and longer ones than the standards name; what does not fit stays as it was read.
    private const int MaxCount = 256;
    private const int MaxLength = 160;

    private static ConcurrentDictionary<string, string>? s_strings;

    /// <summary>Gets the string to keep for one that was read.</summary>
    /// <param name="value">The string.</param>
    /// <returns>An equal string.</returns>
    public static string Get(string value)
    {
        if (value.Length > MaxLength)
        {
            return value;
        }

        ConcurrentDictionary<string, string> strings = LazyInitializer.EnsureInitialized(ref s_strings, static () => new ConcurrentDictionary<string, string>(1, 31, StringComparer.Ordinal));
        if (strings.TryGetValue(value, out string? known))
        {
            return known;
        }

        return strings.Count < MaxCount ? strings.GetOrAdd(value, value) : value;
    }
}
