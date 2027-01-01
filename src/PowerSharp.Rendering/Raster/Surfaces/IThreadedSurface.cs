// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Rendering.Raster.Surfaces;

/// <summary>A surface whose rows several threads may fill and read at a time, each thread its own rows.</summary>
internal interface IThreadedSurface
{
    /// <summary>Gets the most threads that work on the surface: one until <see cref="AllowThreads"/> is called.</summary>
    int Threads { get; }

    /// <summary>Lets several threads work on the surface, but no more than the engine has for a page.</summary>
    /// <param name="most">The threads that the caller has for the page.</param>
    void AllowThreads(int most);

    /// <summary>Calls <paramref name="work"/> with the first row and the one after the last of each part, on the threads that the surface has.</summary>
    /// <param name="work">What is done with the rows; its result must not depend on how they are divided.</param>
    /// <param name="ct">A token that stops the parts that have not begun.</param>
    void ForRows(Action<int, int> work, CancellationToken ct);
}
