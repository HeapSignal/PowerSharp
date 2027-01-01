// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// Reads the bits of the entropy-coded data of one scan (ITU-T T.81 F.2.2.4, F.2.2.5, B.1.1.5): most significant bit first, with the
/// stuffed zero byte after each 0xFF data byte removed and fill bytes skipped. It stops at the first marker (a restart marker inside the
/// scan, or the marker after it) and at the end of the data, and from there on delivers zero bits, as decoders do; consuming such a bit
/// sets <see cref="Overrun"/>, which tells the decoder that the data ran out in the middle of what it was decoding.
/// </summary>
/// <remarks>
/// The reader holds up to 64 bits ahead of the decoder. <see cref="RestartHandler"/> moves it across restart markers: it aligns it to
/// the next byte, asks whether data is left before the next marker, finds the next marker and starts it again after one.
/// </remarks>
internal ref struct JpegBitReader
{
    private const int BufferBits = 64;
    private const int ByteBits = 8;
    private const int RefillThreshold = BufferBits - ByteBits;

    // A byte is 0xFF when its high bit is set and adding one to its other bits carries into it.
    private const ulong HighBits = 0x8080808080808080;
    private const ulong LowBits = 0x7F7F7F7F7F7F7F7F;
    private const ulong LowestBits = 0x0101010101010101;

    private readonly ReadOnlySpan<byte> _data;
    private int _position;
    private ulong _buffer;
    private int _count;
    private int _padding;
    private bool _stopped;
    private int _stopOffset;
    private bool _overrun;

    /// <summary>Starts reading the entropy-coded data at an offset.</summary>
    /// <param name="data">The entropy-coded data of the scan, with the restart markers inside it.</param>
    /// <param name="start">The offset of the first byte to read.</param>
    internal JpegBitReader(ReadOnlySpan<byte> data, int start)
    {
        _data = data;
        _position = 0;
        _buffer = 0;
        _count = 0;
        _padding = 0;
        _stopped = false;
        _stopOffset = 0;
        _overrun = false;
        Restart(start);
    }

    /// <summary>
    /// Gets a value that tells whether the decoder consumed a bit beyond the data: a bit after the marker or the end at which the reader
    /// stopped. It stays set until <see cref="Restart"/>.
    /// </summary>
    internal readonly bool Overrun => _overrun;

    /// <summary>Gets the length of the entropy-coded data.</summary>
    internal readonly int Length => _data.Length;

    /// <summary>Gets the offset of the first byte that the reader has not loaded, or of the marker or end at which it stopped; for diagnostics.</summary>
    internal readonly int Position => _stopped ? _stopOffset : _position;

    /// <summary>Starts again at an offset, forgetting the bits held and the overrun.</summary>
    /// <param name="start">The offset of the next byte to read, 0 to <see cref="Length"/>.</param>
    internal void Restart(int start)
    {
        _position = Math.Clamp(start, 0, _data.Length);
        _buffer = 0;
        _count = 0;
        _padding = 0;
        _stopped = false;
        _stopOffset = 0;
        _overrun = false;
    }

    /// <summary>Gets the next 16 bits without consuming them, the first in bit 15; bits beyond the data are zeros.</summary>
    /// <returns>The bits.</returns>
    internal uint Peek16()
    {
        if (_count < 16)
        {
            Fill();
        }

        return (uint)(_buffer >> (BufferBits - 16));
    }

    /// <summary>Consumes bits that <see cref="Peek16"/> showed.</summary>
    /// <param name="bits">The number of bits, 0 to 16.</param>
    internal void Skip(int bits)
    {
        if (_count < bits)
        {
            Fill();
        }

        if (bits > _count - _padding)
        {
            _overrun = true;
        }

        _buffer <<= bits;
        _count -= bits;
        _padding = Math.Min(_padding, _count);
    }

    /// <summary>Reads an unsigned value of <paramref name="bits"/> bits (T.81 F.2.2.4 RECEIVE).</summary>
    /// <param name="bits">The number of bits, 0 to 16.</param>
    /// <returns>The value; 0 for 0 bits.</returns>
    internal int Receive(int bits)
    {
        if (bits == 0)
        {
            return 0;
        }

        if (_count < bits)
        {
            Fill();
        }

        int value = (int)(_buffer >> (BufferBits - bits));
        Skip(bits);
        return value;
    }

    /// <summary>Decodes one Huffman-coded symbol (T.81 F.2.2.3 DECODE).</summary>
    /// <param name="table">The table.</param>
    /// <param name="symbol">The symbol.</param>
    /// <returns><see langword="false"/> when the next bits are no code of the table.</returns>
    internal bool TryDecode(HuffmanTable table, out int symbol)
    {
        if (!table.TryDecode(Peek16(), out symbol, out int length))
        {
            return false;
        }

        Skip(length);
        return true;
    }

    /// <summary>
    /// Decodes a Huffman code and the value bits after it with one lookup (<see cref="HuffmanTable.ValueLookup"/>), when the table holds them
    /// and the bits are not beyond the data. The reader then is as after <see cref="TryDecode"/> and <see cref="Receive"/>.
    /// </summary>
    /// <param name="table">The table of a DC code.</param>
    /// <param name="value">The value, extended to its sign.</param>
    /// <returns><see langword="false"/> when nothing was consumed: the caller decodes the code step by step.</returns>
    internal bool TryDecodeValue(HuffmanTable table, out int value)
    {
        _ = Peek16();
        int entry = table.ValueLookup[(int)(_buffer >> (BufferBits - HuffmanTable.CoefficientBits))];
        value = entry >> 4;
        if (entry == 0 || _padding != 0)
        {
            return false;
        }

        int bits = entry & 15;
        _buffer <<= bits;
        _count -= bits;
        return true;
    }

    /// <summary>
    /// Decodes an AC code with a value and the value, when the code is in <see cref="HuffmanTable.FastLookup"/>, the reader holds all the bits and they
    /// are not beyond the data. The reader then is as after <see cref="TryDecode"/> and <see cref="Receive"/>.
    /// </summary>
    /// <param name="table">The table of the code.</param>
    /// <param name="run">The run of zeros before the coefficient.</param>
    /// <param name="value">The value, extended to its sign.</param>
    /// <returns><see langword="false"/> when nothing was consumed: the caller decodes the code step by step.</returns>
    internal bool TryDecodeCoefficient(HuffmanTable table, out int run, out int value)
    {
        _ = Peek16();
        int entry = table.FastLookup[(int)(_buffer >> (BufferBits - HuffmanTable.LookupBits))];
        int length = entry >> 8;
        int size = entry & 15;
        int bits = length + size;
        run = (entry >> 4) & 15;
        value = 0;
        if (size == 0 || bits > _count || _padding != 0)
        {
            return false;
        }

        value = JpegScanDecoder.Extend((int)((_buffer << length) >> (BufferBits - size)), size);
        _buffer <<= bits;
        _count -= bits;
        return true;
    }

    /// <summary>
    /// Decodes AC coefficients of a block (T.81 F.2.2.2) as long as <see cref="HuffmanTable.CoefficientLookup"/> holds the code with its value,
    /// the data goes on and the coefficient lies in the block, and writes them dequantized in natural order.
    /// </summary>
    /// <remarks>
    /// The bits are loaded at the same places as <see cref="Peek16"/> loads them, so <see cref="Position"/> does not tell which of the two ways a
    /// coefficient was decoded.
    /// </remarks>
    /// <param name="table">The AC table.</param>
    /// <param name="quantization">The quantization table in zigzag order.</param>
    /// <param name="block">The 64 coefficients.</param>
    /// <param name="k">The index in zigzag order of the next coefficient, 1 to 63.</param>
    /// <param name="last">Raised to the index in zigzag order of the last coefficient that was written.</param>
    /// <returns>The index of the coefficient that the caller has to decode step by step, or a value above 63 at the end of the block.</returns>
    internal int DecodeCoefficients(HuffmanTable table, ReadOnlySpan<ushort> quantization, scoped Span<int> block, int k, scoped ref int last)
    {
        const int BlockLength = IntegerIdct.BlockLength;
        ref int lookup = ref MemoryMarshal.GetReference(table.CoefficientLookup);
        ref ushort codes = ref MemoryMarshal.GetReference(table.FastLookup);
        ref ushort factors = ref MemoryMarshal.GetReference(quantization[..BlockLength]);
        ref int output = ref MemoryMarshal.GetReference(block[..BlockLength]);
        ref byte natural = ref MemoryMarshal.GetReference(JpegZigzag.ToNatural[..BlockLength]);
        ulong buffer = _buffer;
        int count = _count;
        int position = _position;
        bool isEnding = _padding != 0;
        while (k < BlockLength)
        {
            if (count < 16)
            {
                if (!TryLoadBytes(ref buffer, ref count, ref position))
                {
                    _buffer = buffer;
                    _count = count;
                    _position = position;
                    Fill();
                    buffer = _buffer;
                    count = _count;
                    position = _position;
                    isEnding = _padding != 0;
                }
            }

            if (isEnding)
            {
                break;
            }

            // The indices have as many bits as the tables have entries for.
            int entry = Unsafe.Add(ref lookup, (nint)(buffer >> (BufferBits - HuffmanTable.CoefficientBits)));
            int bits = entry & 0xFF;
            int next = k + ((entry >> 8) & 0xFF);
            int value = entry >> 16;
            if (entry == 0)
            {
                // A short code with a long value.
                int code = Unsafe.Add(ref codes, (nint)(buffer >> (BufferBits - HuffmanTable.LookupBits)));
                int size = code & 15;
                int length = code >> 8;
                bits = length + size;
                if (size == 0 || bits > count)
                {
                    break;
                }

                next = k + ((code >> 4) & 15) + 1;
                value = JpegScanDecoder.Extend((int)((buffer << length) >> (BufferBits - size)), size);
            }

            if (value != 0)
            {
                int at = next - 1;
                if (at >= BlockLength)
                {
                    break;
                }

                // The indices are below 64, which the spans were cut to; ToNatural is a permutation of 0 to 63.
                Unsafe.Add(ref output, Unsafe.Add(ref natural, at)) = value * Unsafe.Add(ref factors, at);
                last = at;
            }

            buffer <<= bits;
            count -= bits;
            k = next;
        }

        _buffer = buffer;
        _count = count;
        _position = position;
        return k;
    }

    /// <summary>
    /// Drops the bits that are left of the byte the decoder is in, so that the next bit is the first of a byte: the bits that pad an
    /// interval before a restart marker (T.81 F.1.2.3).
    /// </summary>
    internal void AlignToByte()
    {
        int partial = _count % ByteBits;
        _buffer <<= partial;
        _count -= partial;
        _padding = Math.Min(_padding, _count);
    }

    /// <summary>
    /// Tells whether entropy-coded data remains before the next marker or the end: bytes that the reader holds or has not read yet, other
    /// than fill bytes. Call it after <see cref="AlignToByte"/>.
    /// </summary>
    /// <returns><see langword="true"/> when data remains.</returns>
    internal readonly bool HasDataBeforeMarker()
    {
        if (_count - _padding >= ByteBits)
        {
            return true;
        }

        if (_stopped)
        {
            return false;
        }

        int position = _position;
        while (position < _data.Length && _data[position] == 0xFF)
        {
            position++;
        }

        if (position >= _data.Length)
        {
            return false;
        }

        // A run of 0xFF ends either at a marker code (no data) or at a stuffed zero (a data byte 0xFF) or at data.
        return position == _position || _data[position] == 0;
    }

    /// <summary>
    /// Finds the next restart marker at or after the bytes the reader has not consumed, without moving the reader; data before it is
    /// passed over.
    /// </summary>
    /// <param name="number">The number of the marker, 0 to 7.</param>
    /// <param name="next">The offset of the first byte after the marker.</param>
    /// <returns><see langword="false"/> when the data has no further restart marker.</returns>
    internal readonly bool TryFindRestartMarker(out int number, out int next)
    {
        int position = _stopped ? _stopOffset : _position;
        return TryFindRestartMarker(_data, position, out number, out next);
    }

    // Does what Fill does in one read when none of the next bytes is 0xFF and eight are left; false, and nothing is changed, when not. A reader that has
    // stopped is at the end or at a byte 0xFF.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly bool TryLoadBytes(ref ulong buffer, ref int count, ref int position)
    {
        if (position > _data.Length - sizeof(ulong))
        {
            return false;
        }

        int bytes = (BufferBits - count) / ByteBits;
        ulong next = BinaryPrimitives.ReadUInt64BigEndian(_data[position..]) & (ulong.MaxValue << (BufferBits - (bytes * ByteBits)));
        if ((((next & LowBits) + LowestBits) & next & HighBits) != 0)
        {
            return false;
        }

        buffer |= next >> count;
        count += bytes * ByteBits;
        position += bytes;
        return true;
    }

    // Loads whole bytes until more than 56 bits are held; after a marker or the end the bytes are zeros and count as padding.
    private void Fill()
    {
        if (_count <= RefillThreshold && TryLoadBytes(ref _buffer, ref _count, ref _position))
        {
            return;
        }

        while (_count <= RefillThreshold)
        {
            int value = 0;
            if (_stopped || !TryReadByte(out value))
            {
                value = 0;
                _padding += ByteBits;
            }

            _buffer |= (ulong)(uint)value << (RefillThreshold - _count);
            _count += ByteBits;
        }
    }

    private bool TryReadByte(out int value)
    {
        value = 0;
        if (_position >= _data.Length)
        {
            Stop(_data.Length);
            return false;
        }

        byte current = _data[_position];
        if (current != 0xFF)
        {
            value = current;
            _position++;
            return true;
        }

        // 0xFF: fill bytes, then a stuffed zero (the data byte 0xFF) or a marker code.
        int code = _position + 1;
        while (code < _data.Length && _data[code] == 0xFF)
        {
            code++;
        }

        if (code >= _data.Length)
        {
            Stop(_data.Length);
            return false;
        }

        if (_data[code] != 0)
        {
            Stop(code - 1);
            return false;
        }

        value = 0xFF;
        _position = code + 1;
        return true;
    }

    private void Stop(int offset)
    {
        _stopped = true;
        _stopOffset = offset;
    }

    private static bool TryFindRestartMarker(ReadOnlySpan<byte> data, int from, out int number, out int next)
    {
        int position = from;
        while (position < data.Length)
        {
            int found = data[position..].IndexOf((byte)0xFF);
            if (found < 0)
            {
                break;
            }

            int code = position + found + 1;
            while (code < data.Length && data[code] == 0xFF)
            {
                code++;
            }

            if (code >= data.Length)
            {
                break;
            }

            byte marker = data[code];
            if (marker >= JpegMarker.Rst0 && marker <= JpegMarker.Rst7)
            {
                number = marker - JpegMarker.Rst0;
                next = code + 1;
                return true;
            }

            position = code + 1;
        }

        number = 0;
        next = data.Length;
        return false;
    }
}
