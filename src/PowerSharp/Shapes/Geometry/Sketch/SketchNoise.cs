// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes.Geometry;

/// <summary>The random numbers of sketched lines (FR-SCN-107, spec 24 section 6.5.6), the same for a seed on every platform.</summary>
/// <remarks>The numbers come from the xorshift32 generator of G. Marsaglia, "Xorshift RNGs", Journal of Statistical Software 8 (2003).</remarks>
internal sealed class SketchNoise
{
    private const int WarmUp = 8;

    private uint _state;

    /// <summary>Starts the sequence of a seed.</summary>
    /// <param name="seed">The seed: that of the file, or the ID of the shape.</param>
    internal SketchNoise(uint seed)
    {
        // The generator has no state 0, and small seeds give small first values.
        _state = seed == 0 ? 0x9E3779B9 : seed;
        for (int i = 0; i < WarmUp; i++)
        {
            _ = Next();
        }
    }

    /// <summary>Gets a number between two others.</summary>
    internal float Next(float from, float to)
    {
        return (float)(from + ((to - from) * (Next() / (double)uint.MaxValue)));
    }

    /// <summary>Gets the next number of the generator.</summary>
    internal uint Next()
    {
        uint x = _state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _state = x;
        return x;
    }
}
