// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Primitives.Limits;

/// <summary>
/// The last arrays that were too large for a pool and were left to the garbage collector. Only weak references are kept, so an array is there until the next collection of its generation and holds no
/// memory that the collector wants.
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
internal static class DroppedArrays<T>
{
    private static readonly WeakReference<T[]>?[] s_slots = new WeakReference<T[]>?[4];
    private static uint s_next;

    /// <summary>Offers an array that nobody uses any more; it takes the place of the oldest one.</summary>
    /// <param name="array">The array.</param>
    public static void Add(T[] array)
    {
        uint slot = Interlocked.Increment(ref s_next) % (uint)s_slots.Length;
        Volatile.Write(ref s_slots[slot], new WeakReference<T[]>(array));
    }

    /// <summary>Takes an array of at least a length, and at most a quarter more, so that a budget is not charged for much that is not used.</summary>
    /// <param name="minimumLength">The number of elements that are needed.</param>
    /// <returns>The array, whose elements have any value, or <see langword="null"/> when there is none.</returns>
    public static T[]? Take(int minimumLength)
    {
        for (int i = 0; i < s_slots.Length; i++)
        {
            WeakReference<T[]>? slot = Volatile.Read(ref s_slots[i]);
            if (slot is not null
                && slot.TryGetTarget(out T[]? array)
                && array.Length >= minimumLength
                && array.Length - minimumLength <= minimumLength / 4
                && Interlocked.CompareExchange(ref s_slots[i], null, slot) == slot)
            {
                return array;
            }
        }

        return null;
    }
}
