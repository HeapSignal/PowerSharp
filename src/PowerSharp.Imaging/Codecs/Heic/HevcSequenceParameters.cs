// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>What the numbers of a picture mean (ITU-T H.273), as the data themselves say it.</summary>
/// <param name="Primaries">The code of the color primaries; 2 when nothing is said.</param>
/// <param name="Transfer">The code of the transfer characteristics; 2 when nothing is said.</param>
/// <param name="Matrix">The code of the matrix coefficients; 2 when nothing is said.</param>
/// <param name="FullRange">Whether black and white are the least and the greatest number.</param>
internal readonly record struct HevcColor(int Primaries, int Transfer, int Matrix, bool FullRange)
{
    /// <summary>Gets the meaning of pictures that say nothing.</summary>
    internal static HevcColor Unspecified => new(2, 2, 2, false);
}

/// <summary>A sequence parameter set (clause 7.3.2.2).</summary>
internal sealed class HevcSequenceParameters
{
    private const int MaxSide = 65535;
    private const int ExtendedAspectRatio = 255;
    private const int MaxReferenceSets = 64;
    private const int MaxReferencePictures = 16;

    private HevcSequenceParameters()
    {
    }

    internal int Id { get; private set; }

    /// <summary>Gets ChromaArrayType: 0 for gray, 1 for 4:2:0, 2 for 4:2:2 and 3 for 4:4:4.</summary>
    internal int ChromaFormat { get; private set; }

    /// <summary>Gets the binary logarithm of the luma columns for one chroma column.</summary>
    internal int ChromaShiftX => ChromaFormat is 1 or 2 ? 1 : 0;

    /// <summary>Gets the binary logarithm of the luma rows for one chroma row.</summary>
    internal int ChromaShiftY => ChromaFormat == 1 ? 1 : 0;

    internal int Width { get; private set; }

    internal int Height { get; private set; }

    /// <summary>Gets the luma columns that are cut off at the left.</summary>
    internal int CropLeft { get; private set; }

    /// <summary>Gets the luma rows that are cut off at the top.</summary>
    internal int CropTop { get; private set; }

    internal int CroppedWidth { get; private set; }

    internal int CroppedHeight { get; private set; }

    internal int LumaDepth { get; private set; }

    internal int ChromaDepth { get; private set; }

    internal int PictureOrderBits { get; private set; }

    internal int Log2MinCodingBlock { get; private set; }

    internal int Log2CodingTree { get; private set; }

    internal int Log2MinTransform { get; private set; }

    internal int Log2MaxTransform { get; private set; }

    internal int MaxIntraDepth { get; private set; }

    /// <summary>Gets the scaling lists, or <see langword="null"/> when all factors are 16.</summary>
    internal HevcScalingLists? ScalingLists { get; private set; }

    internal bool SampleAdaptiveOffset { get; private set; }

    internal bool Pcm { get; private set; }

    internal int PcmLumaDepth { get; private set; }

    internal int PcmChromaDepth { get; private set; }

    internal int Log2MinPcm { get; private set; }

    internal int Log2MaxPcm { get; private set; }

    internal bool PcmWithoutLoopFilter { get; private set; }

    /// <summary>Gets for each short-term reference picture set how many pictures it names.</summary>
    internal int[] ReferenceSets { get; private set; } = [];

    internal bool LongTermReferences { get; private set; }

    internal int LongTermReferenceCount { get; private set; }

    internal bool TemporalMotion { get; private set; }

    internal bool StrongSmoothing { get; private set; }

    /// <summary>Gets chroma_sample_loc_type_top_field: where the chroma samples of 4:2:0 lie.</summary>
    internal int ChromaLocation { get; private set; }

    internal HevcColor Color { get; private set; } = HevcColor.Unspecified;

    internal bool TransformSkipRotation { get; private set; }

    internal bool TransformSkipContext { get; private set; }

    internal bool ImplicitResidualDpcm { get; private set; }

    internal bool SmoothingDisabled { get; private set; }

    internal bool PersistentRice { get; private set; }

    internal bool BoundaryFilterDisabled { get; private set; }

    /// <summary>Gets what the data need and the decoder does not do, or <see langword="null"/>.</summary>
    internal string? Unsupported { get; private set; }

