// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Output.PostProcessing;

/// <summary>Removes the transparency of a rendered surface for outputs without alpha (FR-RAS-283, T25.09.03).</summary>
internal static class AlphaFlattener
{
    /// <summary>Composites the premultiplied pixels of a surface over an opaque colour, in place: c = c' + div255(bg × (255 − α)).</summary>
    /// <returns>Whether any pixel was transparent or translucent.</returns>
    internal static bool Flatten(IRasterSurface surface, Rgba32 onto)
    {
        if (surface is not IThreadedSurface { Threads: > 1 } threaded)
        {
            return FlattenRows(surface, onto, 0, surface.Height);
        }

        int changed = 0;
        threaded.ForRows(
            (first, end) =>
            {
                if (FlattenRows(surface, onto, first, end))
                {
                    _ = Interlocked.Exchange(ref changed, 1);
                }
            },
            CancellationToken.None);
        return changed != 0;
    }

    private static bool FlattenRows(IRasterSurface surface, Rgba32 onto, int first, int end)
    {
        bool changed = false;
        for (int y = first; y < end; y++)
        {
            Span<byte> row = surface.GetRow(y);
            if (!IsOpaque(row))
            {
                Flatten(row, onto);
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>Tells whether each pixel of a row has full alpha, which is so for nearly all rows of nearly all pages.</summary>
    internal static bool IsOpaque(ReadOnlySpan<byte> row)
    {
        ReadOnlySpan<Vector128<byte>> vectors = MemoryMarshal.Cast<byte, Vector128<byte>>(row);
        Vector128<byte> all = Vector128<byte>.AllBitsSet;
        (Vector128<byte> second, Vector128<byte> third, Vector128<byte> fourth) = (all, all, all);
        int i = 0;
        for (; i + 3 < vectors.Length; i += 4)
        {
            all &= vectors[i];
            second &= vectors[i + 1];
            third &= vectors[i + 2];
            fourth &= vectors[i + 3];
        }

        all &= second & third & fourth;
        for (; i < vectors.Length; i++)
        {
            all &= vectors[i];
        }

        int x = vectors.Length * Vector128<byte>.Count;
        int alpha = all[3] & all[7] & all[11] & all[15];
        for (; x < row.Length; x += Surface.BytesPerPixel)
        {
            alpha &= row[x + 3];
        }

        return alpha == 255;
    }

    private static void Flatten(Span<byte> row, Rgba32 onto)
    {
        for (int x = 0; x < row.Length; x += Surface.BytesPerPixel)
        {
            int rest = 255 - row[x + 3];
            if (rest == 0)
            {
                continue;
            }

            row[x] = (byte)(row[x] + Div255.Divide(onto.R * rest));
            row[x + 1] = (byte)(row[x + 1] + Div255.Divide(onto.G * rest));
            row[x + 2] = (byte)(row[x + 2] + Div255.Divide(onto.B * rest));
            row[x + 3] = 255;
        }
    }
}
