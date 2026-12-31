// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>A picture parameter set (clause 7.3.2.3).</summary>
internal sealed class HevcPictureParameters
{
    private const int MaxTileColumns = 20;
    private const int MaxTileRows = 22;
    private const int MaxChromaOffsets = 6;

    private HevcPictureParameters()
    {
    }

    internal int Id { get; private set; }

    internal int SequenceId { get; private set; }

    internal bool DependentSlices { get; private set; }

    internal bool OutputFlag { get; private set; }

    internal int ExtraSliceBits { get; private set; }

    internal bool SignHiding { get; private set; }

    /// <summary>Gets SliceQpY without the difference that a slice header gives.</summary>
    internal int InitialQuantizer { get; private set; }

    internal bool TransformSkip { get; private set; }

    internal int Log2MaxTransformSkip { get; private set; } = 2;

    internal bool QuantizerDelta { get; private set; }

    internal int QuantizerDeltaDepth { get; private set; }

    internal int CbOffset { get; private set; }

    internal int CrOffset { get; private set; }

    internal bool SliceChromaOffsets { get; private set; }

    internal bool TransformBypass { get; private set; }

    internal bool Tiles { get; private set; }

    internal bool WavefrontSync { get; private set; }

    /// <summary>Gets the widths of the tile columns but the last in coding tree blocks; empty when they are spaced evenly.</summary>
    internal int[] ColumnWidths { get; private set; } = [];

    /// <summary>Gets the heights of the tile rows but the last in coding tree blocks; empty when they are spaced evenly.</summary>
    internal int[] RowHeights { get; private set; } = [];

    internal int TileColumns { get; private set; } = 1;

    internal int TileRows { get; private set; } = 1;

    internal bool UniformTiles { get; private set; } = true;

    internal bool FilterAcrossTiles { get; private set; } = true;

    internal bool FilterAcrossSlices { get; private set; }

    internal bool DeblockingOverride { get; private set; }

    internal bool DeblockingDisabled { get; private set; }

    /// <summary>Gets the offset of beta, which is twice the number in the data.</summary>
    internal int BetaOffset { get; private set; }

    /// <summary>Gets the offset of tC, which is twice the number in the data.</summary>
    internal int ClipOffset { get; private set; }

    internal HevcScalingLists? ScalingLists { get; private set; }

    internal bool SliceExtension { get; private set; }

    internal bool CrossComponentPrediction { get; private set; }

    internal bool ChromaOffsetList { get; private set; }

    internal int ChromaOffsetDepth { get; private set; }

    internal int[] CbOffsets { get; private set; } = [];

    internal int[] CrOffsets { get; private set; } = [];

    internal int LumaSaoShift { get; private set; }

    internal int ChromaSaoShift { get; private set; }

    /// <summary>Gets what the data need and the decoder does not do, or <see langword="null"/>.</summary>
    internal string? Unsupported { get; private set; }

    /// <summary>Reads a picture parameter set.</summary>
    /// <param name="payload">The RBSP.</param>
    /// <param name="error">What is wrong, or <see langword="null"/>.</param>
    /// <returns>The set, or <see langword="null"/>.</returns>
    internal static HevcPictureParameters? Read(ReadOnlySpan<byte> payload, out string? error)
    {
        var reader = new HevcBitReader(payload);
        var set = new HevcPictureParameters();
        bool valid = set.ReadCore(ref reader);
        error = !valid ? "The picture parameter set of the HEVC data is not valid."
            : reader.Overrun ? "The picture parameter set of the HEVC data ends early."
            : null;
        return error is null ? set : null;
    }

