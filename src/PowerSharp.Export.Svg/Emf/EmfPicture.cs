// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Runtime.Intrinsics;
using System.Threading;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>The pixels of a picture: red, green, blue and alpha, multiplied by the alpha, from the top.</summary>
internal sealed class EmfPicture
{
    private readonly byte[] _pixels;

    private EmfPicture(int width, int height, byte[] pixels)
    {
        Width = width;
        Height = height;
        _pixels = pixels;
        IsOpaque = AlphaScan.IsOpaque(pixels);
        IsEmpty = AlphaScan.IsTransparent(pixels);
    }

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets whether every pixel is opaque.</summary>
    public bool IsOpaque { get; }

    /// <summary>Gets whether every pixel is transparent.</summary>
    public bool IsEmpty { get; }

    /// <summary>Copies rendered pixels.</summary>
    public static EmfPicture From(MaterializedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        byte[] pixels = GC.AllocateUninitializedArray<byte>(checked(4 * image.Size.Width * image.Size.Height));
        ReadOnlySpan<byte> source = image.Pixels;
        for (int y = 0; y < image.Size.Height; y++)
        {
            source.Slice(y * image.Stride, 4 * image.Size.Width).CopyTo(pixels.AsSpan(4 * image.Size.Width * y));
        }

        return new EmfPicture(image.Size.Width, image.Size.Height, pixels);
    }

    /// <summary>Copies the pixels of an image of any format.</summary>
    public static EmfPicture From(RasterImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        int stride = checked(4 * image.Width);
        byte[] pixels = GC.AllocateUninitializedArray<byte>(checked(stride * image.Height));
        for (int y = 0; y < image.Height; y++)
        {
            PixelConverter.ConvertRow(image.GetRowSpan(y), image.PixelFormat, pixels.AsSpan(stride * y, stride), PixelFormat.Rgba32Premultiplied, image.Width);
        }

        return new EmfPicture(image.Width, image.Height, pixels);
    }

    /// <summary>Makes one pixel of a color, which covers an area with it.</summary>
    public static EmfPicture From(ColorF color)
    {
        using var pixel = RasterImage.Create(1, 1, PixelFormat.Rgba32);
        Rgba32 c = Graphics.ColorFExtensions.ToRgba8(color);
        Span<byte> row = pixel.GetRowSpan(0);
        row[0] = c.R;
        row[1] = c.G;
        row[2] = c.B;
        row[3] = c.A;
        return From(pixel);
    }

    /// <summary>Gets the picture with an opacity.</summary>
    /// <param name="opacity">The opacity, 0 to 1.</param>
    public EmfPicture WithOpacity(float opacity)
    {
        if (opacity >= 1f)
        {
            return this;
        }

        int factor = (int)MathF.Round(opacity * 255f);
        byte[] pixels = new byte[_pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)(((_pixels[i] * factor) + 127) / 255);
        }

        return new EmfPicture(Width, Height, pixels);
    }

    /// <summary>Encodes the picture as a PNG file, or, when it is opaque and a quality is given, as a JPEG file.</summary>
    /// <param name="jpegQuality">The quality, or <see langword="null"/> for PNG.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <returns>The file.</returns>
    public byte[] Encode(int? jpegQuality, CancellationToken ct)
    {
        using var image = RasterImage.Create(Width, Height, PixelFormat.Rgba32Premultiplied);
        for (int y = 0; y < Height; y++)
        {
            _pixels.AsSpan(4 * Width * y, 4 * Width).CopyTo(image.GetRowSpan(y));
        }

        using RasterImage straight = PixelConverter.Convert(image, PixelFormat.Rgba32);
        using var output = new MemoryStream();
        straight.Encode(output, jpegQuality is { } quality && IsOpaque ? new JpegEncoderOptions(quality) : new PngEncoderOptions(), ct);
        return output.ToArray();
    }

    /// <summary>Appends a device-independent bitmap ([MS-WMF] section 2.2.2.9): the header and the rows from the bottom, 24 bits for an opaque picture, else 32 bits with alpha.</summary>
    /// <param name="data">Receives the bitmap.</param>
    public void WriteBits(EmfBuffer data)
    {
        ArgumentNullException.ThrowIfNull(data);
        int pixel = IsOpaque ? 3 : 4;
        int used = Width * pixel;
        int stride = (used + 3) & ~3;
        Span<byte> bits = data.Append(checked(stride * Height));
        for (int y = 0; y < Height; y++)
        {
            Span<byte> row = bits.Slice(stride * (Height - 1 - y), stride);
            row[used..].Clear();
            SwapRedBlue(_pixels.AsSpan(4 * Width * y, 4 * Width), row[..used], pixel);
        }
    }

    // Blue, green and red of each pixel, and the alpha when a pixel has four bytes.
    private static void SwapRedBlue(ReadOnlySpan<byte> source, Span<byte> row, int pixel)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            // Four pixels at a time. Of three bytes each, twelve are written and four more, which the next four pixels replace.
            Vector128<byte> order = pixel == 4
                ? Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15)
                : Vector128.Create((byte)2, 1, 0, 6, 5, 4, 10, 9, 8, 14, 13, 12, 255, 255, 255, 255);
            while (source.Length >= 16 && row.Length >= 16)
            {
                Vector128.Shuffle(Vector128.Create(source), order).CopyTo(row);
                source = source[16..];
                row = row[(4 * pixel)..];
            }
        }

        while (source.Length >= 4)
        {
            row[0] = source[2];
            row[1] = source[1];
            row[2] = source[0];
            if (pixel == 4)
            {
                row[3] = source[3];
            }

            source = source[4..];
            row = row[pixel..];
        }
    }

    /// <summary>Appends the BitmapInfoHeader ([MS-WMF] section 2.2.2.3) of <see cref="WriteBits"/>.</summary>
    public void WriteInfo(EmfBuffer data)
    {
        ArgumentNullException.ThrowIfNull(data);
        data.U32(40);
        data.I32(Width);
        data.I32(Height);
        data.U16(1);
        data.U16(IsOpaque ? (ushort)24 : (ushort)32);

        // BI_RGB without a color table; the size and the resolution say nothing.
        for (int i = 0; i < 6; i++)
        {
            data.U32(0);
        }
    }

    /// <summary>Gets the number of bytes of <see cref="WriteBits"/>.</summary>
    public int BitsLength => checked(((Width * (IsOpaque ? 3 : 4)) + 3) / 4 * 4 * Height);
}
