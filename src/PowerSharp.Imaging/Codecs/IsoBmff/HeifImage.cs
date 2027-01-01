// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.IsoBmff;

/// <summary>The primary picture of a file: its planes, its opacity and what the file says about them.</summary>
internal sealed class HeifImage
{
    internal required HeifPicture Picture { get; init; }

    internal required HeifPicture? Alpha { get; init; }

    /// <summary>Gets whether the colors are multiplied by the opacity.</summary>
    internal required bool IsPremultiplied { get; init; }

    internal required HeifColor Color { get; init; }

    /// <summary>Gets whether the file has an ICC profile, which counts before <see cref="Color"/>.</summary>
    internal required bool HasProfile { get; init; }

    internal required ReadOnlyMemory<byte> IccProfile { get; init; }

    /// <summary>Gets the brightest luminance in cd/m², or <see langword="null"/> when the file states none.</summary>
    internal required double? PeakLuminance { get; init; }

    internal required double BlackLuminance { get; init; }

    /// <summary>Gets the first column that shows.</summary>
    internal required int Left { get; init; }

    /// <summary>Gets the first row that shows.</summary>
    internal required int Top { get; init; }

    /// <summary>Gets the columns that show.</summary>
    internal required int Width { get; init; }

    /// <summary>Gets the rows that show.</summary>
    internal required int Height { get; init; }

    internal required ExifOrientation Orientation { get; init; }

    /// <summary>Gets whether the samples have more than 8 bits.</summary>
    internal bool IsDeep => Math.Max(Picture.BitDepth, Picture.ChromaBitDepth) > 8;

    /// <summary>Gets the rows above the first damage, of those that show.</summary>
    internal int IntactRows => Math.Clamp(Math.Min(Picture.IntactRows, Alpha?.IntactRows ?? Picture.Height) - Top, 0, Height);

    /// <summary>Gets what is damaged, or <see langword="null"/>.</summary>
    internal string? Damage => Picture.Damage ?? Alpha?.Damage;
}

/// <summary>Reads the rows of an image that show, as RGB and opacity that the colors are not multiplied by.</summary>
internal sealed class HeifRowReader
{
    private readonly HeifImage _image;
    private readonly int _peak;
    private readonly HeifRowConverter _colors;
    private readonly HeifRowConverter? _opacity;
    private readonly ushort[] _row;

    /// <summary>Creates a reader.</summary>
    /// <param name="image">The image.</param>
    /// <param name="peak">The number that stands for white and for opaque in the result.</param>
    internal HeifRowReader(HeifImage image, int peak)
    {
        _image = image;
        _peak = peak;
        _colors = new HeifRowConverter(image.Picture, image.Color, peak);
        _opacity = image.Alpha is { } alpha ? new HeifRowConverter(alpha, alpha.Color, peak) : null;
        _row = new ushort[image.Picture.Width * 4];
        _row.AsSpan().Fill((ushort)peak);
    }

    /// <summary>Reads a row; four numbers for each pixel, which are valid until the next call.</summary>
    internal Span<ushort> Read(int y)
    {
        _colors.ReadRow(_image.Top + y, _row);
        _opacity?.ReadAlpha(_image.Top + y, _row);
        Span<ushort> row = _row.AsSpan(_image.Left * 4, _image.Width * 4);
        if (_image.IsPremultiplied)
        {
            Divide(row, _peak);
        }

        return row;
    }

    /// <summary>Stores pixels of a row with 8 or 16 bits for each sample.</summary>
    /// <param name="source">Four numbers for each pixel.</param>
    /// <param name="target">The row to fill.</param>
    /// <param name="width">The pixels to store.</param>
    /// <param name="step">The numbers from one pixel to the next one that is stored.</param>
    /// <param name="deep">Whether a sample has 16 bits, the lowest byte first.</param>
    /// <param name="alpha">Whether the opacity is stored.</param>
    /// <param name="peak">The number that stands for white.</param>
    internal static void Write(ReadOnlySpan<ushort> source, Span<byte> target, int width, int step, bool deep, bool alpha, int peak)
    {
        int channels = alpha ? 4 : 3;
        int at = 0;
        for (int x = 0; x < width; x++)
        {
            ReadOnlySpan<ushort> pixel = source.Slice(x * step, 4);
            for (int i = 0; i < channels; i++)
            {
                if (deep)
                {
                    BitConverter.TryWriteBytes(target[at..], pixel[i]);
                    at += 2;
                }
                else
                {
                    target[at++] = peak == byte.MaxValue ? (byte)pixel[i] : (byte)((pixel[i] + 128) / 257);
                }
            }
        }
    }

    private static void Divide(Span<ushort> row, int peak)
    {
        for (int x = 0; x < row.Length; x += 4)
        {
            int alpha = row[x + 3];
            for (int i = x; i < x + 3; i++)
            {
                row[i] = alpha == 0 ? (ushort)0 : (ushort)Math.Min((((long)row[i] * peak) + (alpha / 2)) / alpha, peak);
            }
        }
    }
}
