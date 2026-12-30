// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes.Geometry;

/// <summary>The random numbers of sketched lines (FR-SCN-107, spec 24 section 6.5.6), which are those of PowerPoint for the same seed.</summary>
/// <remarks>
/// The generator is MT19937 of M. Matsumoto and T. Nishimura, "Mersenne Twister: A 623-dimensionally equidistributed uniform pseudo-random number generator", ACM TOMACS 8 (1998), with the
/// initialization of 2002.
/// </remarks>
internal sealed class SketchNoise
{
    private const int Size = 624;
    private const int Middle = 397;

    private readonly uint[] _state = new uint[Size];
    private int _index = Size;

    /// <summary>Starts the sequence of a seed.</summary>
    /// <param name="seed">The seed: that of the file, or the ID of the shape.</param>
    internal SketchNoise(uint seed)
    {
        _state[0] = seed;
        for (uint i = 1; i < Size; i++)
        {
            uint last = _state[i - 1];
            _state[i] = unchecked((1812433253u * (last ^ (last >> 30))) + i);
        }
    }

    /// <summary>Gets the remainder of the next number, which is at least 0 and less than a limit.</summary>
    /// <param name="limit">The limit, which need not be whole; 0 gives 0.</param>
    internal double Next(double limit)
    {
        uint number = Next();
        return limit > 0 ? number % limit : 0;
    }

    /// <summary>Gets the next number of the generator.</summary>
    internal uint Next()
    {
        if (_index == Size)
        {
            Refill();
        }

        uint x = _state[_index++];
        x ^= x >> 11;
        x ^= (x << 7) & 0x9D2C5680;
        x ^= (x << 15) & 0xEFC60000;
        return x ^ (x >> 18);
    }

    private void Refill()
    {
        for (int i = 0; i < Size; i++)
        {
            uint y = (_state[i] & 0x80000000) | (_state[(i + 1) % Size] & 0x7FFFFFFF);
            _state[i] = _state[(i + Middle) % Size] ^ (y >> 1) ^ ((y & 1) != 0 ? 0x9908B0DF : 0);
        }

        _index = 0;
    }
}
