// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging;

/// <summary>
/// The pixels of an image that cannot be decoded (spec 14 FR-IMG-635, RR-IMG-040): a #F2F2F2 fill, a one-pixel #A6A6A6 border and a
/// broken-picture icon in the centre, a quarter of the shorter side in size, without text.
/// </summary>
internal static class MissingImagePlaceholder
{
    internal const byte Background = 0xF2;
    internal const byte Line = 0xA6;

    // The most pixels of a side; a larger request gets a smaller placeholder of the same shape.
    private const int MaxSide = 4096;
    private const int Samples = 4;

    // The icon in its own unit square: the two halves of a broken frame, a mountain and a sun. None of the pieces overlap.
    private static readonly Vector2[] s_icon =
    [
        new(0f, 0f), new(0.6f, 0f), new(0.55f, 0.1f), new(0.1f, 0.1f), new(0.1f, 0.9f), new(0.35f, 0.9f), new(0.3f, 1f), new(0f, 1f),
        new(0.75f, 0f), new(1f, 0f), new(1f, 1f), new(0.45f, 1f), new(0.5f, 0.9f), new(0.9f, 0.9f), new(0.9f, 0.1f), new(0.7f, 0.1f),
        new(0.15f, 0.85f), new(0.35f, 0.5f), new(0.55f, 0.85f),
        new(0.7f, 0.2f), new(0.8f, 0.3f), new(0.7f, 0.4f), new(0.6f, 0.3f),
    ];

    private static readonly (int First, int Count)[] s_pieces = [(0, 8), (8, 8), (16, 3), (19, 4)];

    /// <summary>Gets the points of the icon in the unit square.</summary>
    internal static ReadOnlySpan<Vector2> Icon => s_icon;

    /// <summary>Gets the first point and the number of points of each closed piece of the icon.</summary>
    internal static ReadOnlySpan<(int First, int Count)> Pieces => s_pieces;

    /// <summary>Draws the placeholder.</summary>
    /// <param name="size">The requested size in pixels, at least 1 by 1.</param>
    /// <param name="budget">The budget that the pixels are charged to.</param>
    /// <returns>The placeholder, premultiplied RGBA; the caller disposes it.</returns>
    internal static MaterializedImage Create(Size2I size, ResourceBudget budget)
    {
        double shrink = Math.Min(1.0, (double)MaxSide / Math.Max(size.Width, size.Height));
        int width = Math.Max(1, (int)(size.Width * shrink));
        int height = Math.Max(1, (int)(size.Height * shrink));
        int stride = width * 4;
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(checked(stride * height));
        Span<byte> pixels = buffer.Span[..(stride * height)];
        pixels.Fill(Background);
        for (int y = 0; y < height; y++)
        {
            bool isBorder = y == 0 || y == height - 1;
            SetGray(pixels, stride, 0, y, Line);
            SetGray(pixels, stride, width - 1, y, Line);
            for (int x = 1; isBorder && x < width - 1; x++)
            {
                SetGray(pixels, stride, x, y, Line);
            }
        }

        DrawIcon(pixels, stride, width, height);
        for (int i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = 255;
        }

        return new MaterializedImage(buffer, new Size2I(width, height), stride);
    }

    // The icon in the centre, inside the border: the gray of a pixel is the share of its samples that lie in the icon.
    private static void DrawIcon(Span<byte> pixels, int stride, int width, int height)
    {
        double side = Math.Min(width, height) / 4.0;
        double left = (width - side) / 2;
        double top = (height - side) / 2;
        int firstX = Math.Max(1, (int)Math.Floor(left));
        int endX = Math.Min(width - 1, (int)Math.Ceiling(left + side));
        int firstY = Math.Max(1, (int)Math.Floor(top));
        int endY = Math.Min(height - 1, (int)Math.Ceiling(top + side));
        if (firstX >= endX)
        {
            return;
        }

        // At most a quarter of the longest side, and a pixel at each end.
        Span<byte> counts = stackalloc byte[(MaxSide / 4) + 2];
        Span<double> crossings = stackalloc double[s_icon.Length];
        counts = counts[..(endX - firstX)];
        for (int y = firstY; y < endY; y++)
        {
            counts.Clear();
            for (int row = 0; row < Samples; row++)
            {
                double v = (y + ((row + 0.5) / Samples) - top) / side;
                foreach ((int first, int count) in Pieces)
                {
                    int found = Cross(s_icon.AsSpan(first, count), v, crossings);
                    if (found > 0)
                    {
                        Count(counts, crossings[..found], firstX, left, side);
                    }
                }
            }

            for (int i = 0; i < counts.Length; i++)
            {
                double coverage = counts[i] / (double)(Samples * Samples);
                SetGray(pixels, stride, firstX + i, y, (byte)Math.Round(Background + ((Line - Background) * coverage), MidpointRounding.ToEven));
            }
        }
    }

    // The places where the edges of a piece cross a row of samples, in ascending order.
    private static int Cross(ReadOnlySpan<Vector2> polygon, double y, Span<double> crossings)
    {
        int count = 0;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            Vector2 a = polygon[i];
            Vector2 b = polygon[j];
            if (a.Y > y != b.Y > y)
            {
                crossings[count++] = ((b.X - a.X) * (y - a.Y) / (b.Y - a.Y)) + a.X;
            }
        }

        crossings[..count].Sort();
        return count;
    }

    // Counts the samples of a row that lie in a piece: those with an odd number of crossings to their right.
    private static void Count(Span<byte> counts, ReadOnlySpan<double> crossings, int firstX, double left, double side)
    {
        int passed = 0;
        for (int i = 0; i < counts.Length; i++)
        {
            for (int column = 0; column < Samples; column++)
            {
                double u = (firstX + i + ((column + 0.5) / Samples) - left) / side;
                while (passed < crossings.Length && u >= crossings[passed])
                {
                    passed++;
                }

                if (passed == crossings.Length)
                {
                    return;
                }

                counts[i] += (byte)(passed & 1);
            }
        }
    }

    private static void SetGray(Span<byte> pixels, int stride, int x, int y, byte gray)
    {
        pixels.Slice((y * stride) + (x * 4), 3).Fill(gray);
    }
}
