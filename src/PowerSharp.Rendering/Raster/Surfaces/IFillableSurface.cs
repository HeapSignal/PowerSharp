// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Raster.Surfaces;

/// <summary>A surface that can be filled at once and knows its colour afterwards.</summary>
internal interface IFillableSurface
{
    /// <summary>Sets every pixel.</summary>
    /// <param name="pixel">The premultiplied colour, with its bytes in the order of the surface.</param>
    void Fill(uint pixel);
}
