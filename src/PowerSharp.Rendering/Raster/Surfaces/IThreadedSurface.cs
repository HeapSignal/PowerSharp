// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Raster.Surfaces;

/// <summary>A surface whose rows several threads may fill and read at a time, each thread its own rows.</summary>
internal interface IThreadedSurface
{
    /// <summary>Gets the most threads that work on the surface: one until <see cref="AllowThreads"/> is called.</summary>
    int Threads { get; }

    /// <summary>Lets several threads work on the surface, but no more than the engine has for a page.</summary>
    /// <param name="most">The threads that the caller has for the page.</param>
    void AllowThreads(int most);
}
