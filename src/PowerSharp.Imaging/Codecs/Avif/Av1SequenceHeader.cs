// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>The sequence header of an AV1 bitstream (AV1 specification, section 5.5).</summary>
internal sealed class Av1SequenceHeader
{
    internal int Profile { get; private set; }

    internal bool ReducedStillPictureHeader { get; private set; }

    internal bool DecoderModelInfoPresent { get; private set; }

    internal bool EqualPictureInterval { get; private set; }

    internal int BufferRemovalTimeLength { get; private set; }

    internal int FramePresentationTimeLength { get; private set; }

    internal int[] OperatingPointIdc { get; private set; } = [];

    internal bool[] DecoderModelPresentForOperatingPoint { get; private set; } = [];

    internal int FrameWidthBits { get; private set; }

    internal int FrameHeightBits { get; private set; }

    internal int MaxFrameWidth { get; private set; }

    internal int MaxFrameHeight { get; private set; }

    internal bool FrameIdNumbersPresent { get; private set; }

    internal int FrameIdLength { get; private set; }

    internal bool Use128x128Superblock { get; private set; }

    internal bool EnableFilterIntra { get; private set; }

    internal bool EnableIntraEdgeFilter { get; private set; }

    /// <summary>Gets the value of all frames, or 2 when each frame has its own.</summary>
    internal int ForceScreenContentTools { get; private set; }

    /// <summary>Gets the value of all frames, or 2 when each frame has its own.</summary>
    internal int ForceIntegerMv { get; private set; }

    internal bool EnableOrderHint { get; private set; }

    internal int OrderHintBits { get; private set; }

    internal bool EnableSuperres { get; private set; }

    internal bool EnableCdef { get; private set; }

    internal bool EnableRestoration { get; private set; }

    internal bool FilmGrainParamsPresent { get; private set; }

    internal int BitDepth { get; private set; }

    internal bool Monochrome { get; private set; }

    internal int PlaneCount => Monochrome ? 1 : 3;

    internal int SubsamplingX { get; private set; }

    internal int SubsamplingY { get; private set; }

    internal int ColorPrimaries { get; private set; }

    internal int TransferCharacteristics { get; private set; }

    internal int MatrixCoefficients { get; private set; }

    internal bool FullRange { get; private set; }

    /// <summary>Gets chroma_sample_position: 0 unknown, 1 vertical (between two luma rows, on a luma column), 2 on a luma sample.</summary>
    internal int ChromaSamplePosition { get; private set; }

    internal bool SeparateUvDeltaQ { get; private set; }

    /// <summary>Reads a sequence header OBU.</summary>
    /// <param name="data">The payload of the OBU.</param>
    /// <param name="error">What is wrong when the result is <see langword="null"/>.</param>
    internal static Av1SequenceHeader? Read(ReadOnlySpan<byte> data, out string? error)
    {
        var reader = new Av1BitReader(data);
        var header = new Av1SequenceHeader();
        error = header.Parse(ref reader) ?? (reader.Overrun ? "The AV1 sequence header is cut off." : null);
        return error is null ? header : null;
    }

    private string? Parse(ref Av1BitReader reader)
    {
        Profile = (int)reader.ReadBits(3);
        if (Profile > 2)
        {
            return "The AV1 profile is not one of 0 to 2.";
        }

        _ = reader.ReadFlag(); // still_picture
        ReducedStillPictureHeader = reader.ReadFlag();
        if (ReducedStillPictureHeader)
        {
            _ = reader.ReadBits(5); // seq_level_idx
            OperatingPointIdc = [0];
            DecoderModelPresentForOperatingPoint = [false];
        }
        else
        {
            ParseOperatingPoints(ref reader);
        }

        FrameWidthBits = (int)reader.ReadBits(4) + 1;
        FrameHeightBits = (int)reader.ReadBits(4) + 1;
        MaxFrameWidth = (int)reader.ReadBits(FrameWidthBits) + 1;
        MaxFrameHeight = (int)reader.ReadBits(FrameHeightBits) + 1;
        FrameIdNumbersPresent = !ReducedStillPictureHeader && reader.ReadFlag();
        if (FrameIdNumbersPresent)
        {
            FrameIdLength = (int)reader.ReadBits(4) + 2;
            FrameIdLength += (int)reader.ReadBits(3) + 1;
        }

        Use128x128Superblock = reader.ReadFlag();
        EnableFilterIntra = reader.ReadFlag();
        EnableIntraEdgeFilter = reader.ReadFlag();
        ForceScreenContentTools = 2;
        ForceIntegerMv = 2;
        if (!ReducedStillPictureHeader)
        {
            ParseInterTools(ref reader);
        }

        EnableSuperres = reader.ReadFlag();
        EnableCdef = reader.ReadFlag();
        EnableRestoration = reader.ReadFlag();
        ParseColorConfig(ref reader);
        FilmGrainParamsPresent = reader.ReadFlag();
        return MatrixCoefficients == 0 && !Monochrome && (SubsamplingX | SubsamplingY) != 0
            ? "The identity matrix needs chroma without subsampling."
            : null;
    }

