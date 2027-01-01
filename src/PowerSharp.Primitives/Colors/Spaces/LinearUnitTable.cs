// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Primitives.Colors.Spaces;

/// <summary>
/// Rounds an encoded component to a whole number of 1/100,000 of linear light (spec 04 section 6.10), which happens six times for a color with transforms.
/// The result has the bits of <see cref="Define"/>; the tables only save most of its power functions.
/// </summary>
internal static class LinearUnitTable
{
    private const double Units = 100_000.0;

    // The decoding function is linear up to here (spec 04 section 6.9).
    private const double LinearEnd = 0.04045;

    private const int Steps = 256;

    private static readonly double[] s_ofByte = CreateOfByte();

    // The decoding function above its linear part, in units, at i / 256, with one more value behind the end.
    private static readonly double[] s_decoded = CreateDecoded();

    /// <summary>Rounds a component.</summary>
    /// <param name="encoded">The encoded component.</param>
    /// <returns>The encoded component of the nearest whole number of units.</returns>
    internal static double Convert(double encoded)
    {
        if (!(encoded > LinearEnd && encoded < 1.0))
        {
            return Define(encoded);
        }

        // The parabola through three values is off by less than 0.002 units: a third derivative below 5e5 times (1/256)^3 / 16. So it tells the whole number
        // unless it is close to the middle of two.
        double position = encoded * Steps;
        int i = (int)(position + 0.5);
        double d = position - i;
        ReadOnlySpan<double> values = s_decoded.AsSpan(i - 1, 3);
        double units = values[1] + (0.5 * d * ((values[2] - values[0]) + (d * ((values[2] - values[1]) - (values[1] - values[0])))));
        int nearest = (int)(units + 0.5);
        return Math.Abs(units - nearest) < 0.49 ? SrgbTransfer.Encode(nearest / Units) : Define(encoded);
    }

    /// <summary>Rounds a component that most likely is a byte divided by 255.</summary>
    /// <param name="encoded">The encoded component.</param>
    /// <returns>The same as <see cref="Convert"/>.</returns>
    internal static double ConvertByte(double encoded)
    {
        if (encoded >= 0.0 && encoded <= 1.0)
        {
            byte nearest = (byte)((encoded * 255.0) + 0.5);
            if (Quantization.ToUnit(nearest) == encoded)
            {
                return s_ofByte[nearest];
            }
        }

        return Convert(encoded);
    }

    /// <summary>The definition of the rounding.</summary>
    /// <param name="encoded">The encoded component.</param>
    /// <returns>The encoded component of the nearest whole number of units.</returns>
    internal static double Define(double encoded)
    {
        return SrgbTransfer.Encode(Math.Round(SrgbTransfer.Decode(encoded) * Units, MidpointRounding.AwayFromZero) / Units);
    }

    private static double[] CreateOfByte()
    {
        double[] values = new double[256];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = Define(Quantization.ToUnit((byte)i));
        }

        return values;
    }

    private static double[] CreateDecoded()
    {
        double[] values = new double[Steps + 2];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = DeterministicMath.Pow((((double)i / Steps) + 0.055) / 1.055, 2.4) * Units;
        }

        return values;
    }
}
