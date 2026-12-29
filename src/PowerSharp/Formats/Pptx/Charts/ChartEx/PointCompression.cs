// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts.ChartEx;

/// <summary>The point compression algorithm of Bing Maps, which [MS-ODRAWXML] names for <c>cx:geoPolygon@pcaRings</c>.</summary>
internal static class PointCompression
{
    private const string Digits = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-";

    /// <summary>Writes the places of a ring.</summary>
    /// <param name="text">Gets the characters.</param>
    /// <param name="points">The places.</param>
    public static void Append(StringBuilder text, IReadOnlyList<GeoPoint> points)
    {
        // Hundred-thousandths of a degree; each place is written as its distance from the one before, and both numbers of it as one, counted along the diagonals of a table.
        (long latitude, long longitude) = (0, 0);
        foreach (GeoPoint point in points)
        {
            (long y, long x) = ((long)Math.Round(point.Latitude * 100_000), (long)Math.Round(point.Longitude * 100_000));
            (long down, long across) = (Fold(y - latitude), Fold(x - longitude));
            (latitude, longitude) = (y, x);
            long number = ((down + across) * (down + across + 1) / 2) + down;
            do
            {
                int digit = (int)(number & 31);
                number >>= 5;
                _ = text.Append(Digits[number > 0 ? digit + 32 : digit]);
            }
            while (number > 0);
        }
    }

    private static long Fold(long value)
    {
        return value < 0 ? (-2 * value) - 1 : 2 * value;
    }
}
