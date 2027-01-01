// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;

namespace PowerSharp.Primitives.Limits;

/// <summary>Keeps a few large arrays of the process, of every element type, for the next operation.</summary>
/// <remarks>
/// The shared pool of the framework keeps up to 32 arrays of each size for each processor, which was 250 MB after one deck and 2 GB after eight at a
/// time (NFR-NFR-123). Here the limit is one for the process (<see cref="MaxIdleBytes"/>). When it is reached, the array that has taken the most room for the
/// longest time goes to the garbage collector: its size times the arrays that came back since it did. So a surface does not drive out the small arrays that
/// each page needs again, and a large array of an earlier operation does not take the place of the surfaces in use.
/// What goes to the garbage collector can still be taken until it is collected: only weak references to it are kept, so it holds no memory that the collector wants. Without that, eight
/// pages at a time made 900 MB of new arrays for a deck of 50 slides, and a collection of generation 2 every few pages (NFR-NFR-105, NFR-NFR-121).
/// </remarks>
internal static class LargeArrayStore
{
    /// <summary>The fewest bytes of an array that is kept here: 1 MiB. Smaller ones come from the pool of the framework.</summary>
    internal const int MinBytes = 1024 * 1024;

    /// <summary>The most bytes that wait here in the whole process, whatever the number of threads: 32 MiB, two surfaces of 1920 x 1080.</summary>
    internal const long MaxIdleBytes = 32L * 1024 * 1024;

    // The arrays that are followed after they were dropped; 64 of 8 MiB are more than 16 pages at a time need.
    private const int MaxDropped = 64;

    private static readonly Lock s_gate = new();

    // In the order in which they came back. An array has 1 MiB or more, so that there are never more than 32.
    private static readonly List<(Array Array, long Bytes, long Time)> s_idle = [];

    // The references are used again, and a length of 0 says that there is no array.
    private static readonly (WeakReference<Array>? Array, int Length)[] s_dropped = new (WeakReference<Array>?, int)[MaxDropped];

    private static int s_nextDropped;
    private static long s_idleBytes;
    private static long s_returns;

    /// <summary>Gets the bytes that wait to be used again.</summary>
    internal static long IdleBytes
    {
        get
        {
            lock (s_gate)
            {
                return s_idleBytes;
            }
        }
    }

    /// <summary>Gives an array whose length is the next power of two; its content is not cleared.</summary>
    /// <typeparam name="T">The type of the elements.</typeparam>
    /// <param name="minimumLength">The elements that are needed.</param>
    /// <returns>The array.</returns>
    internal static T[] Rent<T>(int minimumLength)
    {
        int length = (int)Math.Min(BitOperations.RoundUpToPowerOf2((uint)minimumLength), (uint)Array.MaxLength);
        lock (s_gate)
        {
            for (int i = s_idle.Count - 1; i >= 0; i--)
            {
                // The exact type: the runtime takes an array of int for one of uint.
                (Array idle, long bytes, _) = s_idle[i];
                if (idle.Length == length && idle.GetType() == typeof(T[]))
                {
                    s_idle.RemoveAt(i);
                    s_idleBytes -= bytes;
                    return (T[])idle;
                }
            }

            if (TakeDropped<T>(length) is { } dropped)
            {
                return dropped;
            }
        }

        return GC.AllocateUninitializedArray<T>(length);
    }

    /// <summary>Takes an array back and drops others when there is no room for it.</summary>
    /// <typeparam name="T">The type of the elements.</typeparam>
    /// <param name="array">The array, which nobody uses any more.</param>
    /// <param name="clear">Whether its content is cleared.</param>
    internal static void Return<T>(T[] array, bool clear)
    {
        if (clear)
        {
            Array.Clear(array);
        }

        long bytes = (long)array.Length * Unsafe.SizeOf<T>();
        if (bytes > MaxIdleBytes)
        {
            return;
        }

        lock (s_gate)
        {
            s_returns++;
            while (s_idleBytes + bytes > MaxIdleBytes)
            {
                int dropped = FindDropped();
                s_idleBytes -= s_idle[dropped].Bytes;
                Follow(s_idle[dropped].Array);
                s_idle.RemoveAt(dropped);
            }

            s_idle.Add((array, bytes, s_returns));
            s_idleBytes += bytes;
        }
    }

    // The newest first: the older ones were collected more likely.
    private static T[]? TakeDropped<T>(int length)
    {
        for (int i = 1; i <= MaxDropped; i++)
        {
            ref (WeakReference<Array>? Array, int Length) slot = ref s_dropped[(s_nextDropped - i + MaxDropped) % MaxDropped];
            if (slot.Length != length)
            {
                continue;
            }

            if (!slot.Array!.TryGetTarget(out Array? array))
            {
                slot.Length = 0;
            }
            else if (array.GetType() == typeof(T[]))
            {
                slot.Length = 0;
                return (T[])array;
            }
        }

        return null;
    }

    // Takes a free place, or that of the oldest array.
    private static void Follow(Array array)
    {
        int index = s_nextDropped;
        for (int i = 0; i < MaxDropped && s_dropped[index].Length != 0; i++)
        {
            index = (index + 1) % MaxDropped;
        }

        ref (WeakReference<Array>? Array, int Length) slot = ref s_dropped[index];
        if (slot.Array is null)
        {
            slot.Array = new WeakReference<Array>(array);
        }
        else
        {
            slot.Array.SetTarget(array);
        }

        slot.Length = array.Length;
        s_nextDropped = (index + 1) % MaxDropped;
    }

    // The array with the largest product of size and waiting time; of equal ones that which came back first.
    private static int FindDropped()
    {
        int found = 0;
        long most = 0;
        for (int i = 0; i < s_idle.Count; i++)
        {
            long waste = s_idle[i].Bytes * (s_returns - s_idle[i].Time);
            if (waste > most)
            {
                most = waste;
                found = i;
            }
        }

        return found;
    }
}
