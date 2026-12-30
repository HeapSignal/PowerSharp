// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Conversion;

/// <summary>Makes the pictures that stand for a summary zoom in a format that has no zooms.</summary>
internal static class SummaryZoomPictures
{
    /// <summary>Makes a group with the picture of each section at its place.</summary>
    /// <param name="zoom">The zoom.</param>
    /// <returns>The group, which stands on no page and is empty when no section has a picture, and the number of sections without a picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="zoom"/> is <see langword="null"/>.</exception>
    internal static (ShapeGroup Group, int Missing) Build(SummaryZoomShape zoom)
    {
        ArgumentNullException.ThrowIfNull(zoom);
        ShapePlacement place = zoom.GetEffectiveFrame().Value;
        var group = new ShapeGroup
        {
            Name = zoom.Name,
            DeclaredGroupTransform = new DeclaredGroupTransform(place.Offset, new Size2D(place.Width, place.Height), default(Point2D), new Size2D(place.Width, place.Height), null, null, null),
        };
        int missing = 0;
        foreach (SummaryZoomItem item in zoom.Items)
        {
            if (item.Image is not { Blip: { } blip } image || !FallbackPictureReader.IsKnown(zoom.Presentation!, blip))
            {
                missing++;
                continue;
            }

            group.Shapes.Add(new PictureShape
            {
                Name = string.Create(CultureInfo.InvariantCulture, $"{zoom.Name} {group.Shapes.Count + 1}"),
                Fill = image,
                AltText = item.Title,
                Transform = new DeclaredTransform(item.Bounds.Location, item.Bounds.Size, null, null, null),
            });
        }

        return (group, missing);
    }
}
