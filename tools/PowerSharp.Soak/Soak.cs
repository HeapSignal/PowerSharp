// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using PowerSharp.Export.Pdf;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Soak;

/// <summary>What a run does.</summary>
/// <param name="Duration">How long it runs.</param>
/// <param name="WarmUp">The time at the start whose samples are not judged.</param>
/// <param name="Interval">The time between two samples.</param>
/// <param name="Workers">How many decks are in work at the same time.</param>
internal sealed record SoakSettings(TimeSpan Duration, TimeSpan WarmUp, TimeSpan Interval, int Workers)
{
    /// <summary>Gets the settings of spec 35 section 6.3 for a duration: a sample each minute, and the first hour is the warm-up. A shorter run has a third as warm-up, and more samples.</summary>
    public static SoakSettings For(TimeSpan duration)
    {
        const int FewestSamples = 60;
        TimeSpan warmUp = duration / 3 < TimeSpan.FromHours(1) ? duration / 3 : TimeSpan.FromHours(1);
        TimeSpan interval = duration / FewestSamples < TimeSpan.FromMinutes(1) ? duration / FewestSamples : TimeSpan.FromMinutes(1);
        return new SoakSettings(duration, warmUp, interval, 2);
    }
}

/// <summary>What a run found.</summary>
/// <param name="Samples">The samples.</param>
/// <param name="Verdict">The judgement of the trends.</param>
/// <param name="Failures">The exceptions, and the decks whose output changed.</param>
internal sealed record SoakResult(IReadOnlyList<SoakSample> Samples, SoakVerdict Verdict, IReadOnlyList<string> Failures)
{
    public bool Passed => Verdict.Passed && Failures.Count == 0;
}

/// <summary>The procedure of spec 35 section 6.3: decks are loaded, drawn, exported to PDF and disposed for hours in one process.</summary>
internal static class Soak
{
    private const int MaxFailures = 20;

