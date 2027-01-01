// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using DrawnFormat = PowerSharp.Graphics.Images.ImageFormat;
using VectorImage = PowerSharp.Imaging.VectorImage;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Draws a vector image that has no raster image as pixels, for what a vector image cannot show: the effects of images, the tint of a path and tiles (RR-IMG-001). The size follows from the place of the
/// picture or, for a tile, from the image, and not from the resolution of the output, so that every output gets the same pixels.
/// </summary>
internal static class VectorImagePixels
{
    private const int Dpi = 192;
    private const int MaxSide = 4096;

    /// <summary>Creates the image, or <see langword="null"/> when it has no size.</summary>
    /// <param name="page">The page.</param>
    /// <param name="blip">The picture.</param>
    /// <param name="vector">Its vector image.</param>
    /// <param name="file">The file of the vector image.</param>
    /// <param name="place">The size of the whole image on the page in points, or <see langword="null"/> for its own size.</param>
    /// <param name="crop">The part that is seen, in fractions of the size.</param>
    /// <param name="area">What is filled.</param>
    internal static ImageResource? Create(PageBuildState page, Blip blip, VectorImage vector, PresentationImage file, SizeF? place, RectangleF crop, FillArea area)
    {
        (double width, double height) = place is { } size ? (size.Width / 72.0, size.Height / 72.0)
            : file.NaturalSize is { } natural ? (natural.Width.Emu / (double)Length.EmuPerInch, natural.Height.Emu / (double)Length.EmuPerInch) : default;
        if (!(width > 0 && height > 0))
        {
            return null;
        }

        double scale = Math.Min(Dpi, MaxSide / Math.Max(width, height));
        var pixels = new PixelSize(Math.Max((int)Math.Ceiling(width * scale), 1), Math.Max((int)Math.Ceiling(height * scale), 1));
        BlobStore blobs = page.Snapshot.Presentation.Blobs;
        using RasterImage drawn = new ManagedRasterBackend(RasterBackendOptions.ForImagesOf(blobs)).Rasterize(vector.Content, pixels, page.CancellationToken);
        using var png = new MemoryStream();
        drawn.Encode(png, new PngEncoderOptions(), page.CancellationToken);
        return ImageResourceFactory.Create(
            page, blip, (blobs.Add(png.ToArray()), DrawnFormat.Png, new Size2I(pixels.Width, pixels.Height), (float)(pixels.Width / width), (float)(pixels.Height / height), ImageColorSpace.Srgb), crop, area.Colors, area.Mode, area.Ref);
    }
}
