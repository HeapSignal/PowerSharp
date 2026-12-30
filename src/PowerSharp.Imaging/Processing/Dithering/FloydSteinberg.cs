// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Imaging.Processing.Quantization;

namespace PowerSharp.Imaging.Processing.Dithering;

/// <summary>
/// Floyd–Steinberg error diffusion (spec 14 FR-IMG-592): the error of each pixel goes to the right (7/16), below left (3/16), below
/// (5/16) and below right (1/16), left to right on every row.
/// </summary>
/// <remarks>
/// Values and errors are 16-bit fixed point with 4 fraction bits. A value with its carried error is clamped to [0, 255] and rounded to
/// the nearest level for the palette look-up; the error is the clamped value minus the colour of the entry. The 7, 3 and 5 shares
/// are rounded (halves up) and the 1/16 share is what remains, so no error is lost inside the image. Alpha is not dithered;
/// transparent pixels take no error and give none.
/// </remarks>
internal sealed class FloydSteinberg
{
    private const int Maximum = 255 * 16;

    // Errors carried into the current and the next row, three channels per pixel with one pixel of padding on each side.
    private short[] _current;
    private short[] _next;

    /// <summary>Initializes a new instance for rows of a width; rows are then mapped from the top.</summary>
    internal FloydSteinberg(int width)
    {
        _current = new short[checked((width + 2) * 3)];
        _next = new short[_current.Length];
    }

    /// <summary>Maps the next row.</summary>
    /// <param name="rgba">The straight RGBA8 pixels of the row.</param>
    /// <param name="output">Receives one index per pixel.</param>
    /// <param name="lookup">The palette.</param>
    internal void MapRow(ReadOnlySpan<byte> rgba, Span<byte> output, PaletteLookup lookup)
    {
        ReadOnlySpan<byte> palette = lookup.Palette;
        Span<short> current = _current;
        Span<short> next = _next;

        // The error of the pixel before for the one on its right.
        (int red, int green, int blue) = (0, 0, 0);
        for (int x = 0; x < output.Length; x++)
        {
            ReadOnlySpan<byte> pixel = rgba.Slice(x * 4, 4);
            byte alpha = pixel[3];
            if (alpha == 0)
            {
                // It gives no error, and what it was given is lost.
                (red, green, blue) = (0, 0, 0);
                output[x] = (byte)lookup.Find(BinaryPrimitives.ReadUInt32BigEndian(pixel));
                continue;
            }

            int at = (x + 1) * 3;
            Span<short> carried = current.Slice(at, 3);
            red = Math.Clamp((pixel[0] * 16) + carried[0] + red, 0, Maximum);
            green = Math.Clamp((pixel[1] * 16) + carried[1] + green, 0, Maximum);
            blue = Math.Clamp((pixel[2] * 16) + carried[2] + blue, 0, Maximum);
            int index = lookup.Find(((uint)((red + 8) >> 4) << 24) | ((uint)((green + 8) >> 4) << 16) | ((uint)((blue + 8) >> 4) << 8) | alpha);
            output[x] = (byte)index;

            ReadOnlySpan<byte> entry = palette.Slice(index * 4, 3);
            Span<short> below = next.Slice(at - 3, 9);
            red = Diffuse(red - (entry[0] * 16), ref below[0], ref below[3], ref below[6]);
            green = Diffuse(green - (entry[1] * 16), ref below[1], ref below[4], ref below[7]);
            blue = Diffuse(blue - (entry[2] * 16), ref below[2], ref below[5], ref below[8]);
        }

        (_current, _next) = (_next, _current);
        Array.Clear(_next);
    }

    // Gives the row below its shares of an error and returns that of the pixel on the right.
    private static int Diffuse(int error, ref short belowLeft, ref short below, ref short belowRight)
    {
        int right = ((error * 7) + 8) >> 4;
        int left = ((error * 3) + 8) >> 4;
        int middle = ((error * 5) + 8) >> 4;
        belowLeft += (short)left;
        below += (short)middle;
        belowRight += (short)(error - right - left - middle);
        return right;
    }
}
