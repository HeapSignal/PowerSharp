// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>
/// Reads the fields of an RBSP (ITU-T H.265 clauses 7.2 and 9.2), the highest bit first. Behind the end it gives zeros and remembers that
/// it did (<see cref="Overrun"/>), so that a parser checks once instead of after each field.
/// </summary>
/// <param name="data">The payload without the bytes that prevent start codes.</param>
internal ref struct HevcBitReader(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private long _position;

    /// <summary>Gets the bits that were read.</summary>
    internal readonly long Position => _position;

    /// <summary>Gets a value that tells whether more was read than there is, or a number that no field can have.</summary>
    internal bool Overrun { get; private set; }

    /// <summary>Reads one bit.</summary>
    internal bool ReadFlag()
    {
        return Read(1) != 0;
    }

    /// <summary>Reads up to 32 bits.</summary>
    internal uint Read(int count)
    {
        uint value = 0;
        while (count > 0)
        {
            long at = _position >> 3;
            int used = (int)(_position & 7);
            int take = Math.Min(8 - used, count);
            int bits = 0;
            if (at < _data.Length)
            {
                bits = (_data[(int)at] >> (8 - used - take)) & ((1 << take) - 1);
            }
            else
            {
                Overrun = true;
            }

            value = (value << take) | (uint)bits;
            _position += take;
            count -= take;
        }

        return value;
    }

    /// <summary>Leaves bits out.</summary>
    internal void Skip(long count)
    {
        _position += count;
        Overrun |= _position > (long)_data.Length << 3;
    }

    /// <summary>Reads ue(v). A number of more than <see cref="int.MaxValue"/> counts as an overrun and gives 0.</summary>
    internal int ReadUnsigned()
    {
        int zeros = 0;
        while (Read(1) == 0)
        {
            if (++zeros > 30 || Overrun)
            {
                Overrun = true;
                return 0;
            }
        }

        return (int)((1u << zeros) - 1 + Read(zeros));
    }

    /// <summary>Reads se(v).</summary>
    internal int ReadSigned()
    {
        int code = ReadUnsigned();
        return (code & 1) != 0 ? (code >> 1) + 1 : -(code >> 1);
    }

    /// <summary>Goes to the next whole byte.</summary>
    internal void Align()
    {
        _position = (_position + 7) & ~7L;
    }
}
