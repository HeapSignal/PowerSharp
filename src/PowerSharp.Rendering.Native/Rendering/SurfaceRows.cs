// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Threading;

namespace PowerSharp.Rendering.Native.Rendering;

/// <summary>Divides the rows of a surface between threads (NFR-NAT-002). The raster namespace has none within a page (FR-RAS-350), so it asks the surface.</summary>
internal static class SurfaceRows
{
    /// <summary>The least pixels for which another thread is worth the time that it takes to wake.</summary>
    internal const int PixelsPerThread = 1 << 19;

    /// <summary>Calls <paramref name="work"/> with the first row and the one after the last of each part, on several threads when the surface is large enough.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The number of rows.</param>
    /// <param name="threads">The most threads.</param>
    /// <param name="work">What is done with the rows; its result must not depend on how they are divided.</param>
    /// <param name="ct">A token that stops the parts that have not begun.</param>
    internal static void ForEach(int width, int height, int threads, Action<int, int> work, CancellationToken ct)
    {
        int parts = (int)Math.Clamp((long)width * height / PixelsPerThread, 1, Math.Min(threads, height));
        if (parts < 2)
        {
            work(0, height);
            return;
        }

        int[] firsts = new int[parts];
        for (int i = 0; i < parts; i++)
        {
            firsts[i] = (int)((long)height * i / parts);
        }

        ParallelismPolicy.ForEach(firsts, parts, (first, index) => work(first, index + 1 < parts ? firsts[index + 1] : height), ct);
    }
}
