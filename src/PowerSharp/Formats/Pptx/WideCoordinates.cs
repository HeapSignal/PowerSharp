// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The coordinates of a file beyond 32 bits. The schema allows them (<c>ST_Coordinate</c>, <c>ST_PositiveCoordinate</c>), but PowerPoint keeps these types to 32 bits and repairs a file with a larger value (D9 of
/// spec 04 section 5.4, measured in PowerPoint 16.118.1 for macOS), so the writer cuts at that limit. A value that the file has and nobody changed stays: the readers note it here and the writer asks for it.
/// </summary>
internal sealed class WideCoordinates
{
    /// <summary>The smallest coordinate that PowerPoint takes.</summary>
    internal const long Minimum = int.MinValue;

    /// <summary>The largest coordinate that PowerPoint takes.</summary>
    internal const long Maximum = int.MaxValue;

    // The writers of a save get its operation and nothing else in common; each of them, however deep, finds the values of the file there.
    private static readonly ConditionalWeakTable<OperationScope, WideCoordinates> s_operations = new();

    // Parts are read on several threads.
    private readonly ConcurrentDictionary<long, bool> _read = new();

    /// <summary>Gets the values for the readers and writers of an operation.</summary>
    /// <param name="scope">The operation.</param>
    internal void AttachTo(OperationScope scope)
    {
        s_operations.AddOrUpdate(scope, this);
    }

    /// <summary>Notes a value of the file when it is beyond the limit.</summary>
    /// <param name="scope">The operation that reads.</param>
    /// <param name="emu">The value.</param>
    internal static void Note(OperationScope scope, long emu)
    {
        if (emu is < Minimum or > Maximum)
        {
            _ = (Find(scope) ?? s_operations.GetValue(scope, static _ => new WideCoordinates()))._read.TryAdd(emu, true);
        }
    }

    /// <summary>Gets the value to write.</summary>
    /// <param name="scope">The operation that writes.</param>
    /// <param name="value">The value of the model.</param>
    /// <param name="type">The type of the attribute.</param>
    /// <returns><paramref name="value"/>, or the limit when it is beyond it and the file did not have it.</returns>
    internal static Length Limit(OperationScope scope, Length value, CoordinateType type)
    {
        return value.Emu is >= Minimum and <= Maximum
            || type is not (CoordinateType.Coordinate or CoordinateType.CoordinateUnqualified or CoordinateType.PositiveCoordinate)
            || (Find(scope) is { } known && known._read.ContainsKey(value.Emu))
            ? value
            : new Length(Math.Clamp(value.Emu, Minimum, Maximum));
    }

    private static WideCoordinates? Find(OperationScope scope)
    {
        for (OperationScope? operation = scope; operation is not null; operation = operation.Parent)
        {
            if (s_operations.TryGetValue(operation, out WideCoordinates? known))
            {
                return known;
            }
        }

        return null;
    }
}
