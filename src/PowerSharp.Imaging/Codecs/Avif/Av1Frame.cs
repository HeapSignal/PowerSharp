// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>One plane of samples.</summary>
/// <param name="samples">The samples, row after row.</param>
/// <param name="stride">The samples from one row to the next.</param>
/// <param name="width">The columns that belong to the picture.</param>
/// <param name="height">The rows that belong to the picture.</param>
internal sealed class Av1Plane(ushort[] samples, int stride, int width, int height)
{
    internal ushort[] Samples { get; } = samples;

    internal int Stride { get; } = stride;

    internal int Width { get; } = width;

    internal int Height { get; } = height;

    internal Span<ushort> GetRow(int y)
    {
        return Samples.AsSpan(y * Stride, Width);
    }

    /// <summary>Makes a plane of the same or another size with the content that both have in common.</summary>
    internal Av1Plane CopyTo(int width)
    {
        var copy = new Av1Plane(new ushort[width * Height], width, width, Height);
        for (int y = 0; y < Height; y++)
        {
            GetRow(y)[..Math.Min(width, Width)].CopyTo(copy.GetRow(y));
        }

        return copy;
    }
}

/// <summary>A frame while it is decoded: samples and what the filters behind the reconstruction need to know about its blocks.</summary>
internal sealed class Av1Frame
{
    /// <summary>What the blocks leave behind for each luma sample, in bytes; the limits count it with the samples.</summary>
    private const int BlockBytes = 1;

    internal Av1Frame(Av1SequenceHeader sequence, Av1FrameHeader header)
    {
        Sequence = sequence;
        Header = header;
        Planes = new Av1Plane[sequence.PlaneCount];
        for (int plane = 0; plane < Planes.Length; plane++)
        {
            (int stride, int rows) = AllocatedSize(header, plane == 0 ? 0 : sequence.SubsamplingX, plane == 0 ? 0 : sequence.SubsamplingY);
            Planes[plane] = new Av1Plane(
                new ushort[(long)stride * rows],
                stride,
                (header.FrameWidth + SubX(plane)) >> SubX(plane),
                (header.FrameHeight + SubY(plane)) >> SubY(plane));
        }

        int units = header.MiColumns * header.MiRows;
        BlockSizes = new byte[units];
        Array.Fill(BlockSizes, (byte)Av1Sizes.Invalid);
        Skips = new bool[units];
        TransformSizes = new byte[Planes.Length][];
        for (int plane = 0; plane < Planes.Length; plane++)
        {
            TransformSizes[plane] = new byte[units >> (SubX(plane) + SubY(plane))];
        }

        CdefColumns = (header.MiColumns + 15) >> 4;
        CdefIndex = new sbyte[CdefColumns * ((header.MiRows + 15) >> 4)];
        CdefIndex.AsSpan().Fill(-1);
        SegmentIds = header.SegmentationEnabled ? new byte[units] : [];
        MotionVectors = header.AllowIntraBlockCopy ? new int[units] : [];
        VariableFilterLevels = header.SegmentationEnabled || header.DeltaLfPresent;
        FilterLevels = VariableFilterLevels ? new byte[units * 4] : [];
        Restoration = new Av1RestorationUnits?[Planes.Length];
        for (int plane = 0; plane < Planes.Length; plane++)
        {
            if (header.RestorationType[plane] != Av1FrameHeader.RestoreNone)
            {
                Restoration[plane] = new Av1RestorationUnits(
                    header.RestorationSize[plane],
                    (header.UpscaledWidth + SubX(plane)) >> SubX(plane),
                    (header.FrameHeight + SubY(plane)) >> SubY(plane));
            }
        }
    }

    internal Av1SequenceHeader Sequence { get; }

    internal Av1FrameHeader Header { get; }

    /// <summary>Gets the planes; super resolution puts wider ones in their place.</summary>
    internal Av1Plane[] Planes { get; }

    /// <summary>Gets the block size at each unit of 4 by 4 luma samples, or <see cref="Av1Sizes.Invalid"/> where no block is decoded yet.</summary>
    internal byte[] BlockSizes { get; }

    internal bool[] Skips { get; }

    /// <summary>Gets the transform size at each unit of 4 by 4 samples of a plane.</summary>
    internal byte[][] TransformSizes { get; }

    /// <summary>Gets the CDEF preset of each 64 by 64 luma samples, -1 without one.</summary>
    internal sbyte[] CdefIndex { get; }

    internal int CdefColumns { get; }

    internal byte[] SegmentIds { get; }

    /// <summary>Gets the vectors of blocks that are copied: the row in the upper 16 bits, the column in the lower ones, in eighths. 0 for others.</summary>
    internal int[] MotionVectors { get; }

    /// <summary>Gets a value indicating whether <see cref="FilterLevels"/> are used in place of those of the header.</summary>
    internal bool VariableFilterLevels { get; }

    /// <summary>Gets the four loop filter levels of each unit.</summary>
    internal byte[] FilterLevels { get; }

    internal Av1RestorationUnits?[] Restoration { get; }

    internal int SubX(int plane)
    {
        return plane == 0 ? 0 : Sequence.SubsamplingX;
    }

    internal int SubY(int plane)
    {
        return plane == 0 ? 0 : Sequence.SubsamplingY;
    }

    /// <summary>Gets how many bytes a frame takes, its filters included.</summary>
    internal static long MeasureBytes(Av1SequenceHeader sequence, Av1FrameHeader header)
    {
        (int stride, int rows) = AllocatedSize(header, 0, 0);
        long samples = (long)Math.Max(stride, header.UpscaledWidth) * rows;
        long chroma = sequence.Monochrome ? 0 : 2 * ((samples >> (sequence.SubsamplingX + sequence.SubsamplingY)) + 1);

        // Filters write into a second set of planes.
        return ((samples + chroma) * sizeof(ushort) * 2) + (samples * BlockBytes);
    }

    // Transform blocks reach behind the last column and row, at most to the next multiple of 64 samples.
    private static (int Stride, int Rows) AllocatedSize(Av1FrameHeader header, int subX, int subY)
    {
        int columns = ((header.MiColumns * 4) + 63) & ~63;
        int rows = ((header.MiRows * 4) + 63) & ~63;
        return ((columns >> subX) + (subX << 5), (rows >> subY) + (subY << 5));
    }
}

/// <summary>The loop restoration units of a plane (AV1 specification, sections 5.11.57 and 5.11.58).</summary>
internal sealed class Av1RestorationUnits
{
    internal Av1RestorationUnits(int size, int width, int height)
    {
        Size = size;
        Columns = Math.Max((width + (size >> 1)) / size, 1);
        Rows = Math.Max((height + (size >> 1)) / size, 1);
        Types = new byte[Columns * Rows];
        Coefficients = new sbyte[Columns * Rows * 6];
        Sets = new byte[Columns * Rows];
    }

    internal int Size { get; }

    internal int Columns { get; }

    internal int Rows { get; }

    internal byte[] Types { get; }

    /// <summary>Gets six values of each unit: the vertical and the horizontal Wiener taps, or the two weights of the self-guided filter.</summary>
    internal sbyte[] Coefficients { get; }

    /// <summary>Gets the parameter set of the self-guided filter of each unit.</summary>
    internal byte[] Sets { get; }
}
