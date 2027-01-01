// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Geometry;

namespace PowerSharp.Graphics.Images;

/// <summary>Keeps pixels longer than a <see cref="MaterializationCache"/> lives. Any thread may call it.</summary>
internal interface IPixelKeeper
{
    /// <summary>Tells whether <see cref="Find"/> would probably find the pixels.</summary>
    bool Contains(ImageResource image, Size2I size);

    /// <summary>Gets a copy of the pixels of an image at a size, which the caller disposes, or <see langword="null"/>.</summary>
    MaterializedImage? Find(ImageResource image, Size2I size);

    /// <summary>Shows the pixels that <see cref="Find"/> did not have. They stay with the caller.</summary>
    void Offer(ImageResource image, Size2I size, MaterializedImage pixels);
}
