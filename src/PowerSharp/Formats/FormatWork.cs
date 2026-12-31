// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Threading;

namespace PowerSharp.Formats;

/// <summary>
/// Runs the work of a reader or a writer for its asynchronous method: on a thread of the pool, or right away where there is only one thread. In a browser the pool would run it on that thread later,
/// so code that waits for it, such as the copy of a template, would wait forever.
/// </summary>
internal static class FormatWork
{
    /// <summary>Runs a save.</summary>
    /// <param name="work">The work.</param>
    /// <param name="cancellationToken">Cancels work that has not started.</param>
    /// <returns>A task that has the failure of the work, which is never thrown here.</returns>
    public static ValueTask Run(Action work, CancellationToken cancellationToken)
    {
        return new ValueTask(ParallelismPolicy.IsParallelismSupported ? Task.Run(work, cancellationToken) : Now(() => { work(); return true; }, cancellationToken));
    }

    /// <summary>Runs a load.</summary>
    /// <typeparam name="T">What the work gives.</typeparam>
    /// <param name="work">The work.</param>
    /// <param name="cancellationToken">Cancels work that has not started.</param>
    /// <returns>A task that has the result or the failure of the work, which is never thrown here.</returns>
    public static ValueTask<T> Run<T>(Func<T> work, CancellationToken cancellationToken)
    {
        return new ValueTask<T>(ParallelismPolicy.IsParallelismSupported ? Task.Run(work, cancellationToken) : Now(work, cancellationToken));
    }

    /// <summary>Runs the work on this thread. The task is complete when the method returns.</summary>
    /// <typeparam name="T">What the work gives.</typeparam>
    /// <param name="work">The work.</param>
    /// <param name="cancellationToken">Cancels work that has not started.</param>
    /// <returns>The completed task.</returns>
    internal static Task<T> Now<T>(Func<T> work, CancellationToken cancellationToken)
    {
        // The task keeps a failure or a cancellation as its state, as Task.Run does.
        var start = new Task<T>(work, cancellationToken);
        if (!start.IsCanceled)
        {
            start.RunSynchronously(TaskScheduler.Default);
        }

        return start;
    }
}
