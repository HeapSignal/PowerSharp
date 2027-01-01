// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace PowerSharp.Rendering.Export;

/// <summary>Looks at the alpha of pixels of four bytes, the alpha last, for the writers that choose the form of a picture by it.</summary>
internal static class AlphaScan
{
    private static uint Alpha => BitConverter.IsLittleEndian ? 0xFF00_0000u : 0x0000_00FFu;

    /// <summary>Tells whether every pixel is opaque.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <returns><see langword="true"/> also for no pixels.</returns>
    public static bool IsOpaque(ReadOnlySpan<byte> pixels)
    {
        ReadOnlySpan<uint> words = MemoryMarshal.Cast<byte, uint>(pixels);
        uint all = uint.MaxValue;
        if (Vector.IsHardwareAccelerated && words.Length >= Vector<uint>.Count)
        {
            var sum = new Vector<uint>(uint.MaxValue);
            for (; words.Length >= Vector<uint>.Count; words = words[Vector<uint>.Count..])
            {
                sum &= new Vector<uint>(words);
            }

            for (int i = 0; i < Vector<uint>.Count; i++)
            {
                all &= sum[i];
            }
        }

        foreach (uint word in words)
        {
            all &= word;
        }

        return (all & Alpha) == Alpha;
    }

    /// <summary>Tells whether every pixel is transparent.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <returns><see langword="true"/> also for no pixels.</returns>
    public static bool IsTransparent(ReadOnlySpan<byte> pixels)
    {
        ReadOnlySpan<uint> words = MemoryMarshal.Cast<byte, uint>(pixels);
        uint any = 0;
        if (Vector.IsHardwareAccelerated && words.Length >= Vector<uint>.Count)
        {
            Vector<uint> sum = Vector<uint>.Zero;
            for (; words.Length >= Vector<uint>.Count; words = words[Vector<uint>.Count..])
            {
                sum |= new Vector<uint>(words);
            }

            for (int i = 0; i < Vector<uint>.Count; i++)
            {
                any |= sum[i];
            }
        }

        foreach (uint word in words)
        {
            any |= word;
        }

        return (any & Alpha) == 0;
    }
}
