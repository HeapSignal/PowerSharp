// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Formats.Isf;

/// <summary>
/// Reads the numbers of the Ink Serialized Format from the front of a range of bytes ("Sizes of Tags and Numbers", "Multi-byte Encoding of Signed Numbers", "PACKET_BIT_PACK"). No
/// method throws or reads outside the range: what does not fit gives <see langword="false"/>.
/// </summary>
internal ref struct IsfBuffer(ReadOnlySpan<byte> data)
{
    private const int LongBits = 64;

    private ReadOnlySpan<byte> _rest = data;

    /// <summary>Gets a value indicating whether nothing is left.</summary>
    internal readonly bool IsEmpty => _rest.IsEmpty;

    /// <summary>Gets the number of bytes that are left.</summary>
    internal readonly int Length => _rest.Length;

    /// <summary>Reads a byte.</summary>
    internal bool TryReadByte(out byte value)
    {
        if (_rest.IsEmpty)
        {
            value = 0;
            return false;
        }

        value = _rest[0];
        _rest = _rest[1..];
        return true;
    }

    /// <summary>Reads a multi-byte encoded number: seven bits a byte, the lowest first, with the highest bit set in each byte but the last.</summary>
    internal bool TryReadNumber(out ulong value)
    {
        value = 0;
        for (int i = 0, shift = 0; i < _rest.Length && shift < LongBits; i++, shift += 7)
        {
            ulong part = _rest[i] & 0x7FuL;
            if (part << shift >> shift != part)
            {
                break;
            }

            value |= part << shift;
            if ((_rest[i] & 0x80) == 0)
            {
                _rest = _rest[(i + 1)..];
                return true;
            }
        }

        value = 0;
        return false;
    }

    /// <summary>Reads a multi-byte encoded number of at most 32 bits.</summary>
    internal bool TryReadUInt32(out uint value)
    {
        bool isRead = TryReadNumber(out ulong number) && number <= uint.MaxValue;
        value = isRead ? (uint)number : 0;
        return isRead;
    }

    /// <summary>Reads a multi-byte encoded signed number: the absolute value one bit to the left, with the sign in the lowest bit.</summary>
    internal bool TryReadSigned(out long value)
    {
        if (!TryReadNumber(out ulong number))
        {
            value = 0;
            return false;
        }

        long magnitude = (long)(number >> 1);
        value = (number & 1) == 0 ? magnitude : -magnitude;
        return true;
    }

    /// <summary>Reads an IEEE 754 number of four bytes, the lowest first, that is finite.</summary>
    internal bool TryReadSingle(out double value)
    {
        value = 0;
        if (_rest.Length < sizeof(float))
        {
            return false;
        }

        value = BinaryPrimitives.ReadSingleLittleEndian(_rest);
        _rest = _rest[sizeof(float)..];
        return double.IsFinite(value);
    }

    /// <summary>Takes a number of bytes.</summary>
    internal bool TryTake(ulong count, out IsfBuffer part)
    {
        if (count > (ulong)_rest.Length)
        {
            part = default;
            return false;
        }

        part = new IsfBuffer(_rest[..(int)count]);
        _rest = _rest[(int)count..];
        return true;
    }

    /// <summary>Reads a size and takes that many bytes.</summary>
    internal bool TryTakeSized(out IsfBuffer part)
    {
        part = default;
        return TryReadNumber(out ulong size) && TryTake(size, out part);
    }

    /// <summary>Reads a size and takes that many bytes and the one in front of them that names the compression, which the size does not count.</summary>
    internal bool TryTakeCompressed(out IsfBuffer part)
    {
        part = default;
        return TryReadNumber(out ulong size) && size < int.MaxValue && TryTake(size + 1, out part);
    }

    /// <summary>Takes the next bytes if they are zeros.</summary>
    internal bool TryTakeZeros(int count)
    {
        if (_rest.Length < count || _rest[..count].ContainsAnyExcept((byte)0))
        {
            return false;
        }

        _rest = _rest[count..];
        return true;
    }

    /// <summary>Unpacks signed numbers of the same number of bits, the highest bit first; what is left of the last byte is skipped.</summary>
    /// <param name="bits">The bits of a number, 1 to 32.</param>
    /// <param name="values">Gets the numbers.</param>
    /// <returns>Whether there were enough bytes.</returns>
    internal bool TryUnpack(int bits, Span<long> values)
    {
        long size = (((long)values.Length * bits) + 7) / 8;
        if (size > _rest.Length)
        {
            return false;
        }

        ulong pending = 0;
        int count = 0;
        int position = 0;
        for (int i = 0; i < values.Length; i++)
        {
            while (count < bits)
            {
                pending = (pending << 8) | _rest[position++];
                count += 8;
            }

            count -= bits;
            int unused = LongBits - bits;
            values[i] = (long)(pending >> count << unused) >> unused;
        }

        _rest = _rest[(int)size..];
        return true;
    }

    /// <summary>Unpacks numbers with a table of <see cref="IsfHuffmanTables"/>, the highest bit first; what is left of the last byte is skipped.</summary>
    /// <param name="groups">The bits of each known group of the table.</param>
    /// <param name="values">Gets the numbers.</param>
    /// <returns><see cref="IsfStatus.HuffmanTables"/> for a group that is not known, <see cref="IsfStatus.Damaged"/> when the bytes end too early.</returns>
    internal IsfStatus Decode(ReadOnlySpan<byte> groups, Span<long> values)
    {
        long position = 0;
        for (int i = 0; i < values.Length; i++)
        {
            int group = 0;
            long lowest = 0;
            while (true)
            {
                if (!TryGetBit(position++, out int bit))
                {
                    return IsfStatus.Damaged;
                }

                if (group >= groups.Length)
                {
                    return IsfStatus.HuffmanTables;
                }

                if (bit == 0)
                {
                    break;
                }

                // Group 0 has one number, another group two for each size: one of each sign.
                lowest += group == 0 ? 1 : 1L << (groups[group] - 1);
                group++;
            }

            long word = 0;
            for (int j = 0; j < groups[group]; j++)
            {
                if (!TryGetBit(position++, out int bit))
                {
                    return IsfStatus.Damaged;
                }

                word = (word << 1) | (long)bit;
            }

            long size = lowest + (word >> 1);
            values[i] = (word & 1) == 0 ? size : -size;
        }

        _rest = _rest[(int)((position + 7) / 8)..];
        return IsfStatus.Ok;
    }

    private readonly bool TryGetBit(long position, out int bit)
    {
        bool isInside = position < _rest.Length * 8L;
        bit = isInside ? (_rest[(int)(position / 8)] >> (int)(7 - (position % 8))) & 1 : 0;
        return isInside;
    }
}
