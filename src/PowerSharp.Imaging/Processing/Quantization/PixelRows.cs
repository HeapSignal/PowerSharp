// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;

namespace PowerSharp.Imaging.Processing.Quantization;

/// <summary>The rows of an image as they are quantized.</summary>
internal static class PixelRows
{
    /// <summary>
    /// Returns one row as straight RGBA8. With a threshold the alpha becomes 255 or the pixel (0, 0, 0, 0); without one, fully
    /// transparent pixels become (0, 0, 0, 0); with <paramref name="ignoreAlpha"/> every pixel is opaque and keeps its colour.
    /// </summary>
    internal static Span<byte> Load(RasterImage source, int y, byte[] row, byte? alphaThreshold, bool ignoreAlpha = false)
    {
        Span<byte> rgba = row.AsSpan(0, source.Width * 4);
        PixelConverter.ConvertRow(source.GetRowSpan(y), source.PixelFormat, rgba, PixelFormat.Rgba32, source.Width);
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(rgba);
        uint opaque = BitConverter.IsLittleEndian ? 0xFF00_0000u : 0xFFu;
        if (ignoreAlpha || alphaThreshold == 0)
        {
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] |= opaque;
            }

            return rgba;
        }

        for (int i = 0; i < pixels.Length; i++)
        {
            byte alpha = rgba[(i * 4) + 3];
            if (alphaThreshold is byte threshold ? alpha < threshold : alpha == 0)
            {
                pixels[i] = 0;
            }
            else if (alphaThreshold is not null)
            {
                pixels[i] |= opaque;
            }
        }

        return rgba;
    }
}