    /// <summary>Reads a sequence parameter set.</summary>
    /// <param name="payload">The RBSP.</param>
    /// <param name="error">What is wrong, or <see langword="null"/>.</param>
    /// <returns>The set, or <see langword="null"/>.</returns>
    internal static HevcSequenceParameters? Read(ReadOnlySpan<byte> payload, out string? error)
    {
        var reader = new HevcBitReader(payload);
        var set = new HevcSequenceParameters();
        error = set.ReadCore(ref reader);
        if (error is null && reader.Overrun)
        {
            error = "The sequence parameter set of the HEVC data ends early.";
        }

        return error is null ? set : null;
    }

    /// <summary>Reads st_ref_pic_set( ) of clause 7.3.7 for the number of its pictures, which the fields behind it need.</summary>
    /// <param name="reader">The reader at the first field.</param>
    /// <param name="sets">The pictures of the sets before it.</param>
    /// <param name="index">The number of this set.</param>
    /// <param name="inSlice">Whether the set stands in a slice header.</param>
    /// <returns>The number of pictures, or -1 when the set is not valid.</returns>
    internal static int ReadReferenceSet(ref HevcBitReader reader, ReadOnlySpan<int> sets, int index, bool inSlice)
    {
        if (index != 0 && reader.ReadFlag())
        {
            long source = index - 1L - (inSlice ? reader.ReadUnsigned() : 0);
            _ = reader.ReadFlag();
            _ = reader.ReadUnsigned();
            if (source < 0)
            {
                return -1;
            }

            int count = 0;
            for (int i = 0; i <= sets[(int)source]; i++)
            {
                bool used = reader.ReadFlag();
                count += used || reader.ReadFlag() ? 1 : 0;
            }

            return count <= MaxReferencePictures ? count : -1;
        }

        int negative = reader.ReadUnsigned();
        int positive = reader.ReadUnsigned();
        if (negative > MaxReferencePictures || positive > MaxReferencePictures - negative)
        {
            return -1;
        }

        for (int i = 0; i < negative + positive; i++)
        {
            _ = reader.ReadUnsigned();
            _ = reader.ReadFlag();
        }

        return negative + positive;
    }

    private string? ReadCore(ref HevcBitReader reader)
    {
        reader.Skip(4);
        int subLayers = (int)reader.Read(3);
        reader.Skip(1);
        SkipProfileTierLevel(ref reader, subLayers);
        Id = reader.ReadUnsigned();
        ChromaFormat = reader.ReadUnsigned();
        if (Id > 15 || ChromaFormat > 3)
        {
            return "The sequence parameter set of the HEVC data is not valid.";
        }

        if (ChromaFormat == 3 && reader.ReadFlag())
        {
            Unsupported = "HEVC data with separate colour planes are not decoded.";
        }

        Width = reader.ReadUnsigned();
        Height = reader.ReadUnsigned();
        if (Width is 0 or > MaxSide || Height is 0 or > MaxSide)
        {
            return "The size of the HEVC picture is not valid.";
        }

        if (!ReadCrop(ref reader))
        {
            return "The HEVC data cut off the whole picture.";
        }

        LumaDepth = reader.ReadUnsigned() + 8;
        ChromaDepth = reader.ReadUnsigned() + 8;
        PictureOrderBits = reader.ReadUnsigned() + 4;
        if (LumaDepth > 16 || ChromaDepth > 16 || PictureOrderBits > 16)
        {
            return "The sequence parameter set of the HEVC data is not valid.";
        }

        if (LumaDepth > 12 || ChromaDepth > 12)
        {
            Unsupported ??= "HEVC data of more than 12 bits for a sample are not decoded.";
        }

        for (int i = reader.ReadFlag() ? 0 : subLayers; i <= subLayers; i++)
        {
            _ = reader.ReadUnsigned();
            _ = reader.ReadUnsigned();
            _ = reader.ReadUnsigned();
        }

        return ReadBlockSizes(ref reader) ? ReadTools(ref reader, subLayers) : "The block sizes of the HEVC data are not valid.";
    }

