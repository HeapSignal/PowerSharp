// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;

namespace PowerSharp.Testing;

/// <summary>Reads how many bytes the objects that are still in use take, for tests and benchmarks of memory budgets.</summary>
/// <remarks>
/// <para>
/// <see cref="GC.GetTotalMemory(bool)"/> is not used, also not after a full collection: .NET 10.0.16 on macOS (Arm64) counts the objects of the
/// small object heap that survived a collection twice there, with the server and with the workstation collector, so that a 64-byte object reads as
/// 128 bytes. .NET 11.0.1 on the same computer does not. The report of the collection itself is right on both: the size of the heap after it
/// without the free space between the objects.
/// </para>
/// <para>The figure is that of the whole process, so a test that uses it must not run beside others (<c>[DoNotParallelize]</c>).</para>
/// </remarks>
public static class RetainedMemory
{
    private const int MaxRounds = 10;
    private const long Settled = 1024;

    /// <summary>Collects until a further collection frees less than 1 KB, and reads the size of what is left.</summary>
    /// <remarks>
    /// One collection is not enough: pools and finalizers let go of objects only after it, which would be freed between two readings and make the
    /// objects that a test keeps look smaller than they are.
    /// </remarks>
    /// <returns>The bytes of all objects in use, in every generation and in the large and pinned object heaps.</returns>
    public static long Read()
    {
        // What the finalizers of the first collection let go of is freed by the next one, with which every reading begins.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        long bytes = ReadOnce();
        for (int round = 1; round < MaxRounds; round++)
        {
            long before = bytes;
            bytes = ReadOnce();
            if (before - bytes < Settled)
            {
                break;
            }
        }

        return bytes;
    }

    /// <summary>Reads how many bytes an object keeps in use: the process with it, less the process without it.</summary>
    /// <remarks>
    /// A pool that gives buffers of earlier work back meanwhile makes the object look smaller or larger than it is. Then the process has another size after the object than before it,
    /// and the measurement is repeated.
    /// </remarks>
    /// <param name="create">Makes the object. The caller holds it nowhere else.</param>
    /// <param name="tolerance">The bytes by which the process may differ before and after.</param>
    /// <returns>The bytes; those of the fifth measurement when the process never comes to rest.</returns>
    public static long Of(Func<IDisposable> create, long tolerance)
    {
        ArgumentNullException.ThrowIfNull(create);
        const int Attempts = 5;
        long before = Read();
        for (int attempt = 1; ; attempt++)
        {
            long held = ReadWith(create);
            long after = Read();
            if (Math.Abs(after - before) <= tolerance || attempt == Attempts)
            {
                return held - after;
            }

            before = after;
        }
    }

    // Not inlined, so that nothing holds the object after it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long ReadWith(Func<IDisposable> create)
    {
        using IDisposable held = create();
        long bytes = Read();
        GC.KeepAlive(held);
        return bytes;
    }

    private static long ReadOnce()
    {
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GCMemoryInfo info = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        return info.HeapSizeBytes - info.FragmentedBytes;
    }
}
