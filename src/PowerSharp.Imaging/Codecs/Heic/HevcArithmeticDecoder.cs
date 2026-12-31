// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>
/// The arithmetic decoding engine of clause 9.3 with its context variables. The register holds ivlOffset and up to 48 bits that follow it
/// in the data, so that most bins need no look at the data. Behind the end of the data it reads zeros; <see cref="IsPastEnd"/> tells it.
/// </summary>
internal sealed class HevcArithmeticDecoder
{
    private const int RefillBits = 32;

    private readonly byte[] _data;
    private readonly int _end;
    private readonly byte[] _contexts = new byte[HevcContext.Count];
    private int _next;
    private ulong _value;
    private int _bits;
    private uint _range;

    /// <summary>Creates a decoder. <see cref="Restart"/> has to follow.</summary>
    /// <param name="data">The buffer that holds the payload of a slice segment.</param>
    /// <param name="end">The end of the payload.</param>
    internal HevcArithmeticDecoder(byte[] data, int end)
    {
        _data = data;
        _end = end;
    }

    /// <summary>Gets a value that tells whether bits behind the end of the data were used.</summary>
    internal bool IsPastEnd => ((long)_next * 8) - _bits > (long)_end * 8;

    /// <summary>Gets the first whole byte behind the bits that were used.</summary>
    internal int BytePosition => (int)Math.Min((((long)_next * 8) - _bits + 7) >> 3, _end);

    /// <summary>Gets StatCoeff, which the Rice parameters start from.</summary>
    internal byte[] RiceStatistics { get; } = new byte[4];

    /// <summary>Gets the data from a byte on.</summary>
    internal ReadOnlySpan<byte> GetRest(int position)
    {
        return _data.AsSpan(position, _end - position);
    }

    /// <summary>Starts the engine at a byte (clause 9.3.2.6). The contexts stay as they are.</summary>
    internal void Restart(int position)
    {
        _next = position;
        _value = 0;
        _bits = -9;
        _range = 510;
        Refill();
    }

    /// <summary>Sets the contexts to what they are at the start of a slice (clause 9.3.2.2).</summary>
    /// <param name="quantizer">SliceQpY.</param>
    internal void InitializeContexts(int quantizer)
    {
        ReadOnlySpan<byte> initial = HevcTables.InitialContexts;
        int parameter = Math.Clamp(quantizer, 0, 51);
        for (int i = 0; i < _contexts.Length; i++)
        {
            int slope = ((initial[i] >> 4) * 5) - 45;
            int offset = ((initial[i] & 15) << 3) - 16;
            int state = Math.Clamp(((slope * parameter) >> 4) + offset, 1, 126);
            _contexts[i] = (byte)(state <= 63 ? (63 - state) << 1 : ((state - 64) << 1) | 1);
        }

        RiceStatistics.AsSpan().Clear();
    }

    /// <summary>Copies the contexts and the Rice statistics (clause 9.3.2.4).</summary>
    internal void Save(Span<byte> target)
    {
        _contexts.CopyTo(target);
        RiceStatistics.CopyTo(target[HevcContext.Count..]);
    }

    /// <summary>Takes up contexts that <see cref="Save"/> put aside (clause 9.3.2.5).</summary>
    internal void Load(ReadOnlySpan<byte> source)
    {
        source[..HevcContext.Count].CopyTo(_contexts);
        source.Slice(HevcContext.Count, RiceStatistics.Length).CopyTo(RiceStatistics);
    }

    /// <summary>Decodes a bin with a context (clause 9.3.4.3.2).</summary>
    internal int DecodeBin(int context)
    {
        ref byte variable = ref _contexts[context];
        int state = variable >> 1;
        int symbol = variable & 1;
        uint lps = HevcTables.LpsRange[(state << 2) | (int)((_range >> 6) & 3)];
        _range -= lps;
        ulong limit = (ulong)_range << _bits;
        if (_value < limit)
        {
            if (state < 62)
            {
                variable += 2;
            }

            if (_range < 256)
            {
                _range <<= 1;
                if (--_bits < 0)
                {
                    Refill();
                }
            }

            return symbol;
        }

        _value -= limit;
        int shift = BitOperations.LeadingZeroCount(lps) - 23;
        _range = lps << shift;
        _bits -= shift;
        if (_bits < 0)
        {
            Refill();
        }

        variable = (byte)((HevcTables.NextStateLps[state] << 1) | (state == 0 ? 1 - symbol : symbol));
        return 1 - symbol;
    }

    /// <summary>Decodes a bin without a context (clause 9.3.4.3.4).</summary>
    internal int DecodeBypass()
    {
        if (--_bits < 0)
        {
            Refill();
        }

        ulong limit = (ulong)_range << _bits;
        if (_value < limit)
        {
            return 0;
        }

        _value -= limit;
        return 1;
    }

    /// <summary>Decodes up to 32 bins without a context, the highest first.</summary>
    internal uint DecodeBypass(int count)
    {
        uint value = 0;
        for (; count > 0; count--)
        {
            value = (value << 1) | (uint)DecodeBypass();
        }

        return value;
    }

    /// <summary>Decodes a bin that can end the data (clause 9.3.4.3.5).</summary>
    internal bool DecodeTerminate()
    {
        _range -= 2;
        if (_value >= (ulong)_range << _bits)
        {
            return true;
        }

        if (_range < 256)
        {
            _range <<= 1;
            if (--_bits < 0)
            {
                Refill();
            }
        }

        return false;
    }

    // Called with fewer than 0 bits behind the offset (at least -9): takes in 32 bits more.
    private void Refill()
    {
        uint word = 0;
        for (int i = 0; i < RefillBits / 8; i++)
        {
            word = (word << 8) | (_next < _end ? _data[_next] : 0u);
            _next++;
        }

        _value = (_value << RefillBits) | word;
        _bits += RefillBits;
    }
}
