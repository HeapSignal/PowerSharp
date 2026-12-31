// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>The header of a frame without references: a key frame or an intra-only frame (AV1 specification, section 5.9).</summary>
internal sealed class Av1FrameHeader
{
    internal const int MaxSegments = 8;
    internal const int RestoreNone = 0;
    internal const int RestoreWiener = 1;
    internal const int RestoreSelfGuided = 2;
    internal const int RestoreSwitchable = 3;

    private bool _showable;
    private bool _keyFrameShown;
    private bool _errorResilient = true;

    private const int SegmentationFeatures = 8;
    private const int SegmentAlternateQuantizer = 0;
    private const int SegmentAlternateLoopFilter = 1;
    private const int SegmentReferenceFrame = 5;
    private const int SegmentSkip = 6;

    /// <summary>The bits of the segmentation features: quantizer, four loop filter levels, reference frame, skip, global motion.</summary>
    private static ReadOnlySpan<byte> FeatureBits => [8, 6, 6, 6, 6, 3, 0, 0];

    private static ReadOnlySpan<byte> FeatureLimits => [255, 63, 63, 63, 63, 7, 0, 0];

    private readonly bool[] _featureEnabled = new bool[MaxSegments * SegmentationFeatures];
    private readonly short[] _featureData = new short[MaxSegments * SegmentationFeatures];

    /// <summary>Gets the slot of the frame to show again, or -1 for a frame of its own.</summary>
    internal int ShowExistingFrame { get; private set; } = -1;

    /// <summary>Gets a value indicating whether the frame predicts from others; nothing behind this field is read then.</summary>
    internal bool IsInter { get; private set; }

    internal bool ShowFrame { get; private set; }

    internal int RefreshFrameFlags { get; private set; }

    internal bool DisableCdfUpdate { get; private set; }

    internal bool AllowScreenContentTools { get; private set; }

    internal int FrameWidth { get; private set; }

    internal int FrameHeight { get; private set; }

    internal int UpscaledWidth { get; private set; }

    internal int SuperresDenominator { get; private set; }

    internal int MiColumns { get; private set; }

    internal int MiRows { get; private set; }

    internal bool AllowIntraBlockCopy { get; private set; }

    internal int[] TileColumnStarts { get; private set; } = [];

    internal int[] TileRowStarts { get; private set; } = [];

    internal int TileColumns => TileColumnStarts.Length - 1;

    internal int TileRows => TileRowStarts.Length - 1;

    internal int TileBits { get; private set; }

    internal int TileSizeBytes { get; private set; }

    internal int BaseQIndex { get; private set; }

    /// <summary>Gets the offsets of the DC quantizer index of Y, U and V.</summary>
    internal int[] DeltaQDc { get; } = new int[3];

    /// <summary>Gets the offsets of the AC quantizer index of Y (always 0), U and V.</summary>
    internal int[] DeltaQAc { get; } = new int[3];

    internal bool UsingQuantizerMatrix { get; private set; }

    /// <summary>Gets the level of the quantizer matrices of Y, U and V.</summary>
    internal int[] QuantizerMatrixLevel { get; } = new int[3];

    internal bool SegmentationEnabled { get; private set; }

    internal bool SegmentIdPreSkip { get; private set; }

    internal int LastActiveSegment { get; private set; }

    internal bool DeltaQPresent { get; private set; }

    internal int DeltaQResolution { get; private set; }

    internal bool DeltaLfPresent { get; private set; }

    internal int DeltaLfResolution { get; private set; }

    internal bool DeltaLfMulti { get; private set; }

    internal bool CodedLossless { get; private set; }

    internal bool AllLossless { get; private set; }

    internal bool[] Lossless { get; } = new bool[MaxSegments];

    /// <summary>Gets the levels for vertical and horizontal edges of Y, for U and for V.</summary>
    internal int[] LoopFilterLevel { get; } = new int[4];

    internal int LoopFilterSharpness { get; private set; }

    /// <summary>Gets what intra blocks add to the loop filter level, 0 when deltas are off.</summary>
    internal int LoopFilterIntraDelta { get; private set; }

    internal int CdefDamping { get; private set; } = 3;

    internal int CdefBits { get; private set; }

    /// <summary>Gets the primary and secondary strengths of up to 8 presets: luma primary, luma secondary, chroma primary, chroma secondary.</summary>
    internal int[] CdefStrengths { get; } = new int[8 * 4];

    internal bool CdefEnabled { get; private set; }

    internal int[] RestorationType { get; } = new int[3];

    /// <summary>Gets the size of the restoration units of Y, U and V in samples.</summary>
    internal int[] RestorationSize { get; } = new int[3];