    /// <summary>Runs the work until the time is over.</summary>
    /// <param name="decks">The names of the decks.</param>
    /// <param name="work">Works on a deck and gives a hash of what came out; the same deck has to give the same hash each time.</param>
    /// <param name="settings">What the run does.</param>
    /// <param name="sampled">Is told each sample.</param>
    /// <param name="measure">Measures the process; a test gives its own.</param>
    /// <param name="idlePool">Counts the workers that the thread pool keeps without work (<see cref="FewestPoolThreads"/>), before the work and after it, or <see langword="null"/> not to judge them.</param>
    /// <param name="clock">Tells how long the run has lasted; a test gives its own, so that the number of samples does not depend on the computer.</param>
    /// <returns>The samples and the judgement.</returns>
    public static SoakResult Run(IReadOnlyList<string> decks, Func<string, string> work, SoakSettings settings, Action<SoakSample>? sampled = null, Func<TimeSpan, long, SoakSample>? measure = null, Func<int>? idlePool = null, TimeProvider? clock = null)
    {
        ArgumentOutOfRangeException.ThrowIfZero(decks.Count);
        measure ??= Measure;
        clock ??= TimeProvider.System;
        var failures = new ConcurrentQueue<string>();
        var hashes = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        var samples = new List<SoakSample>();
        long rounds = 0;
        long next = -1;
        using var stop = new CancellationTokenSource();

        // A worker holds it for reading while it works on a deck, and a sample is taken while no deck is open: the decks that are open are hundreds of megabytes that differ from sample to sample.
        using var idle = new ReaderWriterLockSlim();

        int poolBefore = idlePool?.Invoke() ?? 0;

        // Every deck once before the clock starts, so that what is loaded on first use is there.
        foreach (string deck in decks)
        {
            WorkOn(deck);
        }

        long started = clock.GetTimestamp();
        Thread[] workers = [.. Enumerable.Range(0, settings.Workers).Select(_ => new Thread(Work) { IsBackground = true })];
        Array.ForEach(workers, static worker => worker.Start());
        while (clock.GetElapsedTime(started) is var elapsed && elapsed < settings.Duration && failures.Count < MaxFailures)
        {
            TimeSpan rest = settings.Duration - elapsed;
            Thread.Sleep(rest < settings.Interval ? rest : settings.Interval);
            long atWork = Environment.WorkingSet;
            idle.EnterWriteLock();
            SoakSample sample;
            try
            {
                sample = measure(clock.GetElapsedTime(started), Interlocked.Read(ref rounds)) with { AtWork = atWork };
            }
            finally
            {
                idle.ExitWriteLock();
            }

            samples.Add(sample);
            sampled?.Invoke(sample);
        }

        stop.Cancel();
        Array.ForEach(workers, static worker => worker.Join());
        return new SoakResult(samples, SoakVerdict.Of(samples, settings.WarmUp, (poolBefore, idlePool?.Invoke() ?? 0)), [.. failures]);

        void Work()
        {
            while (!stop.IsCancellationRequested && failures.Count < MaxFailures)
            {
                idle.EnterReadLock();
                try
                {
                    WorkOn(decks[(int)(Interlocked.Increment(ref next) % decks.Count)]);
                }
                finally
                {
                    idle.ExitReadLock();
                }
            }
        }

        void WorkOn(string deck)
        {
            try
            {
                string hash = work(deck);
                if (hashes.GetOrAdd(deck, hash) != hash)
                {
                    failures.Enqueue(deck + ": other output than the first time.");
                }
            }
#pragma warning disable CA1031 // The run reports every exception; none may end the process.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                failures.Enqueue(deck + ": " + exception);
            }

            _ = Interlocked.Increment(ref rounds);
        }
    }

    /// <summary>Loads a deck, draws every slide as PNG, exports it to PDF and disposes it.</summary>
    /// <param name="path">The file.</param>
    /// <returns>A hash of everything that was written.</returns>
    public static string Process(string path)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var presentation = Presentation.Load(path);
        var render = new RenderOptions { Time = FixedTime.Instance };
        foreach (Slide slide in presentation.Slides)
        {
            using RenderedImage image = slide.RenderToImage(render: render);
            using var png = new MemoryStream();
            image.Save(png, RasterFormat.Png);
            hash.AppendData(png.GetBuffer(), 0, (int)png.Length);
        }

        using var pdf = new MemoryStream();
        _ = presentation.SaveAsPdf(pdf, new PdfExportOptions { Rendering = render });
        hash.AppendData(pdf.GetBuffer(), 0, (int)pdf.Length);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>
    /// Measures this process. The working set is read after a full, compacting collection that returns free pages: between two collections it rises and falls by the hundred megabytes with what was drawn last,
    /// and the collector keeps free pages for later, so that a line through the raw values rises or falls by chance. The C library keeps free pages of its own (<see cref="NativeHeap"/>), which go back
    /// too. What is left after that is what the process holds on to. The managed heap is read from the report of the collection, because <see cref="GC.GetTotalMemory(bool)"/> has in it what was made since.
    /// </summary>
    public static SoakSample Measure(TimeSpan elapsed, long rounds)
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GCMemoryInfo collection = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        long native = NativeHeap.Trim();
        long live = collection.HeapSizeBytes - collection.FragmentedBytes;
        process.Refresh();
        string descriptors = OperatingSystem.IsLinux() ? "/proc/self/fd" : "/dev/fd";
        int handles = OperatingSystem.IsWindows() ? process.HandleCount : Directory.EnumerateFileSystemEntries(descriptors).Count();
        return new SoakSample(elapsed, process.WorkingSet64, live, handles, process.Threads.Count, rounds, PoolThreads: ThreadPool.ThreadCount) { Free = collection.FragmentedBytes, Committed = collection.TotalCommittedBytes, Native = native };
    }

    /// <summary>
    /// Counts the workers that the thread pool keeps while there is no work. A worker without work ends after 20 seconds, so what is left are those that timers use now and then, and those that wait
    /// for something that never comes.
    /// </summary>
    /// <param name="time">How long to look; the pool lets its workers go one after another.</param>
    /// <param name="enough">The number at which it stops looking, because the caller needs no smaller one.</param>
    /// <returns>The smallest number in that time.</returns>
    internal static int FewestPoolThreads(TimeSpan time, int enough = 0)
    {
        long started = Stopwatch.GetTimestamp();
        int fewest = ThreadPool.ThreadCount;
        while (fewest > enough && Stopwatch.GetElapsedTime(started) < time)
        {
            Thread.Sleep(100);
            fewest = Math.Min(fewest, ThreadPool.ThreadCount);
        }

        return fewest;
    }

    // A deck with a date field looks the same all day and night.
    private sealed class FixedTime : TimeProvider
    {
        public static readonly FixedTime Instance = new();

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        }
    }
}
