// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.IsoBmff;

/// <summary>What the numbers of a picture mean (ITU-T H.273).</summary>
/// <param name="Primaries">The code of the color primaries.</param>
/// <param name="Transfer">The code of the transfer characteristics.</param>
/// <param name="Matrix">The code of the matrix coefficients.</param>
/// <param name="FullRange">Whether black and white are the least and the greatest number.</param>
internal readonly record struct HeifColor(int Primaries, int Transfer, int Matrix, bool FullRange);

/// <summary>One plane of samples.</summary>
/// <param name="samples">The samples, row after row.</param>
/// <param name="stride">The samples from one row to the next.</param>
/// <param name="width">The columns that belong to the picture.</param>
/// <param name="height">The rows that belong to the picture.</param>
internal sealed class HeifPlane(ushort[] samples, int stride, int width, int height)
{
    internal ushort[] Samples { get; } = samples;

    internal int Stride { get; } = stride;

    internal int Width { get; } = width;

    internal int Height { get; } = height;

    internal Span<ushort> GetRow(int y)
    {
        return Samples.AsSpan(y * Stride, Width);
    }

    /// <summary>Cuts the borders off. The samples move only when something is cut off at the left or at the top.</summary>
    internal HeifPlane Crop(int left, int top, int width, int height)
    {
        if (left != 0 || top != 0)
        {
            for (int y = 0; y < height; y++)
            {
                Array.Copy(Samples, ((y + top) * Stride) + left, Samples, y * Stride, width);
            }
        }

        return new HeifPlane(Samples, Stride, width, height);
    }
}

/// <summary>Where a chroma sample lies among the two luma samples that share it in a direction.</summary>
internal enum HeifChromaPlace
{
    /// <summary>Between them.</summary>
    Middle,

    /// <summary>On the first one.</summary>
    First,

    /// <summary>On the second one.</summary>
    Second,
}

/// <summary>The decoded planes of an item, which can be a grid of coded pictures.</summary>
internal sealed class HeifPicture
{
    internal required int Width { get; init; }

    internal required int Height { get; init; }

    /// <summary>Gets the bits of a sample of the first plane.</summary>
    internal required int BitDepth { get; init; }

    /// <summary>Gets the bits of a sample of the other planes.</summary>
    internal required int ChromaBitDepth { get; init; }

    internal required int SubsamplingX { get; init; }

    internal required int SubsamplingY { get; init; }

    /// <summary>Gets the place of the chroma samples from left to right.</summary>
    internal HeifChromaPlace ChromaColumn { get; init; }

    /// <summary>Gets the place of the chroma samples from top to bottom.</summary>
    internal HeifChromaPlace ChromaRow { get; init; }

    /// <summary>Gets the planes: Y, or Y, U and V.</summary>
    internal required HeifPlane[] Planes { get; init; }

    internal required HeifColor Color { get; init; }

    /// <summary>Gets or sets what is damaged, or <see langword="null"/>.</summary>
    internal string? Damage { get; set; }

    /// <summary>Gets or sets the rows above the first damage.</summary>
    internal required int IntactRows { get; set; }
}
