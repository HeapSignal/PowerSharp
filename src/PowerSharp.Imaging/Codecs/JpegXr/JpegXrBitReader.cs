// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <summary>
/// Reads bits, the highest of a byte first (ITU-T T.832 clause 5). Behind the end of the data it gives zeros and
/// <see cref="IsOverrun"/> becomes true, so that the callers check once for each macroblock.
/// </summary>
internal sealed class JpegXrBitReader
{
    private const int MaxPeek = 24;

    private readonly byte[] _data;
    private readonly int _end;
    private long _position;

    internal JpegXrBitReader(byte[] data, int start, int end)
    {
        _data = data;
        _end = end;
        _position = (long)start * 8;
    }

    internal bool IsOverrun => _position > (long)_end * 8;

    /// <summary>Gets the offset of the byte that holds the next bit.</summary>
    internal int ByteOffset => (int)((_position + 7) / 8);

    /// <summary>The next bits without consuming them.</summary>
    /// <param name="count">The number of bits, 1 to 24.</param>
    /// <returns>The bits as a number.</returns>
    internal uint Peek(int count)
    {
        long at = _position >> 3;
        uint word = 0;
        if (at + 4 <= _end)
        {
            word = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan((int)at));
        }
        else
        {
            for (int i = 0; i < 4; i++)
            {
                word = (word << 8) | (at + i < _end ? _data[at + i] : 0u);
            }
        }

        return (word << (int)(_position & 7)) >> (32 - count);
    }

    internal void Skip(int count)
    {
        _position += count;
    }

    /// <summary>Reads an unsigned number.</summary>
    /// <param name="count">The number of bits, 0 to 32.</param>
    /// <returns>The number.</returns>
    internal uint Read(int count)
    {
        if (count == 0)
        {
            return 0;
        }

        uint high = 0;
        if (count > MaxPeek)
        {
            high = Peek(16) << (count - 16);
            _position += 16;
            count -= 16;
        }

        uint value = Peek(count);
        _position += count;
        return high | value;
    }

    internal bool ReadFlag()
    {
        return Read(1) != 0;
    }

    /// <summary>VLW_ESC( ) of table 19; an escape gives 0.</summary>
    internal long ReadVariableLength()
    {
        uint first = Read(8);
        switch (first)
        {
            case < 0xFB:
                return (first << 8) | Read(8);
            case 0xFB:
                return Read(32);
            case 0xFC:
                ulong value = ((ulong)Read(32) << 32) | Read(32);
                return value > long.MaxValue ? long.MaxValue : (long)value;
            default:
                return 0;
        }
    }

    /// <summary>Makes a reader at the same place.</summary>
    internal JpegXrBitReader Fork()
    {
        return new JpegXrBitReader(_data, 0, _end) { _position = _position };
    }

    internal void Align()
    {
        _position = (_position + 7) & ~7L;
    }
}
