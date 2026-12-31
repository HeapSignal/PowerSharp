// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <summary>Writes the bits of a JPEG XR codestream, the most significant one first.</summary>
internal sealed class JpegXrBitWriter
{
    private readonly ArrayBufferWriter<byte> _bytes = new(1 << 16);
    private ulong _pending;
    private int _count;

    /// <summary>Gets the whole bytes that were written.</summary>
    internal ReadOnlySpan<byte> Bytes => _bytes.WrittenSpan;

    /// <summary>Writes the low bits of a value.</summary>
    /// <param name="value">The value; bits above <paramref name="count"/> are zero.</param>
    /// <param name="count">The number of bits, 0 to 32.</param>
    internal void Write(uint value, int count)
    {
        _pending = (_pending << count) | value;
        _count += count;
        if (_count >= 32)
        {
            _count -= 32;
            BinaryPrimitives.WriteUInt32BigEndian(_bytes.GetSpan(4), (uint)(_pending >> _count));
            _bytes.Advance(4);
        }
    }

    internal void Write(bool value)
    {
        Write(value ? 1u : 0u, 1);
    }

    /// <summary>Fills the last byte with zeros and writes all pending bits.</summary>
    internal void Align()
    {
        Write(0, -_count & 7);
        while (_count > 0)
        {
            _count -= 8;
            _bytes.GetSpan(1)[0] = (byte)(_pending >> _count);
            _bytes.Advance(1);
        }
    }
}
