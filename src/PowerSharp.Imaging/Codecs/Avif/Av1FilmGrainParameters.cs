// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>The film grain of a frame (AV1 specification, section 5.9.30).</summary>
internal sealed class Av1FilmGrainParameters
{
    internal int Seed { get; private set; }

    /// <summary>Gets the points of the scaling functions of Y, Cb and Cr: value and scaling in turns.</summary>
    internal byte[][] Points { get; } = [[], [], []];

    internal bool ChromaScalingFromLuma { get; private set; }

    internal int ScalingShift { get; private set; }

    internal int ArCoefficientLag { get; private set; }

    /// <summary>Gets the auto-regressive coefficients of Y, Cb and Cr.</summary>
    internal sbyte[][] ArCoefficients { get; } = [new sbyte[24], new sbyte[25], new sbyte[25]];

    internal int ArCoefficientShift { get; private set; }

    internal int GrainScaleShift { get; private set; }

    internal int CbMultiplier { get; private set; }

    internal int CbLumaMultiplier { get; private set; }

    internal int CbOffset { get; private set; }

    internal int CrMultiplier { get; private set; }

    internal int CrLumaMultiplier { get; private set; }

    internal int CrOffset { get; private set; }

    internal bool Overlap { get; private set; }

    internal bool ClipToRestrictedRange { get; private set; }

    /// <summary>Reads film_grain_params() behind apply_grain of a frame that is not an inter frame.</summary>
    internal static Av1FilmGrainParameters? Read(ref Av1BitReader reader, Av1SequenceHeader sequence, out string? error)
    {
        var grain = new Av1FilmGrainParameters { Seed = (int)reader.ReadBits(16) };
        grain.Points[0] = ReadPoints(ref reader, 14, out error);
        if (!sequence.Monochrome)
        {
            grain.ChromaScalingFromLuma = reader.ReadFlag();
            bool withoutChroma = grain.ChromaScalingFromLuma || (sequence.SubsamplingX == 1 && sequence.SubsamplingY == 1 && grain.Points[0].Length == 0);
            for (int plane = 1; plane < 3 && !withoutChroma && error is null; plane++)
            {
                grain.Points[plane] = ReadPoints(ref reader, 10, out error);
            }
        }

        if (error is not null)
        {
            return null;
        }

        grain.ScalingShift = (int)reader.ReadBits(2) + 8;
        grain.ArCoefficientLag = (int)reader.ReadBits(2);
        int lumaCount = 2 * grain.ArCoefficientLag * (grain.ArCoefficientLag + 1);
        bool hasLuma = grain.Points[0].Length > 0;
        for (int plane = 0; plane < 3; plane++)
        {
            bool present = plane == 0 ? hasLuma : grain.ChromaScalingFromLuma || grain.Points[plane].Length > 0;
            int count = !present ? 0 : plane > 0 && hasLuma ? lumaCount + 1 : lumaCount;
            for (int i = 0; i < count; i++)
            {
                grain.ArCoefficients[plane][i] = (sbyte)((int)reader.ReadBits(8) - 128);
            }
        }

        grain.ArCoefficientShift = (int)reader.ReadBits(2) + 6;
        grain.GrainScaleShift = (int)reader.ReadBits(2);
        if (grain.Points[1].Length > 0)
        {
            grain.CbMultiplier = (int)reader.ReadBits(8);
            grain.CbLumaMultiplier = (int)reader.ReadBits(8);
            grain.CbOffset = (int)reader.ReadBits(9);
        }

        if (grain.Points[2].Length > 0)
        {
            grain.CrMultiplier = (int)reader.ReadBits(8);
            grain.CrLumaMultiplier = (int)reader.ReadBits(8);
            grain.CrOffset = (int)reader.ReadBits(9);
        }

        grain.Overlap = reader.ReadFlag();
        grain.ClipToRestrictedRange = reader.ReadFlag();
        return grain;
    }

    private static byte[] ReadPoints(ref Av1BitReader reader, int most, out string? error)
    {
        int count = (int)reader.ReadBits(4);
        error = null;
        if (count > most)
        {
            error = "The film grain has too many points.";
            return [];
        }

        byte[] points = new byte[count * 2];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = (byte)reader.ReadBits(8);
            if (i >= 2 && (i & 1) == 0 && points[i] <= points[i - 2])
            {
                error = "The points of the film grain do not rise.";
            }
        }

        return points;
    }
}