    internal bool UsesRestoration { get; private set; }

    internal int RestorationUnitShift { get; private set; }

    internal int RestorationUvShift { get; private set; }

    internal bool TxModeSelect { get; private set; }

    internal bool ReducedTxSet { get; private set; }

    internal Av1FilmGrainParameters? FilmGrain { get; private set; }

    /// <summary>Gets where the header ends, in bytes.</summary>
    internal int ByteLength { get; private set; }

    /// <summary>Reads the header.</summary>
    /// <param name="data">The payload of a frame or frame header OBU.</param>
    /// <param name="sequence">The sequence header.</param>
    /// <param name="temporalId">The temporal layer of the OBU.</param>
    /// <param name="spatialId">The spatial layer of the OBU.</param>
    /// <param name="error">What is wrong when the result is <see langword="null"/>.</param>
    internal static Av1FrameHeader? Read(ReadOnlySpan<byte> data, Av1SequenceHeader sequence, int temporalId, int spatialId, out string? error)
    {
        var reader = new Av1BitReader(data);
        var header = new Av1FrameHeader();
        error = header.Parse(ref reader, sequence, temporalId, spatialId) ?? (reader.Overrun ? "The AV1 frame header is cut off." : null);
        header.ByteLength = reader.BytePosition;
        return error is null ? header : null;
    }

    /// <summary>Gets whether blocks of the segment are skipped without a flag of their own.</summary>
    internal bool SkipsSegment(int segment)
    {
        return _featureEnabled[(segment * SegmentationFeatures) + SegmentSkip];
    }

    /// <summary>get_qindex: the quantizer index of a segment.</summary>
    /// <param name="segment">The segment.</param>
    /// <param name="current">The index of the frame or, with delta_q, of the block.</param>
    internal int GetQIndex(int segment, int current)
    {
        int at = (segment * SegmentationFeatures) + SegmentAlternateQuantizer;
        return _featureEnabled[at] ? Math.Clamp(current + _featureData[at], 0, 255) : current;
    }

    /// <summary>Gets what a segment adds to a loop filter level.</summary>
    /// <param name="segment">The segment.</param>
    /// <param name="level">0 and 1 for vertical and horizontal edges of Y, 2 for U, 3 for V.</param>
    internal int GetLoopFilterDelta(int segment, int level)
    {
        int at = (segment * SegmentationFeatures) + SegmentAlternateLoopFilter + level;
        return _featureEnabled[at] ? _featureData[at] : 0;
    }

    private static int TileLog2(int blockSize, int target)
    {
        int k = 0;
        while (((long)blockSize << k) < target)
        {
            k++;
        }

        return k;
    }

    private static int ReadDeltaQ(ref Av1BitReader reader)
    {
        return reader.ReadFlag() ? reader.ReadSigned(6) : 0;
    }

    private string? Parse(ref Av1BitReader reader, Av1SequenceHeader sequence, int temporalId, int spatialId)
    {
        bool sizeOverride = false;
        if (sequence.ReducedStillPictureHeader)
        {
            ShowFrame = true;
            RefreshFrameFlags = 0xFF;
        }
        else if (ParseStart(ref reader, sequence))
        {
            return null;
        }

        DisableCdfUpdate = reader.ReadFlag();
        AllowScreenContentTools = sequence.ForceScreenContentTools == 2 ? reader.ReadFlag() : sequence.ForceScreenContentTools == 1;
        if (AllowScreenContentTools && sequence.ForceIntegerMv == 2)
        {
            _ = reader.ReadFlag(); // force_integer_mv, which is 1 for frames without references
        }

        if (!sequence.ReducedStillPictureHeader)
        {
            if (sequence.FrameIdNumbersPresent)
            {
                _ = reader.ReadBits(sequence.FrameIdLength); // current_frame_id
            }

            sizeOverride = reader.ReadFlag();
            _ = reader.ReadBits(sequence.OrderHintBits); // order_hint
            SkipBufferRemovalTimes(ref reader, sequence, temporalId, spatialId);
            ParseRefresh(ref reader, sequence);
        }

        ParseSize(ref reader, sequence, sizeOverride);
        AllowIntraBlockCopy = AllowScreenContentTools && UpscaledWidth == FrameWidth && reader.ReadFlag();
        if (!sequence.ReducedStillPictureHeader && !DisableCdfUpdate)
        {
            _ = reader.ReadFlag(); // disable_frame_end_update_cdf: no later frame reads these probabilities
        }

        string? error = ParseTiles(ref reader, sequence);
        if (error is not null)
        {
            return error;
        }

        ParseQuantizers(ref reader, sequence);
        ParseSegmentation(ref reader);
        ParseDeltas(ref reader);
        FindLossless();
        ParseLoopFilter(ref reader, sequence);
        ParseCdef(ref reader, sequence);
        ParseRestoration(ref reader, sequence);
        TxModeSelect = !CodedLossless && reader.ReadFlag();
        ReducedTxSet = reader.ReadFlag();
        if (sequence.FilmGrainParamsPresent && (ShowFrame || _showable) && reader.ReadFlag())
        {
            FilmGrain = Av1FilmGrainParameters.Read(ref reader, sequence, out error);
        }

        return error;
    }

