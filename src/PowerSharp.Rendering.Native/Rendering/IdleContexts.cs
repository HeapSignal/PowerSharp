// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Threading;
using PowerSharp.Rendering.Native.Interop;

namespace PowerSharp.Rendering.Native.Rendering;

/// <summary>
/// Keeps the contexts that the backends of a factory have given back, for the next backend with the same options. A deck that is rendered with
/// one call for each picture has a backend for each call; without this every one of them starts and ends the worker threads of the core and
/// rasterizes the glyphs of the deck again.
/// </summary>
/// <remarks>
/// A context depends on nothing but its options: what it keeps shows in the time of a page, never in its pixels or its status. One with which a call failed is not kept. The core frees the
/// buffers of a context that hold much, so <see cref="MaxIdle"/> also bounds the memory. An idle context is destroyed when a later one takes
/// its place, when this object is collected, or at the exit of the process.
/// </remarks>
internal sealed class IdleContexts : INativeContextStore
{
    /// <summary>The most contexts that are kept.</summary>
    internal const int MaxIdle = 4;

    private readonly INativeContextStore _store;
    private readonly Lock _gate = new();

    // From the one that was given back first to the last one.
    private readonly List<(PsContextOptions Options, nint Handle)> _idle = [];
    private readonly Dictionary<nint, PsContextOptions> _used = [];
    private readonly EventHandler _onExit;
    private bool _closed;

    /// <summary>Initializes an instance without contexts.</summary>
    /// <param name="store">What makes the contexts.</param>
    internal IdleContexts(INativeContextStore store)
    {
        _store = store;

        // The event must not keep the object alive.
        var self = new WeakReference<IdleContexts>(this);
        _onExit = (_, _) =>
        {
            if (self.TryGetTarget(out IdleContexts? target))
            {
                target.Close();
            }
        };
        AppDomain.CurrentDomain.ProcessExit += _onExit;
    }

    /// <summary>Finalizes the object, which destroys its idle contexts.</summary>
    ~IdleContexts()
    {
        AppDomain.CurrentDomain.ProcessExit -= _onExit;
        Close();
    }

    /// <inheritdoc/>
    public PsStatus CreateContext(PsContextOptions options, out nint context)
    {
        lock (_gate)
        {
            for (int i = _idle.Count - 1; i >= 0; i--)
            {
                if (AreEqual(_idle[i].Options, options))
                {
                    context = _idle[i].Handle;
                    _idle.RemoveAt(i);
                    _used.Add(context, options);
                    return PsStatus.Ok;
                }
            }
        }

        PsStatus status = _store.CreateContext(options, out context);
        if (status == PsStatus.Ok)
        {
            lock (_gate)
            {
                _used[context] = options;
            }
        }

        return status;
    }

    /// <summary>Keeps a context, or destroys it when it cannot be used again.</summary>
    /// <param name="context">A context of <see cref="CreateContext"/> that no call uses.</param>
    public void DestroyContext(nint context)
    {
        nint surplus = context;
        lock (_gate)
        {
            // Without threads a render leaves nothing behind.
            if (_used.Remove(context, out PsContextOptions options) && !_closed && ParallelismPolicy.IsParallelismSupported)
            {
                _idle.Add((options, context));
                if (_idle.Count <= MaxIdle)
                {
                    return;
                }

                surplus = _idle[0].Handle;
                _idle.RemoveAt(0);
            }
        }

        _store.DestroyContext(surplus);
    }

    /// <summary>Has a context destroyed for good when it is given back, because a call with it failed.</summary>
    /// <param name="context">A context of <see cref="CreateContext"/>.</param>
    internal void Forget(nint context)
    {
        lock (_gate)
        {
            _ = _used.Remove(context);
        }
    }

    private static bool AreEqual(in PsContextOptions a, in PsContextOptions b)
    {
        return a.MaxThreads == b.MaxThreads
            && a.MaxPixels == b.MaxPixels
            && a.MaxLayerDepth == b.MaxLayerDepth
            && a.MaxLayerPixels == b.MaxLayerPixels
            && a.MaxIslandPixels == b.MaxIslandPixels
            && a.MemoryBudgetBytes == b.MemoryBudgetBytes
            && BitConverter.SingleToInt32Bits(a.MaxEffectRadiusPx) == BitConverter.SingleToInt32Bits(b.MaxEffectRadiusPx)
            && a.SimdOverride == b.SimdOverride
            && a.MaxDisplayListCommands == b.MaxDisplayListCommands
            && a.MaxDisplayListPathPoints == b.MaxDisplayListPathPoints
            && a.MaxDisplayListResourcesPerKind == b.MaxDisplayListResourcesPerKind
            && a.MaxSubListDepth == b.MaxSubListDepth;
    }

    private void Close()
    {
        (PsContextOptions Options, nint Handle)[] idle;
        lock (_gate)
        {
            _closed = true;
            idle = [.. _idle];
            _idle.Clear();
        }

        foreach ((_, nint handle) in idle)
        {
            _store.DestroyContext(handle);
        }
    }
}
