// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.Logging;
using PowerSharp.AgentServer.Logging;

namespace PowerSharp.AgentServer.Hosting;

/// <summary>
/// Keeps the memory of the process within a limit (NFR-AGT-006). It looks each second. Near the limit it saves the workspaces that nobody has used for the longest time and takes them out of the
/// memory, until there is room again; they are loaded again on their next use. When that is not enough, because everything is in use, the server starts no more runs and takes no files for as long
/// as that is so. What goes on is never broken off.
/// </summary>
internal sealed class MemoryLimit : IAsyncDisposable
{
    /// <summary>The part of the limit from which workspaces are unloaded. The rest is room for what the runs need until the next look.</summary>
    internal const double NearLimit = 0.85;

    // Each look at what the unloading gave costs a full collection, which stops all threads.
    private const int UnloadsPerCollection = 8;

    private static readonly TimeSpan s_interval = TimeSpan.FromSeconds(1);

    // The time after collections until the next ones. When nothing could be unloaded, there is no hurry.
    private static readonly TimeSpan s_rest = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_longRest = TimeSpan.FromSeconds(30);

    private readonly long _limit;
    private readonly Func<bool, long> _measure;
    private readonly Func<CancellationToken, ValueTask<bool>> _unload;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _stop = new();
    private readonly PeriodicTimer _timer;
    private readonly Task _watch;
    private readonly Lazy<Task> _disposal;
    private long _collectedAt;
    private TimeSpan _rest = TimeSpan.Zero;
    private volatile bool _isFull;

    /// <summary>Starts to look.</summary>
    /// <param name="limit">The limit in bytes.</param>
    /// <param name="measure">Gets the memory of the process in bytes, on <see langword="true"/> after everything that is not used any more was given back.</param>
    /// <param name="unload">Unloads the workspace that is idle for the longest time; <see langword="false"/> when there is none.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The log.</param>
    internal MemoryLimit(long limit, Func<bool, long> measure, Func<CancellationToken, ValueTask<bool>> unload, TimeProvider clock, ILogger logger)
    {
        _limit = limit;
        _measure = measure;
        _unload = unload;
        _clock = clock;
        _logger = logger;
        _disposal = new Lazy<Task>(DisposeCoreAsync);
        _timer = new PeriodicTimer(s_interval, clock);
        _watch = WatchAsync();
    }

    /// <summary>Gets a value indicating whether the limit is reached although nothing more can be unloaded.</summary>
    internal bool IsFull => _isFull;

    /// <summary>Gets the limit that holds when none is configured: three quarters of the memory that the process may use, which in a container is that of the container.</summary>
    internal static long Default => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 4 * 3;

    /// <summary>Gets the memory of this process.</summary>
    /// <param name="collect">Whether the memory that is free inside the process goes back to the system first.</param>
    internal static long Measure(bool collect)
    {
        if (collect)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        }

        return Environment.WorkingSet;
    }

    /// <summary>Ends the looking and waits for a workspace that is being saved.</summary>
    public ValueTask DisposeAsync()
    {
        return new ValueTask(_disposal.Value);
    }

    /// <summary>Looks once.</summary>
    internal async Task CheckAsync(CancellationToken cancellationToken)
    {
        long near = (long)(_limit * NearLimit);
        long used = _measure(false);
        if (used > near && _clock.GetElapsedTime(_collectedAt) >= _rest)
        {
            // Much of it can be garbage, for which no workspace has to go.
            used = _measure(true);
            int unloaded = 0;
            bool hasMore = true;
            while (used > near && hasMore)
            {
                int before = unloaded;
                while (unloaded - before < UnloadsPerCollection && (hasMore = await _unload(cancellationToken)))
                {
                    unloaded++;
                }

                if (unloaded > before)
                {
                    used = _measure(true);
                }
            }

            _collectedAt = _clock.GetTimestamp();
            _rest = used > near ? s_longRest : s_rest;
            if (unloaded > 0)
            {
                ServerLog.WorkspacesUnloaded(_logger, unloaded, used, _limit);
            }
        }

        bool isFull = used > _limit;
        if (isFull && !_isFull)
        {
            ServerLog.MemoryFull(_logger, used, _limit);
        }

        _isFull = isFull;
    }

    private async Task WatchAsync()
    {
        try
        {
            while (await _timer.WaitForNextTickAsync(_stop.Token))
            {
                await CheckAsync(_stop.Token);
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            // The server stops.
        }
    }

    private async Task DisposeCoreAsync()
    {
        await _stop.CancelAsync();
        await _watch;
        _timer.Dispose();
        _stop.Dispose();
    }
}