    /// <summary>Reads the fields up to error_resilient_mode; true when the frame needs nothing more.</summary>
    private bool ParseStart(ref Av1BitReader reader, Av1SequenceHeader sequence)
    {
        bool timing = sequence.DecoderModelInfoPresent && !sequence.EqualPictureInterval;
        if (reader.ReadFlag())
        {
            ShowExistingFrame = (int)reader.ReadBits(3);
            ShowFrame = true;
            return true;
        }

        int frameType = (int)reader.ReadBits(2);
        ShowFrame = reader.ReadFlag();
        if (ShowFrame && timing)
        {
            _ = reader.ReadBits(sequence.FramePresentationTimeLength); // frame_presentation_time
        }

        // Frame types: 0 key, 1 inter, 2 intra-only, 3 switch.
        IsInter = (frameType & 1) != 0;
        if (IsInter)
        {
            return true;
        }

        _showable = ShowFrame ? frameType != 0 : reader.ReadFlag();
        _keyFrameShown = frameType == 0 && ShowFrame;
        if (!_keyFrameShown)
        {
            _errorResilient = reader.ReadFlag();
        }

        return false;
    }

    private static void SkipBufferRemovalTimes(ref Av1BitReader reader, Av1SequenceHeader sequence, int temporalId, int spatialId)
    {
        if (!sequence.DecoderModelInfoPresent || !reader.ReadFlag())
        {
            return;
        }

        for (int i = 0; i < sequence.OperatingPointIdc.Length; i++)
        {
            int idc = sequence.OperatingPointIdc[i];
            bool inLayer = idc == 0 || (((idc >> temporalId) & 1) != 0 && ((idc >> (spatialId + 8)) & 1) != 0);
            if (sequence.DecoderModelPresentForOperatingPoint[i] && inLayer)
            {
                _ = reader.ReadBits(sequence.BufferRemovalTimeLength);
            }
        }
    }

    private void ParseRefresh(ref Av1BitReader reader, Av1SequenceHeader sequence)
    {
        RefreshFrameFlags = _keyFrameShown ? 0xFF : (int)reader.ReadBits(8);
        if (RefreshFrameFlags != 0xFF && _errorResilient && sequence.EnableOrderHint)
        {
            for (int i = 0; i < 8; i++)
            {
                _ = reader.ReadBits(sequence.OrderHintBits); // ref_order_hint
            }
        }
    }

    private void ParseSize(ref Av1BitReader reader, Av1SequenceHeader sequence, bool sizeOverride)
    {
        UpscaledWidth = sequence.MaxFrameWidth;
        FrameHeight = sequence.MaxFrameHeight;
        if (sizeOverride)
        {
            UpscaledWidth = (int)reader.ReadBits(sequence.FrameWidthBits) + 1;
            FrameHeight = (int)reader.ReadBits(sequence.FrameHeightBits) + 1;
        }

        SuperresDenominator = sequence.EnableSuperres && reader.ReadFlag() ? (int)reader.ReadBits(3) + 9 : 8;
        FrameWidth = ((UpscaledWidth * 8) + (SuperresDenominator / 2)) / SuperresDenominator;
        MiColumns = 2 * ((FrameWidth + 7) >> 3);
        MiRows = 2 * ((FrameHeight + 7) >> 3);
        if (reader.ReadFlag())
        {
            _ = reader.ReadBits(32); // render_width_minus_1, render_height_minus_1
        }
    }