    private bool ReadCore(ref HevcBitReader reader)
    {
        Id = reader.ReadUnsigned();
        SequenceId = reader.ReadUnsigned();
        DependentSlices = reader.ReadFlag();
        OutputFlag = reader.ReadFlag();
        ExtraSliceBits = (int)reader.Read(3);
        SignHiding = reader.ReadFlag();
        reader.Skip(1);
        _ = reader.ReadUnsigned();
        _ = reader.ReadUnsigned();
        InitialQuantizer = 26 + reader.ReadSigned();
        reader.Skip(1);
        TransformSkip = reader.ReadFlag();
        QuantizerDelta = reader.ReadFlag();
        QuantizerDeltaDepth = QuantizerDelta ? reader.ReadUnsigned() : 0;
        CbOffset = reader.ReadSigned();
        CrOffset = reader.ReadSigned();
        SliceChromaOffsets = reader.ReadFlag();
        reader.Skip(2);
        TransformBypass = reader.ReadFlag();
        Tiles = reader.ReadFlag();
        WavefrontSync = reader.ReadFlag();
        if (Id > 63 || SequenceId > 15 || QuantizerDeltaDepth > 3 || !IsOffset(CbOffset) || !IsOffset(CrOffset) || InitialQuantizer is < -100 or > 51)
        {
            return false;
        }

        if (Tiles && !ReadTiles(ref reader))
        {
            return false;
        }

        FilterAcrossSlices = reader.ReadFlag();
        if (reader.ReadFlag())
        {
            DeblockingOverride = reader.ReadFlag();
            DeblockingDisabled = reader.ReadFlag();
            if (!DeblockingDisabled)
            {
                BetaOffset = reader.ReadSigned() * 2;
                ClipOffset = reader.ReadSigned() * 2;
            }
        }

        if (BetaOffset is < -12 or > 12 || ClipOffset is < -12 or > 12)
        {
            return false;
        }

        if (reader.ReadFlag())
        {
            ScalingLists = HevcScalingLists.Read(ref reader);
            if (ScalingLists is null)
            {
                return false;
            }
        }

        reader.Skip(1);
        _ = reader.ReadUnsigned();
        SliceExtension = reader.ReadFlag();
        return !reader.ReadFlag() || ReadExtensions(ref reader);
    }

    private static bool IsOffset(int value)
    {
        return value is >= -12 and <= 12;
    }

    private bool ReadTiles(ref HevcBitReader reader)
    {
        long columns = reader.ReadUnsigned() + 1L;
        long rows = reader.ReadUnsigned() + 1L;
        if (columns > MaxTileColumns || rows > MaxTileRows)
        {
            return false;
        }

        TileColumns = (int)columns;
        TileRows = (int)rows;
        UniformTiles = reader.ReadFlag();
        if (!UniformTiles)
        {
            ColumnWidths = ReadSizes(ref reader, TileColumns - 1);
            RowHeights = ReadSizes(ref reader, TileRows - 1);
        }

        FilterAcrossTiles = reader.ReadFlag();
        return true;
    }

    private static int[] ReadSizes(ref HevcBitReader reader, int count)
    {
        int[] sizes = new int[count];
        for (int i = 0; i < count; i++)
        {
            // Every size behind the greatest picture is too large in the same way.
            sizes[i] = Math.Min(reader.ReadUnsigned(), ushort.MaxValue) + 1;
        }

        return sizes;
    }

    private bool ReadExtensions(ref HevcBitReader reader)
    {
        bool range = reader.ReadFlag();
        bool layers = reader.ReadFlag();
        bool depth = reader.ReadFlag();
        bool screen = reader.ReadFlag();
        reader.Skip(4);
        if (range && !ReadRangeExtension(ref reader))
        {
            return false;
        }

        // The layers behind the first are not decoded, so what their extension says does not matter.
        if (screen && (layers || depth || reader.Read(2) != 0))
        {
            Unsupported = "HEVC data with the tools for screen content are not decoded.";
        }

        return true;
    }

    private bool ReadRangeExtension(ref HevcBitReader reader)
    {
        if (TransformSkip)
        {
            int size = reader.ReadUnsigned();
            if (size > 3)
            {
                return false;
            }

            Log2MaxTransformSkip = size + 2;
        }

        CrossComponentPrediction = reader.ReadFlag();
        ChromaOffsetList = reader.ReadFlag();
        if (ChromaOffsetList)
        {
            ChromaOffsetDepth = reader.ReadUnsigned();
            long count = reader.ReadUnsigned() + 1L;
            if (ChromaOffsetDepth > 3 || count > MaxChromaOffsets)
            {
                return false;
            }

            CbOffsets = new int[count];
            CrOffsets = new int[count];
            for (int i = 0; i < count; i++)
            {
                CbOffsets[i] = reader.ReadSigned();
                CrOffsets[i] = reader.ReadSigned();
                if (!IsOffset(CbOffsets[i]) || !IsOffset(CrOffsets[i]))
                {
                    return false;
                }
            }
        }

        LumaSaoShift = reader.ReadUnsigned();
        ChromaSaoShift = reader.ReadUnsigned();
        return LumaSaoShift <= 6 && ChromaSaoShift <= 6;
    }
}
