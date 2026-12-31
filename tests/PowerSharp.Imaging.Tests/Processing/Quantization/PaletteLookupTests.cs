// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Imaging.Processing.Quantization;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing.Quantization;

/// <summary>The search of the nearest entry against its definition (spec 14 section 6.11.3): every entry compared with the colour.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PaletteLookupTests
{
    [TestMethod]
    [DataRow(1, 256, true)]
    [DataRow(2, 256, false)]
    [DataRow(3, 17, true)]
    [DataRow(4, 2, false)]
    [DataRow(5, 1, true)]
    [DataRow(6, 0, true)]
    public void Find_IsTheEntryOfAFullSearch(int seed, int count, bool alphaBreaksTies)
    {
        var random = new Random(seed);
        byte[] palette = new byte[count * 4];
        random.NextBytes(palette);

        // Few values, so that entries are equal and equally far, and a third of them transparent.
        for (int i = 0; i < palette.Length; i++)
        {
            palette[i] = (i % 4 == 3) switch
            {
                true when random.Next(3) == 0 => 0,
                true => (byte)(palette[i] | 1),
                false => (byte)(i % 8 < 4 ? palette[i] : palette[i] & 0xC0),
            };
        }

        var lookup = new PaletteLookup(palette, alphaBreaksTies);
        for (int i = 0; i < 20_000; i++)
        {
            uint colour = (uint)random.NextInt64(1L << 32) & (i % 2 == 0 ? 0xFFFFFFFF : 0xC0C0C0C0);
            Assert.AreEqual(FullSearch(palette, colour, alphaBreaksTies), lookup.Find(colour), colour.ToString("X8", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    private static int FullSearch(byte[] palette, uint colour, bool alphaBreaksTies)
    {
        (int R, int G, int B, int A) wanted = ((int)(colour >> 24), (int)((colour >> 16) & 255), (int)((colour >> 8) & 255), (int)(colour & 255));
        int best = 0;
        (bool OtherKind, int Distance, int Alpha) least = (true, int.MaxValue, int.MaxValue);
        for (int i = 0; i < palette.Length / 4; i++)
        {
            ReadOnlySpan<byte> entry = palette.AsSpan(i * 4, 4);
            (int r, int g, int b) = (wanted.R - entry[0], wanted.G - entry[1], wanted.B - entry[2]);
            int alpha = alphaBreaksTies ? wanted.A - entry[3] : 0;
            (bool, int, int) distance = ((entry[3] == 0) != (wanted.A == 0), (r * r) + (g * g) + (b * b), alpha * alpha);
            if (distance.CompareTo(least) < 0)
            {
                (best, least) = (i, distance);
            }
        }

        return best;
    }
}