    private string? ParseTiles(ref Av1BitReader reader, Av1SequenceHeader sequence)
    {
        const int MaxTileWidth = 4096;
        const int MaxTileArea = 4096 * 2304;
        const int MaxTiles = 64;
        int shift = sequence.Use128x128Superblock ? 5 : 4;
        int columns = (MiColumns + (1 << shift) - 1) >> shift;
        int rows = (MiRows + (1 << shift) - 1) >> shift;
        int widest = MaxTileWidth >> (shift + 2);
        int largestArea = MaxTileArea >> (2 * (shift + 2));
        int leastColumnBits = TileLog2(widest, columns);
        int leastBits = Math.Max(leastColumnBits, TileLog2(largestArea, rows * columns));
        int columnBits;
        int rowBits;
        if (reader.ReadFlag())
        {
            columnBits = leastColumnBits;
            int most = TileLog2(1, Math.Min(columns, MaxTiles));
            while (columnBits < most && reader.ReadFlag())
            {
                columnBits++;
            }

            TileColumnStarts = SplitEvenly(columns, columnBits, shift, MiColumns);
            rowBits = Math.Max(leastBits - columnBits, 0);
            most = TileLog2(1, Math.Min(rows, MaxTiles));
            while (rowBits < most && reader.ReadFlag())
            {
                rowBits++;
            }

            TileRowStarts = SplitEvenly(rows, rowBits, shift, MiRows);
        }
        else
        {
            TileColumnStarts = SplitFreely(ref reader, columns, widest, shift, MiColumns, out int widestTile);
            int area = leastBits > 0 ? (rows * columns) >> (leastBits + 1) : rows * columns;
            TileRowStarts = SplitFreely(ref reader, rows, Math.Max(area / widestTile, 1), shift, MiRows, out _);
            columnBits = TileLog2(1, TileColumns);
            rowBits = TileLog2(1, TileRows);
        }

        if (TileColumns > MaxTiles || TileRows > MaxTiles)
        {
            return "The AV1 frame has more than 64 rows or columns of tiles.";
        }

        TileBits = columnBits + rowBits;
        if (TileBits > 0)
        {
            _ = reader.ReadBits(TileBits); // context_update_tile_id
            TileSizeBytes = (int)reader.ReadBits(2) + 1;
        }

        return null;
    }

    private static int[] SplitEvenly(int superblocks, int bits, int shift, int end)
    {
        int size = (superblocks + (1 << bits) - 1) >> bits;
        int count = (superblocks + size - 1) / size;
        int[] starts = new int[count + 1];
        for (int i = 0; i < count; i++)
        {
            starts[i] = (i * size) << shift;
        }

        starts[count] = end;
        return starts;
    }

    private static int[] SplitFreely(ref Av1BitReader reader, int superblocks, int most, int shift, int end, out int widest)
    {
        var starts = new System.Collections.Generic.List<int>();
        widest = 1;
        for (int start = 0; start < superblocks;)
        {
            starts.Add(start << shift);
            int size = reader.ReadNonSymmetric(Math.Min(superblocks - start, most)) + 1;
            widest = Math.Max(widest, size);
            start += size;
        }

        starts.Add(end);
        return [.. starts];
    }

    private void ParseQuantizers(ref Av1BitReader reader, Av1SequenceHeader sequence)
    {
        BaseQIndex = (int)reader.ReadBits(8);
        DeltaQDc[0] = ReadDeltaQ(ref reader);
        if (!sequence.Monochrome)
        {
            bool different = sequence.SeparateUvDeltaQ && reader.ReadFlag();
            DeltaQDc[1] = ReadDeltaQ(ref reader);
            DeltaQAc[1] = ReadDeltaQ(ref reader);
            DeltaQDc[2] = different ? ReadDeltaQ(ref reader) : DeltaQDc[1];
            DeltaQAc[2] = different ? ReadDeltaQ(ref reader) : DeltaQAc[1];
        }

        UsingQuantizerMatrix = reader.ReadFlag();
        if (UsingQuantizerMatrix)
        {
            QuantizerMatrixLevel[0] = (int)reader.ReadBits(4);
            QuantizerMatrixLevel[1] = (int)reader.ReadBits(4);
            QuantizerMatrixLevel[2] = sequence.SeparateUvDeltaQ ? (int)reader.ReadBits(4) : QuantizerMatrixLevel[1];
        }
    }

    private void ParseSegmentation(ref Av1BitReader reader)
    {
        SegmentationEnabled = reader.ReadFlag();
        if (!SegmentationEnabled)
        {
            return;
        }

        for (int i = 0; i < _featureEnabled.Length; i++)
        {
            if (!reader.ReadFlag())
            {
                continue;
            }

            int feature = i % SegmentationFeatures;
            int limit = FeatureLimits[feature];
            _featureEnabled[i] = true;
            _featureData[i] = (short)(feature < SegmentReferenceFrame
                ? Math.Clamp(reader.ReadSigned(FeatureBits[feature]), -limit, limit)
                : (int)reader.ReadBits(FeatureBits[feature]));
            LastActiveSegment = i / SegmentationFeatures;
            SegmentIdPreSkip |= feature >= SegmentReferenceFrame;
        }
    }

