// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Pictures.Compression;

/// <summary>The pixels that a picture needs at a target resolution (spec 14 section 6.5.1).</summary>
internal static class RequiredSize
{
    /// <summary>
    /// Gets the pixels that the whole image needs so that the part that a frame shows has the target resolution, or <see langword="null"/> when the displayed size is not
    /// known: a frame without an extent. A tiled picture has none either, because the size of its tiles comes from the pixels of the image.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="crop">The crop that counts, which is that of the frame unless the cropped pixels are deleted.</param>
    /// <param name="ppi">The target in pixels per inch.</param>
    /// <returns>The required width and height in pixels.</returns>
    internal static (long Width, long Height)? OfFrame(PictureShape frame, RelativeRect crop, int ppi)
    {
        if (frame.DisplayedExtent is not { } extent || frame.Fill.DrawnMode is TileMode)
        {
            return null;
        }

        RelativeRect fill = (frame.Fill.Mode as StretchMode)?.FillRect ?? RelativeRect.None;
        return GetPixels(extent.Width, fill.Left, fill.Right, crop.Left, crop.Right, ppi) is { } width
            && GetPixels(extent.Height, fill.Top, fill.Bottom, crop.Top, crop.Bottom, ppi) is { } height ? (width, height) : null;
    }

    /// <summary>
    /// Gets the pixels that the whole image needs for any use: a picture frame, a picture fill of a shape or a background. They are unknown for a use whose area is not known, and for a tiled fill, whose tiles
    /// have the size that the pixels of the image give them.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="image">The image.</param>
    /// <param name="usage">A use of it.</param>
    /// <param name="ppi">The target in pixels per inch.</param>
    /// <returns>The required width and height in pixels, or <see langword="null"/>.</returns>
    internal static (long Width, long Height)? OfUse(Presentation presentation, PresentationImage image, ImageUsage usage, int ppi)
    {
        if (usage.Role != ImageUsageRole.Image || ImageUseArea.GetFill(presentation, image, usage) is not { Mode: StretchMode mode } fill || ImageUseArea.GetExtent(presentation, usage, fill) is not { } extent)
        {
            return null;
        }

        RelativeRect inner = mode.FillRect ?? RelativeRect.None;
        RelativeRect crop = fill.SourceRect ?? RelativeRect.None;
        return GetPixels(extent.Width, inner.Left, inner.Right, crop.Left, crop.Right, ppi) is { } width
            && GetPixels(extent.Height, inner.Top, inner.Bottom, crop.Top, crop.Bottom, ppi) is { } height ? (width, height) : null;
    }

    /// <summary>Gets the larger of two requirements in each direction; unknown when either is.</summary>
    /// <param name="first">One requirement.</param>
    /// <param name="second">The other.</param>
    /// <returns>The requirement that satisfies both.</returns>
    internal static (long Width, long Height)? Max((long Width, long Height)? first, (long Width, long Height)? second)
    {
        return first is { } a && second is { } b ? (Math.Max(a.Width, b.Width), Math.Max(a.Height, b.Height)) : null;
    }

    /// <summary>
    /// Gets the size that an image is scaled to: <c>ceil(s * w)</c> by <c>ceil(s * h)</c> with <c>s</c> the larger of the two ratios of required to stored pixels, when
    /// <c>s</c> times the threshold factor is below 1.
    /// </summary>
    /// <param name="width">The width of the image in pixels.</param>
    /// <param name="height">The height of the image in pixels.</param>
    /// <param name="required">The required pixels.</param>
    /// <param name="threshold">The threshold factor, at least 1.</param>
    /// <returns>The smaller size, or <see langword="null"/> when the image stays as it is.</returns>
    internal static (int Width, int Height)? Target(int width, int height, (long Width, long Height) required, double threshold)
    {
        bool byWidth = (Int128)required.Width * height >= (Int128)required.Height * width;
        (long numerator, long denominator) = byWidth ? (required.Width, (long)width) : (required.Height, (long)height);
        return numerator < denominator && (double)numerator / denominator * threshold < 1.0
            ? (Scale(width, numerator, denominator), Scale(height, numerator, denominator))
            : null;
    }

    // ceil(ppi * inches / visible fraction), without rounding errors; null when the crop leaves nothing visible or the insets of the fill rectangle leave no room.
    private static long? GetPixels(Length size, Ratio fillNear, Ratio fillFar, Ratio cropNear, Ratio cropFar, int ppi)
    {
        long filled = Ratio.UnitsPerWhole - (long)fillNear.Units - fillFar.Units;
        long visible = Ratio.UnitsPerWhole - (long)cropNear.Units - cropFar.Units;
        if (filled <= 0 || visible <= 0 || size.Emu <= 0)
        {
            return null;
        }

        Int128 numerator = (Int128)ppi * size.Emu * filled;
        Int128 denominator = (Int128)Length.EmuPerInch * visible;
        return (long)Int128.Min((numerator + denominator - 1) / denominator, long.MaxValue);
    }

    private static int Scale(int pixels, long numerator, long denominator)
    {
        return (int)(((Int128)pixels * numerator + denominator - 1) / denominator);
    }
}
