// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Pictures;

namespace PowerSharp;

// The image collection of the presentation (spec 14 section 3.3, T14.01.02, FR-IMG-040).
public sealed partial class Presentation
{
    private ImageList? _images;

    // For readers (views, lint rules): an image comes into a deck through the collection, so a deck without one has no images, and reading must not make it.
    internal ImageList? ImagesOrNull => Volatile.Read(ref _images);

    /// <summary>
    /// Gets the images of the presentation (spec 14 section 3.3, FR-IMG-040): every image that its content uses, and the images that were added and are not used yet. Never
    /// <see langword="null"/>; the presentation owns the collection for its whole life.
    /// </summary>
    public ImageList Images
    {
        get
        {
            ImageList? existing = Volatile.Read(ref _images);
            if (existing is not null)
            {
                return existing;
            }

            var created = new ImageList(this);
            return Interlocked.CompareExchange(ref _images, created, null) ?? created;
        }
    }
}
