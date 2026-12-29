// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>The memory of a render of the typical slide (T25.16.04, NFR-RAS-006).</summary>
/// <remarks>
/// The buffers of a render are charged to its budget, so the most that it holds at a time is the smallest budget that it can be done with. That is found by halving the interval, which needs
/// no counter in the library and gives the same number on every computer.
/// </remarks>
public static class RasterMemoryBenchmarks
{
    /// <summary>The bytes that a page may allocate on the managed heap, beside the pooled buffers.</summary>
    public const long AllocationBudgetBytes = 256 * 1024;

    private const long Step = 16 * 1024;

    /// <summary>Gets the most bytes of pooled buffers that a render may hold: three surfaces and 16 MiB.</summary>
    /// <param name="width">The width of the picture.</param>
    /// <param name="height">The height of the picture.</param>
    /// <returns>The budget in bytes.</returns>
    public static long PeakBudgetBytes(int width, int height)
    {
        return (3L * width * height * 4) + (16L * 1024 * 1024);
    }

    /// <summary>Measures the typical slide.</summary>
    /// <param name="width">The width of the picture.</param>
    /// <param name="runs">The renders whose allocations are counted; the smallest count is used, because a collection between two renders empties the pools of buffers.</param>
    /// <returns>The figures.</returns>
    public static RasterMemoryResult Measure(int width = 1920, int runs = 9)
    {
        DisplayList page = RasterBenchmarkScenes.Typical();
        RasterOptions options = RenderBenchmarks.Options(width);
        ManagedRasterBackend backend = RasterBenchmarkScenes.CreateBackend();
        (_, long allocated) = RasterTimer.Median(runs, () => RenderBenchmarks.Render(backend, page, options));
        int height;
        using (RenderedImage image = backend.Render(page, options))
        {
            height = image.Height;
        }

        long low = 0;
        long high = PeakBudgetBytes(width, height) * 4;
        while (high - low > Step)
        {
            long middle = low + ((high - low) / 2);
            if (FitsIn(page, options, middle))
            {
                high = middle;
            }
            else
            {
                low = middle;
            }
        }

        IReadOnlyList<string> types = allocated > AllocationBudgetBytes ? AllocatedTypes(() => RenderBenchmarks.Render(backend, page, options)) : [];
        return new RasterMemoryResult(high, PeakBudgetBytes(width, height), allocated, types);
    }

    /// <summary>Tells whether the page can be rendered with a budget of memory.</summary>
    /// <param name="page">The page.</param>
    /// <param name="options">The options of the picture.</param>
    /// <param name="bytes">The budget.</param>
    /// <returns><see langword="false"/> when a buffer did not fit in it.</returns>
    public static bool FitsIn(DisplayList page, RasterOptions options, long bytes)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server with { MemoryBudgetBytes = bytes }, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        var backend = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = RasterBenchmarkScenes.Pictures.Shared, Budget = budget });
        try
        {
            RenderBenchmarks.Render(backend, page, options);
            return true;
        }
        catch (ResourceLimitExceededException)
        {
            return false;
        }
    }

    /// <summary>Lists the types that an operation allocates most, from the samples that the runtime takes about every 100 KB.</summary>
    /// <param name="action">The operation.</param>
    /// <param name="runs">How often it runs.</param>
    /// <returns>The types with their shares, the largest first.</returns>
    public static IReadOnlyList<string> AllocatedTypes(Action action, int runs = 200)
    {
        ArgumentNullException.ThrowIfNull(action);
        using var samples = new AllocationSamples();
        for (int i = 0; i < runs; i++)
        {
            action();
        }

        samples.WaitForAll();
        return samples.Report();
    }

    // Its samples come after those of the operation.
    private readonly record struct LastSample(long Value);

    private sealed class AllocationSamples : EventListener
    {
        // The garbage collector's events; an allocation tick has the verbose level.
        private const EventKeywords Collector = (EventKeywords)1;

        private readonly ConcurrentDictionary<string, long> _bytes = new(StringComparer.Ordinal);

        // The runtime delivers its events on a thread of its own, a little later. An array of more than 100 KB always gives one.
        internal void WaitForAll()
        {
            long started = Stopwatch.GetTimestamp();
            while (!_bytes.Keys.Any(static type => type.Contains(nameof(LastSample), StringComparison.Ordinal)) && Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(5))
            {
                GC.KeepAlive(new LastSample[32_768]);
                Thread.Sleep(10);
            }

            foreach (string type in _bytes.Keys.Where(static type => type.Contains(nameof(LastSample), StringComparison.Ordinal)))
            {
                _ = _bytes.TryRemove(type, out _);
            }
        }

        internal IReadOnlyList<string> Report()
        {
            long total = Math.Max(1, _bytes.Values.Sum());
            return [.. _bytes.OrderByDescending(static entry => entry.Value).ThenBy(static entry => entry.Key, StringComparer.Ordinal).Take(15).Select(entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Key}: {(double)entry.Value / total:P1}"))];
        }

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name == "Microsoft-Windows-DotNETRuntime")
            {
                EnableEvents(eventSource, EventLevel.Verbose, Collector);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            // The base constructor enables the events, so that one can come before the fields of this class are set.
            if (_bytes is null || eventData.EventName?.StartsWith("GCAllocationTick", StringComparison.Ordinal) != true || eventData.PayloadNames is not { } names || eventData.Payload is not { } payload)
            {
                return;
            }

            int type = names.IndexOf("TypeName");
            int amount = names.IndexOf("AllocationAmount64");
            if (type >= 0 && amount >= 0 && payload[type] is string name)
            {
                long bytes = Convert.ToInt64(payload[amount], CultureInfo.InvariantCulture);
                _ = _bytes.AddOrUpdate(name, bytes, (_, sum) => sum + bytes);
            }
        }
    }
}

/// <summary>The result of <see cref="RasterMemoryBenchmarks.Measure"/>.</summary>
/// <param name="PeakPooledBytes">The most bytes of pooled buffers that a render holds at a time, to 16 KB.</param>
/// <param name="PeakBudgetBytes">The budget of them.</param>
/// <param name="AllocatedBytes">The bytes that a render allocates on the managed heap after warm-up.</param>
/// <param name="AllocatedTypes">The types that are allocated most, when there are too many bytes.</param>
public sealed record RasterMemoryResult(long PeakPooledBytes, long PeakBudgetBytes, long AllocatedBytes, IReadOnlyList<string> AllocatedTypes)
{
    /// <summary>Gets a value indicating whether both budgets are kept.</summary>
    public bool WithinBudget => PeakPooledBytes <= PeakBudgetBytes && AllocatedBytes < RasterMemoryBenchmarks.AllocationBudgetBytes;

    /// <inheritdoc />
    public override string ToString()
    {
        string types = AllocatedTypes.Count == 0 ? string.Empty : "; " + string.Join(", ", AllocatedTypes);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"NFR-RAS-006 typical slide: at most {PeakPooledBytes} pooled bytes (budget {PeakBudgetBytes}), {AllocatedBytes} bytes allocated (budget {RasterMemoryBenchmarks.AllocationBudgetBytes}){types}");
    }
}
