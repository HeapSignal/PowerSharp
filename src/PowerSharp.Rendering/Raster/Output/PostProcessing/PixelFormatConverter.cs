// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Output.PostProcessing;

/// <summary>Copies a rendered surface into an image of straight colours, row by row (FR-RAS-300, FR-RAS-301, T25.09.04).</summary>
internal static class PixelFormatConverter
{
    /// <summary>Converts a surface.</summary>
    /// <param name="surface">The premultiplied pixels.</param>
    /// <param name="format"><see cref="PixelFormat.Rgba32"/>, <see cref="PixelFormat.Rgb24"/>, <see cref="PixelFormat.Gray8"/> or <see cref="PixelFormat.Rgba32Premultiplied"/>.</param>
    /// <param name="opaque">Whether the surface was flattened, so that nothing has to be unpremultiplied; required for a format without alpha.</param>
    /// <param name="dpiX">The horizontal resolution of the image.</param>
    /// <param name="dpiY">The vertical resolution of the image.</param>
    /// <param name="budget">The budget of the caller that the image is charged to, or <see langword="null"/> for one of its own.</param>
    /// <param name="ct">The token that stops the conversion.</param>
    /// <returns>The image; the caller disposes it.</returns>
    internal static RasterImage Convert(IRasterSurface surface, PixelFormat format, bool opaque, double dpiX, double dpiY, ResourceBudget? budget, CancellationToken ct)
    {
        return Copy(surface, opaque ? PixelFormat.Rgba32 : PixelFormat.Rgba32Premultiplied, format, dpiX, dpiY, budget, ct);
    }

    private static RasterImage Copy(IRasterSurface surface, PixelFormat source, PixelFormat format, double dpiX, double dpiY, ResourceBudget? budget, CancellationToken ct)
    {
        var image = RasterImage.Create(surface.Width, surface.Height, format, dpiX, dpiY, budget);
        try
        {
            if (surface is IThreadedSurface { Threads: > 1 } threaded)
            {
                threaded.ForRows((first, end) => ConvertRows(surface, source, image, first, end, ct), ct);
            }
            else
            {
                ConvertRows(surface, source, image, 0, surface.Height, ct);
            }

            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    /// <summary>
    /// As <see cref="Convert"/>, for a surface that nothing reads afterwards: one that can give its buffer away becomes the image, so the page is in memory once and
    /// its pixels are written once (NFR-NAT-005).
    /// </summary>
    internal static RasterImage Finish(IRasterSurface surface, PixelFormat format, bool opaque, double dpiX, double dpiY, ResourceBudget? budget, CancellationToken ct)
    {
        if (format is not (PixelFormat.Rgba32 or PixelFormat.Rgba32Premultiplied) || surface is not IHandoverSurface owner)
        {
            return Convert(surface, format, opaque, dpiX, dpiY, budget, ct);
        }

        PixelFormat source = opaque ? PixelFormat.Rgba32 : PixelFormat.Rgba32Premultiplied;
        if (source != format)
        {
            if (surface is IThreadedSurface { Threads: > 1 } threaded)
            {
                threaded.ForRows((first, end) => ConvertInPlace(surface, source, format, first, end, ct), ct);
            }
            else
            {
                ConvertInPlace(surface, source, format, 0, surface.Height, ct);
            }
        }

        ct.ThrowIfCancellationRequested();
        (int width, int height) = (surface.Width, surface.Height);
        if (owner.HandOver((int)format.GetStride(width)) is not { } pixels)
        {
            // The rows are in the format already.
            return Copy(surface, format, format, dpiX, dpiY, budget, ct);
        }

        try
        {
            return RasterImage.Adopt(pixels, width, height, format, dpiX, dpiY, budget);
        }
        catch
        {
            pixels.Dispose();
            throw;
        }
    }

    // Full alpha is the same with and without premultiplying, and looking is faster than dividing.
    private static bool IsSame(PixelFormat source, PixelFormat format, ReadOnlySpan<byte> row)
    {
        return source == PixelFormat.Rgba32Premultiplied && format == PixelFormat.Rgba32 && AlphaFlattener.IsOpaque(row);
    }

    private static void ConvertInPlace(IRasterSurface surface, PixelFormat source, PixelFormat format, int first, int end, CancellationToken ct)
    {
        for (int y = first; y < end; y++)
        {
            ct.ThrowIfCancellationRequested();
            Span<byte> row = surface.GetRow(y);
            if (!IsSame(source, format, row))
            {
                PixelConverter.ConvertRow(row, source, row, format, surface.Width);
            }
        }
    }

    private static void ConvertRows(IRasterSurface surface, PixelFormat source, RasterImage image, int first, int end, CancellationToken ct)
    {
        PixelFormat format = image.PixelFormat;
        for (int y = first; y < end; y++)
        {
            ct.ThrowIfCancellationRequested();
            ReadOnlySpan<byte> row = surface.GetRow(y);
            if (source == format || IsSame(source, format, row))
            {
                row.CopyTo(image.GetRowSpan(y));
            }
            else
            {
                PixelConverter.ConvertRow(row, source, image.GetRowSpan(y), format, surface.Width);
            }
        }
    }
}
