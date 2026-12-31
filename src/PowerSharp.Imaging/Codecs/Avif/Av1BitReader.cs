// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>Reads the headers of an AV1 bitstream, most significant bit first (AV1 specification, section 4.10). Bits behind the end are 0 and set <see cref="Overrun"/>.</summary>
/// <param name="data">The bytes.</param>
internal ref struct Av1BitReader(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private long _position;

    /// <summary>Gets a value indicating whether more bits were read than there are.</summary>
    internal readonly bool Overrun => _position > (long)_data.Length * 8;

    /// <summary>Gets the position in bytes, rounded up.</summary>
    internal readonly int BytePosition => (int)Math.Min((_position + 7) >> 3, _data.Length);

    /// <summary>f(1).</summary>
    internal bool ReadFlag()
    {
        return ReadBits(1) != 0;
    }

    /// <summary>f(n) for up to 32 bits.</summary>
    internal uint ReadBits(int count)
    {
        uint value = 0;
        for (int i = 0; i < count; i++)
        {
            long at = _position >> 3;
            uint bit = at < _data.Length ? (uint)(_data[(int)at] >> (7 - (int)(_position & 7))) & 1 : 0;
            value = (value << 1) | bit;
            _position++;
        }

        return value;
    }

    /// <summary>su(1 + n): a two's complement number of n + 1 bits.</summary>
    internal int ReadSigned(int bits)
    {
        int value = (int)ReadBits(bits + 1);
        return (value & (1 << bits)) != 0 ? value - (2 << bits) : value;
    }

    /// <summary>ns(n): a number below <paramref name="limit"/>.</summary>
    internal int ReadNonSymmetric(int limit)
    {
        int width = BitOperations.Log2((uint)limit) + 1;
        int shorter = (1 << width) - limit;
        int value = (int)ReadBits(width - 1);
        return value < shorter ? value : (value << 1) - shorter + (int)ReadBits(1);
    }

    /// <summary>uvlc(): skips a number of variable length.</summary>
    internal void SkipVariableLength()
    {
        int zeros = 0;
        while (!Overrun && !ReadFlag())
        {
            zeros++;
        }

        if (zeros < 32)
        {
            _ = ReadBits(zeros);
        }
    }

    /// <summary>leb128(): a length of up to 8 bytes; -1 when it does not fit 31 bits.</summary>
    internal int ReadLeb128()
    {
        ulong value = 0;
        for (int i = 0; i < 8; i++)
        {
            uint part = ReadBits(8);
            value |= (ulong)(part & 0x7F) << (i * 7);
            if ((part & 0x80) == 0)
            {
                return value <= int.MaxValue ? (int)value : -1;
            }
        }

        return -1;
    }
}