    private void ParseOperatingPoints(ref Av1BitReader reader)
    {
        int bufferDelayLength = 0;
        if (reader.ReadFlag())
        {
            _ = reader.ReadBits(32); // num_units_in_display_tick
            _ = reader.ReadBits(32); // time_scale
            EqualPictureInterval = reader.ReadFlag();
            if (EqualPictureInterval)
            {
                reader.SkipVariableLength(); // num_ticks_per_picture_minus_1
            }

            DecoderModelInfoPresent = reader.ReadFlag();
            if (DecoderModelInfoPresent)
            {
                bufferDelayLength = (int)reader.ReadBits(5) + 1;
                _ = reader.ReadBits(32); // num_units_in_decoding_tick
                BufferRemovalTimeLength = (int)reader.ReadBits(5) + 1;
                FramePresentationTimeLength = (int)reader.ReadBits(5) + 1;
            }
        }

        bool initialDisplayDelayPresent = reader.ReadFlag();
        int count = (int)reader.ReadBits(5) + 1;
        OperatingPointIdc = new int[count];
        DecoderModelPresentForOperatingPoint = new bool[count];
        for (int i = 0; i < count; i++)
        {
            OperatingPointIdc[i] = (int)reader.ReadBits(12);
            if (reader.ReadBits(5) > 7)
            {
                _ = reader.ReadFlag(); // seq_tier
            }

            if (DecoderModelInfoPresent && reader.ReadFlag())
            {
                DecoderModelPresentForOperatingPoint[i] = true;
                _ = reader.ReadBits(bufferDelayLength); // decoder_buffer_delay
                _ = reader.ReadBits(bufferDelayLength); // encoder_buffer_delay
                _ = reader.ReadFlag(); // low_delay_mode_flag
            }

            if (initialDisplayDelayPresent && reader.ReadFlag())
            {
                _ = reader.ReadBits(4); // initial_display_delay_minus_1
            }
        }
    }

    private void ParseInterTools(ref Av1BitReader reader)
    {
        _ = reader.ReadBits(4); // enable_interintra_compound, enable_masked_compound, enable_warped_motion, enable_dual_filter
        EnableOrderHint = reader.ReadFlag();
        if (EnableOrderHint)
        {
            _ = reader.ReadBits(2); // enable_jnt_comp, enable_ref_frame_mvs
        }

        if (!reader.ReadFlag())
        {
            ForceScreenContentTools = (int)reader.ReadBits(1);
        }

        if (ForceScreenContentTools > 0 && !reader.ReadFlag())
        {
            ForceIntegerMv = (int)reader.ReadBits(1);
        }

        if (EnableOrderHint)
        {
            OrderHintBits = (int)reader.ReadBits(3) + 1;
        }
    }

    private void ParseColorConfig(ref Av1BitReader reader)
    {
        bool highBitDepth = reader.ReadFlag();
        BitDepth = !highBitDepth ? 8 : Profile == 2 && reader.ReadFlag() ? 12 : 10;
        Monochrome = Profile != 1 && reader.ReadFlag();
        ColorPrimaries = 2;
        TransferCharacteristics = 2;
        MatrixCoefficients = 2;
        if (reader.ReadFlag())
        {
            ColorPrimaries = (int)reader.ReadBits(8);
            TransferCharacteristics = (int)reader.ReadBits(8);
            MatrixCoefficients = (int)reader.ReadBits(8);
        }

        if (Monochrome)
        {
            FullRange = reader.ReadFlag();
            SubsamplingX = 1;
            SubsamplingY = 1;
            return;
        }

        if (ColorPrimaries == 1 && TransferCharacteristics == 13 && MatrixCoefficients == 0)
        {
            FullRange = true;
        }
        else
        {
            FullRange = reader.ReadFlag();
            if (Profile == 0)
            {
                SubsamplingX = 1;
                SubsamplingY = 1;
            }
            else if (Profile == 2)
            {
                SubsamplingX = BitDepth < 12 ? 1 : (int)reader.ReadBits(1);
                SubsamplingY = BitDepth == 12 && SubsamplingX == 1 ? (int)reader.ReadBits(1) : 0;
            }

            if (SubsamplingX == 1 && SubsamplingY == 1)
            {
                ChromaSamplePosition = (int)reader.ReadBits(2);
            }
        }

        SeparateUvDeltaQ = reader.ReadFlag();
    }
}
