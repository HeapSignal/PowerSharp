// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>A slice segment header (clause 7.3.6) of a slice that needs no other pictures.</summary>
internal sealed class HevcSliceHeader
{
    private const int SliceTypeIntra = 2;
    private const int NalFirstRandomAccess = 16;
    private const int NalLastRandomAccess = 23;
    private const int NalInstantRefresh = 19;
    private const int NalInstantRefreshWithoutLeading = 20;

    private HevcSliceHeader()
    {
    }

    internal bool FirstInPicture { get; private set; }

    internal bool Dependent { get; private set; }

    /// <summary>Gets the first coding tree block of the segment, counted in rows of the picture.</summary>
    internal int SegmentAddress { get; private set; }

    /// <summary>Gets SliceAddrRs: the first coding tree block of the slice that the segment belongs to.</summary>
    internal int SliceAddress { get; private set; }

    internal bool LumaSao { get; private set; }

    internal bool ChromaSao { get; private set; }

    /// <summary>Gets SliceQpY.</summary>
    internal int Quantizer { get; private set; }

    internal int CbOffset { get; private set; }

    internal int CrOffset { get; private set; }

    internal bool ChromaOffsets { get; private set; }

    internal bool DeblockingDisabled { get; private set; }

    internal int BetaOffset { get; private set; }

    internal int ClipOffset { get; private set; }

    internal bool FilterAcrossSlices { get; private set; }

    /// <summary>Gets the bytes of the header in the RBSP; the coded data start behind them.</summary>
    internal int ByteLength { get; private set; }

    /// <summary>Tells the picture parameter set of a slice segment without the rest of its header.</summary>
    internal static int ReadPictureParameterId(ReadOnlySpan<byte> payload, int nalType, out bool first)
    {
        var reader = new HevcBitReader(payload);
        first = reader.ReadFlag();
        reader.Skip(nalType is >= NalFirstRandomAccess and <= NalLastRandomAccess ? 1 : 0);
        int id = reader.ReadUnsigned();
        return reader.Overrun ? -1 : id;
    }

    /// <summary>Reads a slice segment header.</summary>
    /// <param name="payload">The RBSP of the slice segment.</param>
    /// <param name="nalType">nal_unit_type.</param>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    /// <param name="layout">The coding tree blocks of the picture.</param>
    /// <param name="previous">The header before it in the same picture, which a dependent segment goes on with.</param>
    /// <param name="error">What is wrong, or <see langword="null"/>.</param>
    /// <param name="unsupported">Whether the header is valid, but of a slice that needs other pictures.</param>
    /// <returns>The header, or <see langword="null"/>.</returns>
    internal static HevcSliceHeader? Read(
        ReadOnlySpan<byte> payload,
        int nalType,
        HevcSequenceParameters sequence,
        HevcPictureParameters picture,
        HevcLayout layout,
        HevcSliceHeader? previous,
        out string? error,
        out bool unsupported)
    {
        var reader = new HevcBitReader(payload);
        bool first = reader.ReadFlag();
        reader.Skip(nalType is >= NalFirstRandomAccess and <= NalLastRandomAccess ? 1 : 0);
        _ = reader.ReadUnsigned();
        bool dependent = false;
        long address = 0;
        unsupported = false;
        error = null;
        if (!first)
        {
            dependent = picture.DependentSlices && reader.ReadFlag();
            address = reader.Read(BitLength(layout.Count));
        }

        if (address >= layout.Count || (dependent && previous is null))
        {
            error = "A slice of the HEVC data does not have a valid place.";
            return null;
        }

        HevcSliceHeader header = dependent ? (HevcSliceHeader)previous!.MemberwiseClone() : new HevcSliceHeader { SliceAddress = (int)address };
        header.FirstInPicture = first;
        header.Dependent = dependent;
        header.SegmentAddress = (int)address;
        if (!dependent && !header.ReadSlice(ref reader, nalType, sequence, picture, out unsupported))
        {
            error = unsupported ? "The HEVC picture needs other pictures." : "A slice header of the HEVC data is not valid.";
            return null;
        }

        if (picture.Tiles || picture.WavefrontSync)
        {
            // The substreams follow each other without gaps, so their places are not needed.
            int count = reader.ReadUnsigned();
            if (count > 0)
            {
                long bits = reader.ReadUnsigned() + 1L;
                reader.Skip(count * Math.Min(bits, 32));
            }
        }

        if (picture.SliceExtension)
        {
            reader.Skip(reader.ReadUnsigned() * 8L);
        }

        reader.Skip(1);
        reader.Align();
        if (reader.Overrun)
        {
            error = "A slice header of the HEVC data ends early.";
            return null;
        }

        header.ByteLength = (int)(reader.Position >> 3);
        return header;
    }

