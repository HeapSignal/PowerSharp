// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Testing.Imaging;

/// <summary>
/// A decoder as an application writes one, for a format that the library does not decode (FR-IMG-386). A file has the header of a square JPEG XL picture and one color, and no
/// data of JPEG XL.
/// </summary>
internal sealed class TestPictureDecoder : ICustomImageDecoder
{
    private int _calls;

    public ImageFormat Format { get; init; } = ImageFormat.JpegXl;

    /// <summary>Gets how often a picture was decoded.</summary>
    internal int Calls => _calls;

    /// <summary>Gets what the decoder does instead of filling a square, or <see langword="null"/>.</summary>
    internal Func<ImageDecoderContext, DecodedImage>? Answer { get; init; }

    /// <summary>Makes a file.</summary>
    /// <param name="red">The red part of the color.</param>
    /// <param name="green">The green part of the color.</param>
    /// <param name="blue">The blue part of the color.</param>
    /// <param name="side">The width and the height: a multiple of 8 up to 256.</param>
    internal static byte[] File(byte red, byte green, byte blue, int side = 16)
    {
        // One bit for a small picture, five for the height, three for a square, and one for the usual metadata.
        int header = 1 | (((side / 8) - 1) << 1) | (1 << 6) | (1 << 9);
        return [0xFF, 0x0A, (byte)header, (byte)(header >> 8), red, green, blue];
    }

    public DecodedImage Decode(ReadOnlySpan<byte> data, ImageDecoderContext context)
    {
        Interlocked.Increment(ref _calls);
        if (Answer is not null)
        {
            return Answer(context);
        }

        int side = (((data[2] >> 1) & 31) + 1) * 8;
        context.CheckSize(side, side, side * side * 3L);
        byte[] pixels = new byte[side * side * 3];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = data[4 + (i % 3)];
        }

        return new DecodedImage(side, side, PixelFormat.Rgb24, pixels);
    }
}
