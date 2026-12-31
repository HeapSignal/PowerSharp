// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Imaging.Codecs.IsoBmff;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>What sample adaptive offset does to a coding tree block of one component (clause 7.4.9.3).</summary>
internal struct HevcSaoParameters
{
    /// <summary>0 for nothing, 1 for a band offset and 2 for an edge offset.</summary>
    internal byte Type;

    /// <summary>The first band, or the direction of the edges.</summary>
    internal byte Class;

    internal short Offset0;

    internal short Offset1;

    internal short Offset2;

    internal short Offset3;
}

/// <summary>A picture while it is decoded: samples and what the filters behind the reconstruction need to know about its blocks.</summary>
internal sealed class HevcFrame
{
    /// <summary>The bit of <see cref="Blocks"/> for an edge at the left of the block that is filtered.</summary>
    internal const int LeftEdge = 1;

    /// <summary>The bit of <see cref="Blocks"/> for an edge at the top of the block that is filtered.</summary>
    internal const int TopEdge = 2;

    /// <summary>The place of the prediction mode in <see cref="Blocks"/>.</summary>
    internal const int ModeShift = 2;

    /// <summary>The bit of <see cref="CodingBlocks"/> for samples that the filters leave alone.</summary>
    internal const int Unfiltered = 4;

    /// <summary>The bits of <see cref="CodingBlocks"/> with the depth of the coding unit.</summary>
    internal const int DepthMask = 3;

    internal HevcFrame(HevcSequenceParameters sequence, HevcPictureParameters picture, HevcLayout layout)
    {
        Sequence = sequence;
        Picture = picture;
        Layout = layout;
        Planes = new HeifPlane[sequence.ChromaFormat == 0 ? 1 : 3];
        for (int plane = 0; plane < Planes.Length; plane++)
        {
            int width = sequence.Width >> (plane == 0 ? 0 : sequence.ChromaShiftX);
            int height = sequence.Height >> (plane == 0 ? 0 : sequence.ChromaShiftY);
            Planes[plane] = new HeifPlane(new ushort[width * height], width, width, height);
        }

        BlockStride = sequence.Width >> 2;
        Blocks = new byte[BlockStride * (sequence.Height >> 2)];
        CodingBlockStride = sequence.Width >> sequence.Log2MinCodingBlock;
        int codingBlocks = CodingBlockStride * (sequence.Height >> sequence.Log2MinCodingBlock);
        CodingBlocks = new byte[codingBlocks];
        Quantizers = new sbyte[codingBlocks];
        SliceOf = new int[layout.Count];
        SliceOf.AsSpan().Fill(-1);
        Sao = sequence.SampleAdaptiveOffset ? new HevcSaoParameters[layout.Count * Planes.Length] : [];
    }

    internal HevcSequenceParameters Sequence { get; }

    internal HevcPictureParameters Picture { get; }

    internal HevcLayout Layout { get; }

    /// <summary>Gets the planes: Y, or Y, Cb and Cr.</summary>
    internal HeifPlane[] Planes { get; private set; }

    /// <summary>Gets a byte for each 4x4 luma samples: two edge bits and the prediction mode.</summary>
    internal byte[] Blocks { get; }

    internal int BlockStride { get; }

    /// <summary>Gets a byte for each of the smallest coding blocks: the depth and <see cref="Unfiltered"/>.</summary>
    internal byte[] CodingBlocks { get; }

    internal int CodingBlockStride { get; }

    /// <summary>Gets QpY for each of the smallest coding blocks.</summary>
    internal sbyte[] Quantizers { get; }

    /// <summary>Gets the slice of each coding tree block as a number in <see cref="Slices"/>, or -1 for blocks that are not decoded.</summary>
    internal int[] SliceOf { get; }

    internal List<HevcSliceHeader> Slices { get; } = [];

    /// <summary>Gets the parameters of all coding tree blocks of the first component, then those of the others.</summary>
    internal HevcSaoParameters[] Sao { get; }

    /// <summary>Gets or sets a value that tells whether some coding unit is left alone by the filters.</summary>
    internal bool HasUnfiltered { get; set; }

    /// <summary>Gives the bytes that a frame takes, for the limits.</summary>
    internal static long MeasureBytes(HevcSequenceParameters sequence)
    {
        long samples = (long)sequence.Width * sequence.Height;
        long chroma = sequence.ChromaFormat == 0 ? 0 : 2 * (samples >> (sequence.ChromaShiftX + sequence.ChromaShiftY));

        // Two bytes for a sample, one for 4x4 samples, two for 8x8 samples, and under 64 for a coding tree block of at least 16x16.
        return ((samples + chroma) * 2) + (samples / 16) + (samples / 32) + (samples / 4);
    }

    /// <summary>Cuts off what the sequence parameter set does not show.</summary>
    internal void Crop()
    {
        HevcSequenceParameters sequence = Sequence;
        for (int plane = 0; plane < Planes.Length; plane++)
        {
            int shiftX = plane == 0 ? 0 : sequence.ChromaShiftX;
            int shiftY = plane == 0 ? 0 : sequence.ChromaShiftY;
            Planes[plane] = Planes[plane].Crop(
                sequence.CropLeft >> shiftX,
                sequence.CropTop >> shiftY,
                sequence.CroppedWidth >> shiftX,
                sequence.CroppedHeight >> shiftY);
        }
    }

    internal HevcSliceHeader GetSlice(int treeBlock)
    {
        return Slices[SliceOf[treeBlock]];
    }
}