    private void ParseDeltas(ref Av1BitReader reader)
    {
        DeltaQPresent = BaseQIndex > 0 && reader.ReadFlag();
        if (!DeltaQPresent)
        {
            return;
        }

        DeltaQResolution = (int)reader.ReadBits(2);
        DeltaLfPresent = !AllowIntraBlockCopy && reader.ReadFlag();
        if (DeltaLfPresent)
        {
            DeltaLfResolution = (int)reader.ReadBits(2);
            DeltaLfMulti = reader.ReadFlag();
        }
    }

    private void FindLossless()
    {
        bool withoutDeltas = (DeltaQDc[0] | DeltaQDc[1] | DeltaQDc[2] | DeltaQAc[1] | DeltaQAc[2]) == 0;
        CodedLossless = true;
        for (int segment = 0; segment < MaxSegments; segment++)
        {
            Lossless[segment] = withoutDeltas && GetQIndex(segment, BaseQIndex) == 0;
            CodedLossless &= Lossless[segment];
        }

        AllLossless = CodedLossless && FrameWidth == UpscaledWidth;
    }

    private void ParseLoopFilter(ref Av1BitReader reader, Av1SequenceHeader sequence)
    {
        if (CodedLossless || AllowIntraBlockCopy)
        {
            return;
        }

        LoopFilterLevel[0] = (int)reader.ReadBits(6);
        LoopFilterLevel[1] = (int)reader.ReadBits(6);
        if (!sequence.Monochrome && (LoopFilterLevel[0] | LoopFilterLevel[1]) != 0)
        {
            LoopFilterLevel[2] = (int)reader.ReadBits(6);
            LoopFilterLevel[3] = (int)reader.ReadBits(6);
        }

        LoopFilterSharpness = (int)reader.ReadBits(3);
        if (!reader.ReadFlag())
        {
            return;
        }

        LoopFilterIntraDelta = 1;
        if (!reader.ReadFlag())
        {
            return;
        }

        // The deltas of 8 reference frames, of which the first is for intra blocks, and of 2 inter modes.
        for (int i = 0; i < 10; i++)
        {
            if (reader.ReadFlag())
            {
                int delta = reader.ReadSigned(6);
                LoopFilterIntraDelta = i == 0 ? delta : LoopFilterIntraDelta;
            }
        }
    }

    private void ParseCdef(ref Av1BitReader reader, Av1SequenceHeader sequence)
    {
        if (CodedLossless || AllowIntraBlockCopy || !sequence.EnableCdef)
        {
            return;
        }

        CdefEnabled = true;
        CdefDamping = (int)reader.ReadBits(2) + 3;
        CdefBits = (int)reader.ReadBits(2);
        int planes = sequence.Monochrome ? 2 : 4;
        for (int i = 0; i < 1 << CdefBits; i++)
        {
            for (int j = 0; j < planes; j += 2)
            {
                CdefStrengths[(i * 4) + j] = (int)reader.ReadBits(4);
                int secondary = (int)reader.ReadBits(2);
                CdefStrengths[(i * 4) + j + 1] = secondary == 3 ? 4 : secondary;
            }
        }
    }

    private void ParseRestoration(ref Av1BitReader reader, Av1SequenceHeader sequence)
    {
        if (AllLossless || AllowIntraBlockCopy || !sequence.EnableRestoration)
        {
            return;
        }

        bool chroma = false;
        for (int plane = 0; plane < sequence.PlaneCount; plane++)
        {
            RestorationType[plane] = reader.ReadBits(2) switch
            {
                1 => RestoreSwitchable,
                2 => RestoreWiener,
                3 => RestoreSelfGuided,
                _ => RestoreNone,
            };
            UsesRestoration |= RestorationType[plane] != RestoreNone;
            chroma |= plane > 0 && RestorationType[plane] != RestoreNone;
        }

        if (!UsesRestoration)
        {
            return;
        }

        RestorationUnitShift = (int)reader.ReadBits(1);
        if (sequence.Use128x128Superblock)
        {
            RestorationUnitShift++;
        }
        else if (RestorationUnitShift > 0)
        {
            RestorationUnitShift += (int)reader.ReadBits(1);
        }

        RestorationUvShift = chroma && sequence.SubsamplingX == 1 && sequence.SubsamplingY == 1 ? (int)reader.ReadBits(1) : 0;
        RestorationSize[0] = 64 << RestorationUnitShift;
        RestorationSize[1] = RestorationSize[0] >> RestorationUvShift;
        RestorationSize[2] = RestorationSize[1];
    }
}
