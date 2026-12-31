// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <summary>One variable-length code table of ITU-T T.832 clause 8, as a lookup of the next eight bits.</summary>
internal sealed class JpegXrCodeTable
{
    private const int LookupBits = 8;

    // The value in the high four bits and the length of the code in the low four.
    private readonly byte[] _lookup = new byte[1 << LookupBits];

    // The code word of each value and its length.
    private readonly (byte Word, byte Length)[] _words = new (byte Word, byte Length)[LookupBits * 2];

    /// <summary>Makes a table.</summary>
    /// <param name="codes">The code words, separated by commas; the place of a word is its value.</param>
    internal JpegXrCodeTable(string codes)
    {
        int value = 0;
        int word = 0;
        int length = 0;
        for (int i = 0; i <= codes.Length; i++)
        {
            if (i < codes.Length && codes[i] != ',')
            {
                word = (word << 1) | (codes[i] - '0');
                length++;
                continue;
            }

            int free = LookupBits - length;
            _lookup.AsSpan(word << free, 1 << free).Fill((byte)((value << 4) | length));
            _words[value] = ((byte)word, (byte)length);
            value++;
            word = 0;
            length = 0;
        }
    }

    internal int Read(JpegXrBitReader reader)
    {
        byte entry = _lookup[reader.Peek(LookupBits)];
        reader.Skip(entry & 15);
        return entry >> 4;
    }

    internal void Write(JpegXrBitWriter writer, int value)
    {
        (byte word, byte length) = _words[value];
        writer.Write(word, length);
    }
}

/// <summary>The code tables of ITU-T T.832 and the weights that choose between them (clauses 8.7 and 8.8.2).</summary>
internal sealed class JpegXrCodes
{
    /// <summary>Gets table 51.</summary>
    internal JpegXrCodeTable DcYuv { get; } = new("10,001,00001,0001,11,010,00000,011");

    /// <summary>Gets table 52.</summary>
    internal JpegXrCodeTable[] AbsLevel { get; } = [new("01,10,11,001,0001,00000,00001"), new("1,01,001,0001,00001,000000,000001")];

    /// <summary>Gets table 55.</summary>
    internal JpegXrCodeTable LowpassPattern444 { get; } = new("0,100,1010,1011,1100,1101,1110,1111");

    /// <summary>Gets table 56.</summary>
    internal JpegXrCodeTable LowpassPattern42X { get; } = new("0,10,110,111");

    /// <summary>Gets tables 59 and 60, which are the same.</summary>
    internal JpegXrCodeTable[] BlockCount { get; } = [new("1,01,001,0000,0001"), new("1,000,001,010,011")];

    /// <summary>Gets table 61.</summary>
    internal JpegXrCodeTable[] BlockCountChroma { get; } =
        [new("010,00000,0010,00001,00010,1,011,00011,0011"), new("1,001,010,0001,000001,011,00001,0000000,0000001")];

    /// <summary>Gets table 62.</summary>
    internal JpegXrCodeTable Ternary { get; } = new("1,01,00");

    /// <summary>Gets table 63.</summary>
    internal JpegXrCodeTable ChromaBlockCount { get; } = new("1,01,000,001");

    /// <summary>Gets table 64; the values stand for the patterns 3, 5, 6, 9, 10 and 12.</summary>
    internal JpegXrCodeTable PairPattern { get; } = new("00,01,100,101,110,111");

    /// <summary>Gets tables 76 to 78 for a longest run of 2, 3 and 4; the values stand for runs from 1 on.</summary>
    internal JpegXrCodeTable[] ShortRun { get; } = [new("1,0"), new("1,01,00"), new("1,01,001,000")];

    /// <summary>Gets table 79.</summary>
    internal JpegXrCodeTable RunIndex { get; } = new("1,01,001,0000,0001");

    /// <summary>Gets table 80.</summary>
    internal JpegXrCodeTable[] Index { get; } =
    [
        new("1,00000,001,00001,01,0001"),
        new("01,0000,10,0001,11,001"),
        new("0000,0001,01,10,11,001"),
        new("00000,00001,01,1,0001,001"),
    ];

