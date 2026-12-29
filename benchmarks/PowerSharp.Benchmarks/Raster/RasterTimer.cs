// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>Times of one thread after warm-up, as the budgets of spec 25 ask for: the median of the runs.</summary>
internal static class RasterTimer
{
    /// <summary>Times an operation.</summary>
    /// <param name="runs">The timed runs.</param>
    /// <param name="action">The operation.</param>
    /// <param name="warmup">The runs before them.</param>
    /// <returns>The median time in milliseconds, and the bytes that the thread allocated in the run that allocated least.</returns>
    internal static (double Milliseconds, long Bytes) Median(int runs, Action action, int warmup = 3)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(runs, 1);
        for (int i = 0; i < warmup; i++)
        {
            action();
        }

        double[] times = new double[runs];
        long bytes = long.MaxValue;
        for (int i = 0; i < runs; i++)
        {
            (times[i], long allocated) = Time(action);
            bytes = Math.Min(bytes, allocated);
        }

        return (MedianOf(times), bytes);
    }

    /// <summary>Times two operations in turn, so that a change of the load of the computer meets both.</summary>
    /// <param name="runs">The timed runs of each.</param>
    /// <param name="first">The first operation.</param>
    /// <param name="second">The second operation.</param>
    /// <param name="warmup">The runs of each before them.</param>
    /// <returns>The median times in milliseconds.</returns>
    internal static (double First, double Second) Compare(int runs, Action first, Action second, int warmup = 3)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(runs, 1);
        double[] times = new double[runs];
        double[] others = new double[runs];
        for (int i = -warmup; i < runs; i++)
        {
            double time = Time(first).Milliseconds;
            double other = Time(second).Milliseconds;
            if (i >= 0)
            {
                (times[i], others[i]) = (time, other);
            }
        }

        return (MedianOf(times), MedianOf(others));
    }

    private static (double Milliseconds, long Bytes) Time(Action action)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        action();
        double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return (elapsed, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static double MedianOf(double[] times)
    {
        Array.Sort(times);
        int middle = times.Length / 2;
        return times.Length % 2 == 1 ? times[middle] : (times[middle - 1] + times[middle]) / 2.0;
    }
}
