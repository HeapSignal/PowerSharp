// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>
/// The arithmetic decoder of AV1 (specification, section 8.2). Probabilities are kept as 32768 minus the value of the specification.
/// </summary>
/// <remarks>
/// The upper 16 bits of the window are the SymbolValue of the specification, the bits below them are read ahead. The data are inverted, so
/// that the zeros that stand behind the end of the data are ones here.
/// </remarks>
internal sealed class Av1SymbolDecoder
{
    private const int ValueShift = 48;

    private readonly byte[] _data;
    private readonly int _end;
    private readonly bool _adapt;
    private long _position;
    private ulong _window;
    private uint _range = 1 << 15;
    private int _ahead = -15;

    /// <summary>Starts decoding.</summary>
    /// <param name="data">The buffer that holds the tile.</param>
    /// <param name="start">Where the tile starts.</param>
    /// <param name="length">The bytes of the tile.</param>
    /// <param name="adapt">Whether the probabilities follow what is decoded.</param>
    internal Av1SymbolDecoder(byte[] data, int start, int length, bool adapt)
    {
        _data = data;
        _position = start;
        _end = start + length;
        _adapt = adapt;
        Refill();
    }

    /// <summary>Gets a value indicating whether more than the padding behind the data was used.</summary>
    internal bool IsExhausted => ((_end - _position) * 8) + _ahead < -14;

    /// <summary>Decodes a symbol and adapts its probabilities.</summary>
    /// <param name="cdfs">The probabilities of the tile.</param>
    /// <param name="offset">Where those of this symbol start.</param>
    /// <param name="count">How many values the symbol has.</param>
    internal int ReadSymbol(ushort[] cdfs, int offset, int count)
    {
        Span<ushort> cdf = cdfs.AsSpan(offset, count + 1);
        uint value = (uint)(_window >> ValueShift);
        uint step = _range >> 8;
        uint current = _range;
        uint previous;
        int symbol = -1;
        do
        {
            symbol++;
            previous = current;
            current = ((step * (uint)(cdf[symbol] >> 6)) >> 1) + (uint)(4 * (count - symbol - 1));
        }
        while (value < current);

        Renormalize(previous, current);
        if (_adapt)
        {
            Adapt(cdf, symbol, count);
        }

        return symbol;
    }

    /// <summary>Decodes a symbol of two values.</summary>
    internal bool ReadFlag(ushort[] cdfs, int offset)
    {
        return ReadSymbol(cdfs, offset, 2) != 0;
    }

    /// <summary>Decodes a flag with a probability that does not adapt.</summary>
    /// <param name="probability">The probability of 1 times 32768.</param>
    internal bool ReadFixed(int probability)
    {
        uint current = (((_range >> 8) * (uint)(probability >> 6)) >> 1) + 4;
        if ((uint)(_window >> ValueShift) < current)
        {
            Renormalize(current, 0);
            return true;
        }

        Renormalize(_range, current);
        return false;
    }

    /// <summary>L(n): a number of n bits.</summary>
    internal int ReadLiteral(int bits)
    {
        int value = 0;
        for (int i = 0; i < bits; i++)
        {
            value = (value << 1) | (ReadFixed(1 << 14) ? 1 : 0);
        }

        return value;
    }

    /// <summary>NS(n): a number below <paramref name="limit"/>.</summary>
    internal int ReadNonSymmetric(int limit)
    {
        int width = BitOperations.Log2((uint)limit) + 1;
        int shorter = (1 << width) - limit;
        int value = ReadLiteral(width - 1);
        return value < shorter ? value : (value << 1) - shorter + ReadLiteral(1);
    }

    private static void Adapt(Span<ushort> cdf, int symbol, int count)
    {
        int uses = cdf[count];
        int rate = 3 + (uses > 15 ? 1 : 0) + (uses > 31 ? 1 : 0) + (count > 3 ? 2 : 1);
        for (int i = 0; i < symbol; i++)
        {
            cdf[i] += (ushort)((32768 - cdf[i]) >> rate);
        }

        for (int i = symbol; i < count - 1; i++)
        {
            cdf[i] -= (ushort)(cdf[i] >> rate);
        }

        cdf[count] = (ushort)(uses < 32 ? uses + 1 : uses);
    }

    private void Renormalize(uint previous, uint current)
    {
        uint range = previous - current;
        int shift = 15 - BitOperations.Log2(range);
        _range = range << shift;
        _window = (_window - ((ulong)current << ValueShift)) << shift;
        _ahead -= shift;
        if (_ahead < 0)
        {
            Refill();
        }
    }

    private void Refill()
    {
        for (int shift = ValueShift - 8 - _ahead; shift >= 0; shift -= 8)
        {
            byte next = _position < _end ? _data[_position] : (byte)0;
            _window |= (ulong)(byte)~next << shift;
            _position++;
            _ahead += 8;
        }
    }
}
