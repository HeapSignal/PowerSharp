// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;

namespace PowerSharp.Rendering.Raster.Surfaces;

/// <summary>A surface that can give its buffer away, so that the pixels of a page become the image without a copy.</summary>
internal interface IHandoverSurface
{
    /// <summary>Gives the pixels away. The surface has none after that, and disposing it does not touch them.</summary>
    /// <param name="stride">The bytes from one row to the next that the taker needs.</param>
    /// <returns>The rows, whose owner the caller disposes, or <see langword="null"/> when the surface has another stride; it is unchanged then.</returns>
    IMemoryOwner<byte>? HandOver(int stride);
}
