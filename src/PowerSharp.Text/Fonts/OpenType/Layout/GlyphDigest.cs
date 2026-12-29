// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Text.Fonts.OpenType.Layout;

/// <summary>
/// A summary of a set of glyphs in 192 bits that says of most glyphs that they are not in the set, without a search. A lookup of a font covers a few glyphs, so shaping
/// passes over nearly every lookup of a line of text after a look at the digest.
/// </summary>
/// <remarks>The digest is made of three sets of 64 bits, each about another part of the glyph ID: bits 0 to 5, 4 to 9 and 9 to 14. A glyph whose bit is missing in one of them is not in the set.</remarks>
internal readonly record struct GlyphDigest(ulong Low, ulong Middle, ulong High)
{
    private const int MiddleShift = 4;
    private const int HighShift = 9;

    /// <summary>Gets the digest that says nothing: any glyph may be in the set.</summary>
    public static GlyphDigest Everything => new(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue);

    /// <summary>Gives the digest of the set with the glyphs of a range as well.</summary>
    /// <param name="start">The first glyph.</param>
    /// <param name="end">The last glyph, not less than the first.</param>
    /// <returns>The digest.</returns>
    public GlyphDigest With(ushort start, ushort end)
    {
        return new GlyphDigest(Low | Bits(start, end), Middle | Bits(start >> MiddleShift, end >> MiddleShift), High | Bits(start >> HighShift, end >> HighShift));
    }

    /// <summary>Gives the digest of the union of two sets.</summary>
    /// <param name="other">The digest of the other set.</param>
    /// <returns>The digest.</returns>
    public GlyphDigest Union(GlyphDigest other)
    {
        return new GlyphDigest(Low | other.Low, Middle | other.Middle, High | other.High);
    }

    /// <summary>Tells whether a glyph can be in the set.</summary>
    /// <param name="glyph">The glyph.</param>
    /// <returns><see langword="false"/> when the glyph is not in the set.</returns>
    public bool MayContain(ushort glyph)
    {
        // A shift of a 64-bit number takes the lowest six bits of the count.
        return (((Low >> glyph) & (Middle >> (glyph >> MiddleShift)) & (High >> (glyph >> HighShift))) & 1) != 0;
    }

    private static ulong Bits(int start, int end)
    {
        if (end - start >= 63)
        {
            return ulong.MaxValue;
        }

        // The bits from the first to the last, around the end of the 64 bits when the last lies in the next 64.
        ulong count = ulong.MaxValue >> (63 - (end - start));
        int first = start & 63;
        return (count << first) | (first == 0 ? 0 : count >> (64 - first));
    }
}
