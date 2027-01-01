// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs;

/// <summary>
/// The picture that an <see cref="ICustomImageDecoder"/> returns: pixels as the file stores them, and what the file says about them. The library copies the pixels, converts their
/// colors to sRGB and turns the picture, as the options of the caller ask.
/// </summary>
public sealed class DecodedImage
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="pixelFormat">The format of the pixels: gray, RGB or RGB with opacity. Formats with a palette and CMYK are not taken.</param>
    /// <param name="pixels">The rows from top to bottom. Do not change them after the call.</param>
    /// <param name="stride">The bytes from one row to the next, or 0 when the rows follow each other without a gap.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is below 1, <paramref name="pixelFormat"/> is not taken, or <paramref name="stride"/> is shorter than a row.</exception>
    /// <exception cref="ArgumentException"><paramref name="pixels"/> has fewer bytes than the rows need.</exception>
    public DecodedImage(int width, int height, PixelFormat pixelFormat, ReadOnlyMemory<byte> pixels, int stride = 0)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (!Enum.IsDefined(pixelFormat)
            || pixelFormat is PixelFormat.Cmyk32 or PixelFormat.Indexed1 or PixelFormat.Indexed2 or PixelFormat.Indexed4 or PixelFormat.Indexed8)
        {
            throw new ArgumentOutOfRangeException(nameof(pixelFormat), pixelFormat, "The pixels must be gray, RGB or RGB with opacity.");
        }

        long rowBytes = pixelFormat.GetRowBytes(width);
        if (stride != 0 && stride < rowBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(stride), stride, "The stride is shorter than a row.");
        }

        long distance = stride == 0 ? rowBytes : stride;
        if (pixels.Length < (distance * (height - 1)) + rowBytes)
        {
            throw new ArgumentException("There are fewer bytes than the rows need.", nameof(pixels));
        }

        Width = width;
        Height = height;
        PixelFormat = pixelFormat;
        Pixels = pixels;
        Stride = (int)distance;
        CompleteRows = height;
    }

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets the format of the pixels.</summary>
    public PixelFormat PixelFormat { get; }

    /// <summary>Gets the rows from top to bottom.</summary>
    public ReadOnlyMemory<byte> Pixels { get; }

    /// <summary>Gets the bytes from one row to the next.</summary>
    public int Stride { get; }

    /// <summary>
    /// Gets the rows from the top that were decoded, which are all of them by default. Set a smaller number when the data are damaged below: the picture then shows as far as it
    /// goes, with PS1402. With 0 the decode fails.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or above <see cref="Height"/>.</exception>
    public int CompleteRows
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, Height);
            field = value;
        }
    }

    /// <summary>Gets the horizontal resolution in pixels per inch, or 0 (the default) when the file states none.</summary>
    public double DpiX { get; init; }

    /// <summary>Gets the vertical resolution in pixels per inch, or 0 (the default) when the file states none.</summary>
    public double DpiY { get; init; }

    /// <summary>Gets how the picture has to be turned to be upright. Leave it out when the decoder turned the pixels already.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not defined.</exception>
    public ExifOrientation Orientation
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Orientation), value, "The orientation is not defined.");
    } = ExifOrientation.Unspecified;

    /// <summary>Gets the ICC profile that the pixels are in, or nothing (the default). It counts before the numbers below.</summary>
    public ReadOnlyMemory<byte> IccProfile { get; init; }

    /// <summary>Gets the color primaries as a number of ITU-T H.273, such as 9 for BT.2020 and 12 for Display P3. The default is 2, which means unspecified and counts as sRGB.</summary>
    public int ColorPrimaries { get; init; } = CodedColor.Unspecified;

    /// <summary>
    /// Gets the transfer characteristics as a number of ITU-T H.273, such as 16 for PQ and 18 for HLG, which are mapped to the range of sRGB. The default is 2, which means unspecified
    /// and counts as sRGB.
    /// </summary>
    public int TransferCharacteristics { get; init; } = CodedColor.Unspecified;

    /// <summary>Gets the brightest luminance of an HDR picture in cd/m², or <see langword="null"/> (the default) for that of its transfer characteristics.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    public double? PeakLuminance
    {
        get;
        init => field = value is { } peak ? Luminance(peak, nameof(PeakLuminance)) : null;
    }

    /// <summary>Gets the darkest luminance of an HDR picture in cd/m². The default is 0.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    public double BlackLuminance
    {
        get;
        init => field = Luminance(value, nameof(BlackLuminance));
    }

    private static double Luminance(double value, string name)
    {
        return double.IsFinite(value) && value >= 0 ? value : throw new ArgumentOutOfRangeException(name, value, "A luminance is a finite number that is not negative.");
    }
}