    private bool ReadCrop(ref HevcBitReader reader)
    {
        CroppedWidth = Width;
        CroppedHeight = Height;
        if (!reader.ReadFlag())
        {
            return true;
        }

        long left = (long)reader.ReadUnsigned() << ChromaShiftX;
        long right = (long)reader.ReadUnsigned() << ChromaShiftX;
        long top = (long)reader.ReadUnsigned() << ChromaShiftY;
        long bottom = (long)reader.ReadUnsigned() << ChromaShiftY;
        if (left + right >= Width || top + bottom >= Height)
        {
            return false;
        }

        CropLeft = (int)left;
        CropTop = (int)top;
        CroppedWidth = (int)(Width - left - right);
        CroppedHeight = (int)(Height - top - bottom);
        return true;
    }

    private bool ReadBlockSizes(ref HevcBitReader reader)
    {
        long minCoding = reader.ReadUnsigned() + 3L;
        long tree = minCoding + reader.ReadUnsigned();
        long minTransform = reader.ReadUnsigned() + 2L;
        long maxTransform = minTransform + reader.ReadUnsigned();
        _ = reader.ReadUnsigned();
        long depth = reader.ReadUnsigned();
        if (tree is < 4 or > 6 || minTransform >= minCoding || maxTransform > Math.Min(tree, 5) || depth > tree - minTransform)
        {
            return false;
        }

        Log2MinCodingBlock = (int)minCoding;
        Log2CodingTree = (int)tree;
        Log2MinTransform = (int)minTransform;
        Log2MaxTransform = (int)maxTransform;
        MaxIntraDepth = (int)depth;
        int mask = (1 << Log2MinCodingBlock) - 1;
        return (Width & mask) == 0 && (Height & mask) == 0;
    }

    private string? ReadTools(ref HevcBitReader reader, int subLayers)
    {
        if (reader.ReadFlag())
        {
            ScalingLists = reader.ReadFlag() ? HevcScalingLists.Read(ref reader) : HevcScalingLists.CreateDefault();
            if (ScalingLists is null)
            {
                return "The scaling lists of the HEVC data are not valid.";
            }
        }

        reader.Skip(1);
        SampleAdaptiveOffset = reader.ReadFlag();
        Pcm = reader.ReadFlag();
        if (Pcm && !ReadPcm(ref reader))
        {
            return "The PCM sizes of the HEVC data are not valid.";
        }

        if (!ReadReferences(ref reader))
        {
            return "The reference picture sets of the HEVC data are not valid.";
        }

        TemporalMotion = reader.ReadFlag();
        StrongSmoothing = reader.ReadFlag();
        if (reader.ReadFlag())
        {
            ReadUsability(ref reader, subLayers);
        }

        if (reader.ReadFlag())
        {
            ReadExtensions(ref reader);
        }

        return null;
    }

    private bool ReadPcm(ref HevcBitReader reader)
    {
        PcmLumaDepth = (int)reader.Read(4) + 1;
        PcmChromaDepth = (int)reader.Read(4) + 1;
        long least = reader.ReadUnsigned() + 3L;
        long most = least + reader.ReadUnsigned();
        PcmWithoutLoopFilter = reader.ReadFlag();
        if (most > Math.Min(Log2CodingTree, 5) || least < Log2MinCodingBlock || PcmLumaDepth > LumaDepth || PcmChromaDepth > ChromaDepth)
        {
            return false;
        }

        Log2MinPcm = (int)least;
        Log2MaxPcm = (int)most;
        return true;
    }

    private bool ReadReferences(ref HevcBitReader reader)
    {
        int count = reader.ReadUnsigned();
        if (count > MaxReferenceSets)
        {
            return false;
        }

        int[] sets = new int[count];
        for (int i = 0; i < count; i++)
        {
            sets[i] = ReadReferenceSet(ref reader, sets, i, inSlice: false);
            if (sets[i] < 0)
            {
                return false;
            }
        }

        ReferenceSets = sets;
        LongTermReferences = reader.ReadFlag();
        if (LongTermReferences)
        {
            LongTermReferenceCount = reader.ReadUnsigned();
            if (LongTermReferenceCount > 32)
            {
                return false;
            }

            reader.Skip(LongTermReferenceCount * (PictureOrderBits + 1L));
        }

        return true;
    }