    private static int BitLength(int count)
    {
        return count <= 1 ? 0 : 32 - BitOperations.LeadingZeroCount((uint)count - 1);
    }

    private bool ReadSlice(ref HevcBitReader reader, int nalType, HevcSequenceParameters sequence, HevcPictureParameters picture, out bool unsupported)
    {
        reader.Skip(picture.ExtraSliceBits);
        int type = reader.ReadUnsigned();
        unsupported = type < SliceTypeIntra && !reader.Overrun;
        if (type != SliceTypeIntra)
        {
            return false;
        }

        reader.Skip(picture.OutputFlag ? 1 : 0);
        if (nalType is not (NalInstantRefresh or NalInstantRefreshWithoutLeading) && !SkipReferences(ref reader, sequence))
        {
            return false;
        }

        if (sequence.SampleAdaptiveOffset)
        {
            LumaSao = reader.ReadFlag();
            ChromaSao = sequence.ChromaFormat != 0 && reader.ReadFlag();
        }

        Quantizer = picture.InitialQuantizer + reader.ReadSigned();
        if (picture.SliceChromaOffsets)
        {
            CbOffset = reader.ReadSigned();
            CrOffset = reader.ReadSigned();
        }

        ChromaOffsets = picture.ChromaOffsetList && reader.ReadFlag();
        bool different = picture.DeblockingOverride && reader.ReadFlag();
        DeblockingDisabled = picture.DeblockingDisabled;
        BetaOffset = picture.BetaOffset;
        ClipOffset = picture.ClipOffset;
        if (different)
        {
            DeblockingDisabled = reader.ReadFlag();
            if (!DeblockingDisabled)
            {
                BetaOffset = reader.ReadSigned() * 2;
                ClipOffset = reader.ReadSigned() * 2;
            }
        }

        FilterAcrossSlices = picture.FilterAcrossSlices;
        if (picture.FilterAcrossSlices && (LumaSao || ChromaSao || !DeblockingDisabled))
        {
            FilterAcrossSlices = reader.ReadFlag();
        }

        return Quantizer >= -6 * (sequence.LumaDepth - 8) && Quantizer <= 51
            && CbOffset is >= -12 and <= 12 && CrOffset is >= -12 and <= 12
            && BetaOffset is >= -12 and <= 12 && ClipOffset is >= -12 and <= 12;
    }

    // The pictures that later pictures may use. An intra picture brings them along, unless it starts the numbering anew.
    private static bool SkipReferences(ref HevcBitReader reader, HevcSequenceParameters sequence)
    {
        reader.Skip(sequence.PictureOrderBits);
        int[] sets = sequence.ReferenceSets;
        if (!reader.ReadFlag())
        {
            if (HevcSequenceParameters.ReadReferenceSet(ref reader, sets, sets.Length, inSlice: true) < 0)
            {
                return false;
            }
        }
        else
        {
            reader.Skip(BitLength(sets.Length));
        }

        if (sequence.LongTermReferences)
        {
            int listed = sequence.LongTermReferenceCount > 0 ? reader.ReadUnsigned() : 0;
            int written = reader.ReadUnsigned();
            for (long i = 0; i < (long)listed + written && !reader.Overrun; i++)
            {
                reader.Skip(i < listed ? BitLength(sequence.LongTermReferenceCount) : sequence.PictureOrderBits + 1);
                if (reader.ReadFlag())
                {
                    _ = reader.ReadUnsigned();
                }
            }
        }

        reader.Skip(sequence.TemporalMotion ? 1 : 0);
        return !reader.Overrun;
    }
}
