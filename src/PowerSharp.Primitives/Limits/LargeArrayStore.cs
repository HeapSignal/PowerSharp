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
/// </remarks>
internal static class LargeArrayStore
{
    /// <summary>The fewest bytes of an array that is kept here: 1 MiB. Smaller ones come from the pool of the framework.</summary>
    internal const int MinBytes = 1024 * 1024;

    /// <summary>The most bytes that wait here in the whole process, whatever the number of threads: 32 MiB, two surfaces of 1920 x 1080.</summary>
    internal const long MaxIdleBytes = 32L * 1024 * 1024;

    private static readonly Lock s_gate = new();

    // In the order in which they came back. An array has 1 MiB or more, so that there are never more than 32.
    private static readonly List<(Array Array, long Bytes, long Time)> s_idle = [];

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
                s_idle.RemoveAt(dropped);
            }

            s_idle.Add((array, bytes, s_returns));
            s_idleBytes += bytes;
        }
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