    // vui_parameters( ) of clause E.2.1. Only the meaning of the numbers is kept.
    private void ReadUsability(ref HevcBitReader reader, int subLayers)
    {
        if (reader.ReadFlag() && reader.Read(8) == ExtendedAspectRatio)
        {
            reader.Skip(32);
        }

        if (reader.ReadFlag())
        {
            reader.Skip(1);
        }

        if (reader.ReadFlag())
        {
            reader.Skip(3);
            bool full = reader.ReadFlag();
            Color = reader.ReadFlag()
                ? new HevcColor((int)reader.Read(8), (int)reader.Read(8), (int)reader.Read(8), full)
                : HevcColor.Unspecified with { FullRange = full };
        }

        if (reader.ReadFlag())
        {
            ChromaLocation = reader.ReadUnsigned();
            _ = reader.ReadUnsigned();
        }

        reader.Skip(3);
        if (reader.ReadFlag())
        {
            for (int i = 0; i < 4; i++)
            {
                _ = reader.ReadUnsigned();
            }
        }

        if (reader.ReadFlag())
        {
            reader.Skip(64);
            if (reader.ReadFlag())
            {
                _ = reader.ReadUnsigned();
            }

            if (reader.ReadFlag())
            {
                SkipReferenceDecoder(ref reader, subLayers);
            }
        }

        if (reader.ReadFlag())
        {
            reader.Skip(3);
            for (int i = 0; i < 5; i++)
            {
                _ = reader.ReadUnsigned();
            }
        }
    }

    // hrd_parameters( ) of clause E.2.2.
    private static void SkipReferenceDecoder(ref HevcBitReader reader, int subLayers)
    {
        bool network = reader.ReadFlag();
        bool video = reader.ReadFlag();
        bool parts = false;
        if (network || video)
        {
            parts = reader.ReadFlag();
            reader.Skip(parts ? 19 : 0);
            reader.Skip(8);
            reader.Skip(parts ? 4 : 0);
            reader.Skip(15);
        }

        for (int i = 0; i <= subLayers && !reader.Overrun; i++)
        {
            bool isFixed = reader.ReadFlag() || reader.ReadFlag();
            bool lowDelay = false;
            if (isFixed)
            {
                _ = reader.ReadUnsigned();
            }
            else
            {
                lowDelay = reader.ReadFlag();
            }

            int buffers = lowDelay ? 1 : reader.ReadUnsigned() + 1;
            for (long k = (long)buffers * ((network ? 1 : 0) + (video ? 1 : 0)); k > 0 && !reader.Overrun; k--)
            {
                for (int field = parts ? 4 : 2; field > 0; field--)
                {
                    _ = reader.ReadUnsigned();
                }

                reader.Skip(1);
            }
        }
    }

    private void ReadExtensions(ref HevcBitReader reader)
    {
        bool range = reader.ReadFlag();
        bool layers = reader.ReadFlag();
        bool depth = reader.ReadFlag();
        bool screen = reader.ReadFlag();
        reader.Skip(4);
        if (range)
        {
            TransformSkipRotation = reader.ReadFlag();
            TransformSkipContext = reader.ReadFlag();
            ImplicitResidualDpcm = reader.ReadFlag();
            reader.Skip(1);
            bool extended = reader.ReadFlag();
            SmoothingDisabled = reader.ReadFlag();
            reader.Skip(1);
            PersistentRice = reader.ReadFlag();
            if (extended || reader.ReadFlag())
            {
                Unsupported ??= "HEVC data with extended precision or aligned bypass bins are not decoded.";
            }
        }

        if (layers)
        {
            reader.Skip(1);
        }

        if (!screen)
        {
            return;
        }

        if (depth || reader.Read(2) != 0)
        {
            Unsupported ??= "HEVC data with the tools for screen content are not decoded.";
            return;
        }

        reader.Skip(2);
        BoundaryFilterDisabled = reader.ReadFlag();
    }

    // profile_tier_level( 1, subLayers ) of clause 7.3.3. What the decoder can do is judged by the tools and not by the profile.
    private static void SkipProfileTierLevel(ref HevcBitReader reader, int subLayers)
    {
        reader.Skip(96);
        Span<bool> present = stackalloc bool[14];
        for (int i = 0; i < subLayers * 2; i++)
        {
            present[i] = reader.ReadFlag();
        }

        if (subLayers > 0)
        {
            reader.Skip(2 * (8 - subLayers));
        }

        for (int i = 0; i < subLayers; i++)
        {
            reader.Skip((present[i * 2] ? 88 : 0) + (present[(i * 2) + 1] ? 8 : 0));
        }
    }
}