    /// <summary>Gets table 81.</summary>
    internal JpegXrCodeTable IndexAtEnd { get; } = new("0,110,10,111");

    /// <summary>Gets table 82.</summary>
    internal JpegXrCodeTable[] FirstIndex { get; } =
    [
        new("00001,000001,0000000,0000001,00100,010,00101,1,00110,0001,00111,011"),
        new("0010,00010,000000,000001,0011,010,00011,11,011,100,00001,101"),
        new("11,001,0000000,0000001,00001,010,0000010,011,100,101,0000011,0001"),
        new("001,11,0000000,00001,00010,010,0000001,011,00011,100,000001,101"),
        new("010,1,0000001,0001,0000010,011,00000000,0010,0000011,0011,00000001,00001"),
    ];

    /// <summary>Gets table 86.</summary>
    internal sbyte[][] AbsLevelDelta { get; } = [[1, 0, -1, -1, -1, -1, -1]];

    /// <summary>Gets table 87.</summary>
    internal sbyte[][] FirstIndexDelta { get; } =
    [
        [1, 1, 1, 1, 1, 0, 0, -1, 2, 1, 0, 0],
        [2, 2, -1, -1, -1, 0, -2, -1, 0, 0, -2, -1],
        [-1, 1, 0, 2, 0, 0, 0, 0, -2, 0, 1, 1],
        [0, 1, 0, 1, -2, 0, -1, -1, -2, -1, -2, -2],
    ];

    /// <summary>Gets table 88.</summary>
    internal sbyte[][] IndexDelta { get; } = [[-1, 1, 1, 1, 0, 1], [-2, 0, 0, 2, 0, 0], [-1, -1, 0, 1, -2, 0]];

    /// <summary>Gets tables 89 and 90, which are the same.</summary>
    internal sbyte[][] BlockCountDelta { get; } = [[0, -1, 0, 1, 1]];

    /// <summary>Gets table 91.</summary>
    internal sbyte[][] BlockCountChromaDelta { get; } = [[2, 2, 1, 1, -1, -2, -2, -2, -3]];
}

/// <summary>An AdaptiveVLC structure of ITU-T T.832 clause 8.8: the table in use and the discriminants that change it.</summary>
/// <param name="tables">The code tables; two, or more than two with two discriminants.</param>
/// <param name="deltas">What each value adds to a discriminant, for the change between two neighbouring tables.</param>
internal sealed class JpegXrAdaptiveCode(JpegXrCodeTable[] tables, sbyte[][] deltas)
{
    private const int Bound = 8;
    private const int Limit = 64;

    private readonly bool _two = tables.Length == 2;
    private int _table;
    private int _lowerDelta;
    private int _upperDelta;
    private int _lower;
    private int _upper;

    internal void Reset()
    {
        _table = _two ? 0 : 1;
        SelectDeltas();
    }

    internal int Read(JpegXrBitReader reader)
    {
        int value = tables[_table].Read(reader);
        Count(value);
        return value;
    }

    internal void Write(JpegXrBitWriter writer, int value)
    {
        tables[_table].Write(writer, value);
        Count(value);
    }

    internal void Adapt()
    {
        if (_lower < -Bound && _table != 0)
        {
            _table--;
            SelectDeltas();
        }
        else if (_upper > Bound && _table != tables.Length - 1)
        {
            _table++;
            SelectDeltas();
        }
        else
        {
            _lower = Math.Clamp(_lower, -Limit, Limit);
            _upper = Math.Clamp(_upper, -Limit, Limit);
        }
    }

    private void Count(int value)
    {
        _lower += deltas[_lowerDelta][value];
        _upper += deltas[_upperDelta][value];
    }

    // With two tables both discriminants follow the one set of weights, which gives AdaptVLCTable1( ).
    private void SelectDeltas()
    {
        _lowerDelta = Math.Max(_table - 1, 0);
        _upperDelta = Math.Min(_table, deltas.Length - 1);
        _lower = 0;
        _upper = 0;
    }
}
