// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>For figures that compare two operations. Both take turns there, because two separate measurements can vary by more than what is compared.</summary>
internal static class Timing
{
    public static double Milliseconds(Action action)
    {
        long start = Stopwatch.GetTimestamp();
        action();
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    /// <summary>Sorts the times and gives the middle one.</summary>
    public static double Median(double[] times)
    {
        Array.Sort(times);
        return times[times.Length / 2];
    }
}
