// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Benchmarks.Memory;

/// <summary>
/// The largest managed heap while something runs. A heap is largest when a collection begins, and the runtime tells how large it was then; a thread reads that after each collection. What is
/// allocated after the last one is added at the end. The report of a collection is used and not <see cref="GC.GetTotalMemory(bool)"/>, for the reason that <see cref="Testing.RetainedMemory"/> gives.
/// </summary>
internal sealed class PeakHeap : IDisposable
{
    private readonly long _start = Testing.RetainedMemory.Read();
    private readonly Thread _thread;
    private long _collection;
    private long _peak;
    private long _allocated;
    private volatile bool _stop;

    public PeakHeap()
    {
        _collection = GC.GetGCMemoryInfo(GCKind.Any).Index;
        _allocated = GC.GetTotalAllocatedBytes(precise: true);
        _thread = new Thread(Watch) { IsBackground = true, Name = "peak-heap", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    /// <summary>Ends the measurement.</summary>
    /// <returns>The bytes over what was there at the start.</returns>
    public long Stop()
    {
        _stop = true;
        _thread.Join();
        Read();

        // Without a collection everything that was allocated is still there.
        GCMemoryInfo last = GC.GetGCMemoryInfo(GCKind.Any);
        long since = GC.GetTotalAllocatedBytes(precise: true) - _allocated;
        return _peak == 0 ? since : Math.Max(_peak, last.HeapSizeBytes - last.FragmentedBytes) - _start;
    }

    public void Dispose()
    {
        _stop = true;
        _thread.Join();
    }

    private void Watch()
    {
        while (!_stop)
        {
            Read();
            Thread.Sleep(1);
        }
    }

    private void Read()
    {
        GCMemoryInfo info = GC.GetGCMemoryInfo(GCKind.Any);
        if (info.Index == _collection)
        {
            return;
        }

        _collection = info.Index;
        long before = 0;
        foreach (GCGenerationInfo generation in info.GenerationInfo)
        {
            before += generation.SizeBeforeBytes - generation.FragmentationBeforeBytes;
        }

        _peak = Math.Max(_peak, before);
    }
}
