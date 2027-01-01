// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Makes results on several threads and hands them out in their order on the thread that asks for them. No more than the degree of parallelism are made at a time, and no more than the length of the
/// window are made or wait, so a slow taker holds the others back.
/// </summary>
/// <remarks>
/// A thread makes one result after the other as long as there is one: pages differ much in their time, and starting a thread for each costs as much as a small page (NFR-SCN-002). The result that is asked
/// for is made on the asking thread when no other has begun it, so this never waits for a place in the thread pool.
/// </remarks>
/// <typeparam name="T">The result: a page or its file.</typeparam>
internal sealed class PagesAhead<T> : IDisposable
{
    // Monitor and not Lock: the thread that asks waits for a result with it.
    private readonly object _gate = new();
    private readonly int _count;
    private readonly int _degree;
    private readonly Func<int, T> _make;
    private readonly Action<T>? _discard;
    private readonly CancellationToken _ct;
    private readonly Result[] _ring;

    // Those before _taken were asked for, and the work on those before _next has begun. Nothing after a failure is begun.
    private int _taken;
    private int _next;
    private int _end;
    private int _workers;
    private int _running;
    private int _awaited = -1;
    private bool _stopped;

    /// <summary>Creates the results, of which none is made before the first one is asked for.</summary>
    /// <param name="count">The number of results.</param>
    /// <param name="degree">The most that are made at a time; at least 1.</param>
    /// <param name="window">The most that are made or wait; at least <paramref name="degree"/>.</param>
    /// <param name="make">Makes a result, on any thread.</param>
    /// <param name="discard">Releases a result that nobody takes, on the thread that asks; <see langword="null"/> when there is nothing to release.</param>
    /// <param name="ct">A token that is looked at before each result.</param>
    internal PagesAhead(int count, int degree, int window, Func<int, T> make, Action<T>? discard, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(degree, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(window, degree);
        _count = count;
        _end = count;
        _degree = degree;
        _make = make;
        _discard = discard;
        _ct = ct;
        _ring = new Result[Math.Min(window, count)];
    }

    private int Limit => _stopped ? 0 : Math.Min(_end, _taken + _ring.Length);

    /// <summary>Waits for a result, or makes it. The caller owns it then.</summary>
    /// <param name="index">The place of the result: 0 at the first call, and one more at each.</param>
    /// <returns>The result. What making it threw is thrown here, so it is always the failure of the first result that has one.</returns>
    internal T Take(int index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _count);
        bool isOwn;
        lock (_gate)
        {
            _taken = index;

            // All before it were taken, so nothing else is being made.
            isOwn = _next == index;
            if (isOwn)
            {
                _next++;
                _running++;
            }

            // The workers that were started and have not begun anything will take one each.
            int others = isOwn ? _degree - 1 : _degree;
            int waiting = _workers - (_running - (isOwn ? 1 : 0));
            while (_workers < others && _next + waiting < Limit)
            {
                _workers++;
                waiting++;
                _ = Task.Run(Work, CancellationToken.None);
            }
        }

        if (isOwn)
        {
            Result made = Make(index);
            lock (_gate)
            {
                Keep(index, made);
            }
        }

        Result result;
        lock (_gate)
        {
            ref Result slot = ref _ring[index % _ring.Length];
            while (!slot.IsMade)
            {
                _awaited = index;
                _ = Monitor.Wait(_gate);
            }

            _awaited = -1;
            result = slot;
            slot = default;
            _taken = index + 1;
        }

        result.Failure?.Throw();
        return result.Value!;
    }

    /// <summary>Waits for what is being made, begins nothing more and releases what nobody took. A worker that comes later finds nothing to do.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _stopped = true;
            while (_running > 0)
            {
                _ = Monitor.Wait(_gate);
            }
        }

        for (int i = 0; i < _ring.Length; i++)
        {
            Result left = _ring[(_taken + i) % _ring.Length];
            _ring[(_taken + i) % _ring.Length] = default;
            if (left is { IsMade: true, Failure: null })
            {
                _discard?.Invoke(left.Value!);
            }
        }
    }

    private void Work()
    {
        int index = -1;
        Result made = default;
        while (true)
        {
            lock (_gate)
            {
                if (index >= 0)
                {
                    Keep(index, made);
                }

                if (_next >= Limit || _running >= _degree)
                {
                    _workers--;
                    return;
                }

                index = _next++;
                _running++;
            }

            made = Make(index);
        }
    }

    private Result Make(int index)
    {
        try
        {
            _ct.ThrowIfCancellationRequested();
            return new Result(true, _make(index), null);
        }
        catch (Exception exception)
        {
            // Kept, not swallowed: it is thrown to the one who asks for this result.
            return new Result(true, default, ExceptionDispatchInfo.Capture(exception));
        }
    }

    private void Keep(int index, Result made)
    {
        _running--;
        _ring[index % _ring.Length] = made;
        if (made.Failure is not null)
        {
            _end = Math.Min(_end, index + 1);
        }

        if (_awaited == index || (_stopped && _running == 0))
        {
            Monitor.PulseAll(_gate);
        }
    }

    private readonly record struct Result(bool IsMade, T? Value, ExceptionDispatchInfo? Failure);
}
