// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <summary>
/// The macroblocks of an image plane of one tile (ITU-T T.832 clauses 8.7 and 9.4 to 9.9), undone: the two levels of the transform without an overlap filter, the prediction, and the codes of
/// all bands in the spatial order. It is the other side of <see cref="JpegXrPlane"/> for a gray plane and for YUV 4:4:4.
/// </summary>
/// <param name="writer">Takes the codes.</param>
/// <param name="components">1 for a gray plane, 3 for YUV 4:4:4.</param>
/// <param name="columns">The macroblocks of a row.</param>
internal sealed class JpegXrPlaneEncoder(JpegXrBitWriter writer, int components, int columns)
{
    // The DC value of a macroblock and the lowpass values at the places 1, 2, 3, 4, 8 and 12.
    private const int PredictedCoefficients = 7;
    private const int Size = 256;

    private readonly JpegXrCodes _codes = new();
    private readonly PlaneState _state = new(components == 3 ? JpegXrColor.Yuv444 : JpegXrColor.Luma, components);

    // The values of the macroblock above in a column, until the macroblock of the current row takes their place.
    private readonly int[] _predicted = new int[columns * components * PredictedCoefficients];
    private readonly int[] _patterns = new int[columns * components];
    private readonly int[] _dcAboveLeft = new int[components];

    // The lowpass values of the macroblock before the prediction, and the highpass values after it; blocks of sixteen.
    private readonly int[] _low = new int[components * 16];
    private readonly int[] _high = new int[components * Size];

    /// <summary>Gets the samples of one macroblock, sixteen rows of sixteen values for each component; the encoding overwrites them.</summary>
    internal int[] Samples { get; } = new int[components * Size];

    private static ReadOnlySpan<byte> HierarchicalOrder => [0, 1, 4, 5, 2, 3, 6, 7, 8, 9, 12, 13, 10, 11, 14, 15];

    private static ReadOnlySpan<byte> Transpose444 => [0, 4, 8, 12, 1, 5, 9, 13, 2, 6, 10, 14, 3, 7, 11, 15];

    /// <summary>Encodes <see cref="Samples"/> as the next macroblock.</summary>
    /// <param name="column">The column of the macroblock; the columns of a row follow each other.</param>
    /// <param name="isTopRow">Whether it is in the first row.</param>
    internal void EncodeMacroblock(int column, bool isTopRow)
    {
        for (int i = 0; i < components; i++)
        {
            Span<int> samples = Samples.AsSpan(i * Size, Size);
            JpegXrForwardTransform.Transform(samples);
            for (int k = 0; k < 16; k++)
            {
                _low[(i * 16) + k] = samples[((k >> 2) * 64) + ((k & 3) * 4)];
            }
        }

        bool startsTotals = column % 16 == 0;
        bool adapts = startsTotals || column == columns - 1;
        int mode = WriteDc(column, isTopRow);
        if (adapts)
        {
            _state.DcLevels[0].Adapt();
            _state.DcLevels[1].Adapt();
        }

        if (startsTotals)
        {
            _state.LowpassScan.ResetTotals();
            _state.HorizontalScan.ResetTotals();
            _state.VerticalScan.ResetTotals();
        }

        WriteLowpass(column, mode);
        if (adapts)
        {
            _state.LowpassCodes.Adapt();
        }

        StorePredicted(column);
        WriteHighpass(column, isTopRow);
        if (adapts)
        {
            _state.HighpassCodes.Adapt();
            _state.GroupCount.Adapt();
            _state.BlockCount.Adapt();
        }
    }

    private static int Magnitude(int value, int bits)
    {
        return Math.Abs(value) >> bits;
    }

    // Tables 53, 54, 84 and 85: the low bits of a value, with its sign when nothing else of it is written.
    private void WriteLowBits(int value, int bits)
    {
        int size = Math.Abs(value);
        uint low = (uint)size & ((1u << bits) - 1);
        writer.Write(low, bits);
        if (low != 0 && size >> bits == 0)
        {
            writer.Write(value < 0);
        }
    }

    // MB_DC( ); gives the mode of the prediction.
    private int WriteDc(int column, bool isTopRow)
    {
        int width = components * PredictedCoefficients;
        ReadOnlySpan<int> above = _predicted.AsSpan(column * width, width);
        ReadOnlySpan<int> left = column == 0 ? default : _predicted.AsSpan((column - 1) * width, width);
        int mode = (column == 0, isTopRow) switch { (true, true) => 3, (true, false) => 1, (false, true) => 0, _ => ChooseDcMode(above, left) };
        Span<int> rest = stackalloc int[components];
        int present = 0;
        for (int i = 0; i < components; i++)
        {
            int place = i * PredictedCoefficients;
            rest[i] = _low[i * 16] - (mode switch { 0 => left[place], 1 => above[place], 2 => (above[place] + left[place]) >> 1, _ => 0 });
            present = (present << 1) | (Magnitude(rest[i], _state.DcModel.Bits(i == 0 ? 0 : 1)) != 0 ? 1 : 0);
        }

        if (components == 3)
        {
            _codes.DcYuv.Write(writer, present);
        }
        else
        {
            writer.Write((uint)present, 1);
        }

        for (int i = 0; i < components; i++)
        {
            int kind = i == 0 ? 0 : 1;
            int bits = _state.DcModel.Bits(kind);
            int size = Math.Abs(rest[i]);
            if (size >> bits != 0)
            {
                JpegXrBlockCodes.WriteLevel(writer, _state.DcLevels[kind], (size >> bits) + 1);
            }

            writer.Write((uint)size & ((1u << bits) - 1), bits);
            if (size != 0)
            {
                writer.Write(rest[i] < 0);
            }
        }

        _state.DcModel.Update(present >> (components - 1), components == 3 ? BitOperations.PopCount((uint)present & 3) : 0);
        return mode;
    }

    private int ChooseDcMode(ReadOnlySpan<int> above, ReadOnlySpan<int> left)
    {
        int horizontal = 0;
        int vertical = 0;
        for (int i = 0; i < components; i++)
        {
            int weight = i == 0 && components == 3 ? 2 : 1;
            horizontal += weight * Math.Abs(_dcAboveLeft[i] - left[i * PredictedCoefficients]);
            vertical += weight * Math.Abs(_dcAboveLeft[i] - above[i * PredictedCoefficients]);
        }

        return horizontal * 4 < vertical ? 1 : vertical * 4 < horizontal ? 0 : 2;
    }

    // MB_LP( ).
    private void WriteLowpass(int column, int mode)
    {
        Span<int> values = stackalloc int[components * 16];
        _low.CopyTo(values);
        int width = components * PredictedCoefficients;
        ReadOnlySpan<int> source = mode == 0 ? _predicted.AsSpan((column - 1) * width, width) : _predicted.AsSpan(column * width, width);
        uint present = 0;
        for (int i = 0; i < components; i++)
        {
            Span<int> block = values.Slice(i * 16, 16);
            for (int k = 1; k <= 3 && mode < 2; k++)
            {
                block[mode == 0 ? k * 4 : k] -= source[(i * PredictedCoefficients) + (mode == 0 ? k + 3 : k)];
            }

            int bits = _state.LowpassModel.Bits(i == 0 ? 0 : 1);
            for (int k = 1; k < 16; k++)
            {
                present |= Magnitude(block[k], bits) != 0 ? 1u << i : 0;
            }
        }

        WriteLowpassPattern(present);
        int luma = 0;
        int chroma = 0;
        for (int i = 0; i < components; i++)
        {
            int kind = i == 0 ? 0 : 1;
            int bits = _state.LowpassModel.Bits(kind);
            ReadOnlySpan<int> block = values.Slice(i * 16, 16);
            int count = WriteBlock(_state.LowpassCodes, _state.LowpassScan, kind, block, bits);
            luma += i == 0 ? count : 0;
            chroma += i == 0 ? 0 : count;
            for (int k = 1; k < 16 && bits != 0; k++)
            {
                WriteLowBits(block[Transpose444[k]], bits);
            }
        }

        _state.LowpassModel.Update(luma, chroma);
    }

    private void WriteLowpassPattern(uint pattern)
    {
        const int All = 7;
        if (components == 1)
        {
            writer.Write(pattern, 1);
            return;
        }

        if (_state.CountZero <= 0 || _state.CountMax < 0)
        {
            _codes.LowpassPattern444.Write(writer, _state.CountMax < _state.CountZero ? All - (int)pattern : (int)pattern);
        }
        else
        {
            writer.Write(pattern, 3);
        }

        _state.CountZero = Math.Clamp(_state.CountZero + (pattern == 0 ? -3 : 1), -8, 7);
        _state.CountMax = Math.Clamp(_state.CountMax + (pattern == All ? -3 : 1), -8, 7);
    }

    // The values of a block without their low bits, in the order of the scan; gives their number.
    private int WriteBlock(JpegXrBlockCodes codes, JpegXrScan scan, int kind, ReadOnlySpan<int> block, int bits)
    {
        Span<int> places = stackalloc int[15];
        Span<int> levels = stackalloc int[15];
        int count = 0;
        for (int place = 1; place < 16; place++)
        {
            int value = block[scan.At(place)];
            int size = Magnitude(value, bits);
            if (size != 0)
            {
                places[count] = place;
                levels[count++] = value < 0 ? -size : size;
            }
        }

        codes.WriteBlock(writer, kind, places[..count], levels[..count]);
        for (int k = 0; k < count; k++)
        {
            _ = scan.Next(places[k]);
        }

        return count;
    }

    private void StorePredicted(int column)
    {
        ReadOnlySpan<byte> places = [0, 1, 2, 3, 4, 8, 12];
        for (int i = 0; i < components; i++)
        {
            int at = ((column * components) + i) * PredictedCoefficients;
            _dcAboveLeft[i] = _predicted[at];
            for (int k = 0; k < places.Length; k++)
            {
                _predicted[at + k] = _low[(i * 16) + places[k]];
            }
        }
    }

    private int ChooseHighpassMode()
    {
        int horizontal = Math.Abs(_low[1]) + Math.Abs(_low[2]) + Math.Abs(_low[3]);
        int vertical = Math.Abs(_low[4]) + Math.Abs(_low[8]) + Math.Abs(_low[12]);
        for (int i = 1; i < components; i++)
        {
            horizontal += Math.Abs(_low[(i * 16) + 1]);
            vertical += Math.Abs(_low[(i * 16) + 4]);
        }

        return horizontal * 4 < vertical ? 0 : vertical * 4 < horizontal ? 1 : 2;
    }

    // MB_CBPHP( ) and MB_HP_FLEX( ).
    private void WriteHighpass(int column, bool isTopRow)
    {
        int mode = ChooseHighpassMode();
        Span<int> patterns = stackalloc int[components];
        for (int i = 0; i < components; i++)
        {
            int bits = _state.HighpassModel.Bits(i == 0 ? 0 : 1);
            ReadOnlySpan<int> samples = Samples.AsSpan(i * Size, Size);
            int pattern = 0;
            for (int b = 0; b < 16; b++)
            {
                int place = HierarchicalOrder[b];
                int origin = ((place >> 2) * 64) + ((place & 3) * 4);
                Span<int> block = _high.AsSpan((i * Size) + (b * 16), 16);
                block[0] = 0;
                int all = 0;
                for (int k = 1; k < 16; k++)
                {
                    int at = origin + ((k >> 2) * 16) + (k & 3);
                    int value = samples[at];
                    if (mode == 0 && (k & 3) == 0 && (place & 3) != 0)
                    {
                        value -= samples[at - 4];
                    }
                    else if (mode == 1 && k < 4 && place >= 4)
                    {
                        value -= samples[at - 64];
                    }

                    block[k] = value;
                    all |= Magnitude(value, bits);
                }

                pattern |= all != 0 ? 1 << b : 0;
            }

            int stored = (column * components) + i;
            int neighbour = column > 0 ? _patterns[stored - components] >> 5 : isTopRow ? 1 : _patterns[stored] >> 10;
            patterns[i] = PredictPattern(pattern, i == 0 ? 0 : 1, neighbour & 1);
            _patterns[stored] = pattern;
        }

        WritePatterns(patterns);
        JpegXrScan scan = mode == 1 ? _state.VerticalScan : _state.HorizontalScan;
        int luma = 0;
        int chroma = 0;
        for (int i = 0; i < components; i++)
        {
            int kind = i == 0 ? 0 : 1;
            int bits = _state.HighpassModel.Bits(kind);
            for (int b = 0; b < 16; b++)
            {
                ReadOnlySpan<int> block = _high.AsSpan((i * Size) + (b * 16), 16);
                int count = WriteBlock(_state.HighpassCodes, scan, kind, block, bits);
                luma += i == 0 ? count : 0;
                chroma += i == 0 ? 0 : count;
                for (int k = 1; k < 16 && bits != 0; k++)
                {
                    WriteLowBits(block[Transpose444[k]], bits);
                }
            }
        }

        _state.HighpassModel.Update(luma, chroma);
    }

    // Tables 57 and 58: which blocks have highpass values, in four groups of four blocks.
    private void WritePatterns(ReadOnlySpan<int> patterns)
    {
        // For each set of four blocks its class, and its place in the class.
        ReadOnlySpan<byte> kinds = [0, 1, 1, 2, 1, 3, 3, 4, 1, 3, 3, 4, 2, 4, 4, 5];
        ReadOnlySpan<byte> numbers = [0, 0, 1, 0, 2, 0, 1, 0, 3, 2, 3, 1, 1, 2, 3, 0];
        ReadOnlySpan<byte> bits = [0, 2, 1, 2, 2, 0];
        int u = components == 3 ? patterns[1] : 0;
        int v = components == 3 ? patterns[2] : 0;
        int any = patterns[0] | u | v;
        int groups = 0;
        for (int group = 0; group < 4; group++)
        {
            groups |= ((any >> (group * 4)) & 15) != 0 ? 1 << group : 0;
        }

        _state.GroupCount.Write(writer, BitOperations.PopCount((uint)groups));
        WriteRefinement(groups);
        for (int group = 0; group < 4; group++)
        {
            if (((groups >> group) & 1) == 0)
            {
                continue;
            }

            int luma = (patterns[0] >> (group * 4)) & 15;
            int uPart = (u >> (group * 4)) & 15;
            int vPart = (v >> (group * 4)) & 15;
            int kind = kinds[luma];
            int chroma = (uPart != 0 ? 1 : 0) + (vPart != 0 ? 2 : 0);
            _state.BlockCount.Write(writer, chroma == 0 ? kind - 1 : Math.Min(kind + 5, 8));
            if (chroma != 0)
            {
                _codes.Ternary.Write(writer, chroma - 1);
                if (kind >= 3)
                {
                    _codes.Ternary.Write(writer, kind - 3);
                }
            }

            writer.Write(numbers[luma], bits[kind]);
            foreach (int part in (ReadOnlySpan<int>)[uPart, vPart])
            {
                if (part != 0)
                {
                    _codes.ChromaBlockCount.Write(writer, BitOperations.PopCount((uint)part) - 1);
                    WriteRefinement(part);
                }
            }
        }
    }

    // REFINE_CBPHP( ) of table 58.
    private void WriteRefinement(int pattern)
    {
        ReadOnlySpan<byte> pairs = [3, 5, 6, 9, 10, 12];
        switch (BitOperations.PopCount((uint)pattern))
        {
            case 1:
                writer.Write((uint)BitOperations.Log2((uint)pattern), 2);
                break;
            case 2:
                _codes.PairPattern.Write(writer, pairs.IndexOf((byte)pattern));
                break;
            case 3:
                writer.Write((uint)BitOperations.Log2((uint)pattern ^ 15), 2);
                break;
            default:
                break;
        }
    }

    // Tables 66 to 68 and 106 undone: the steps of the decoder in reverse, each of which is its own inverse.
    private int PredictPattern(int pattern, int kind, int neighbour)
    {
        int rest = pattern;
        switch (_state.PatternState[kind])
        {
            case 0:
                rest ^= (rest & 0x3300) << 2;
                rest ^= (rest & 0x00CC) << 6;
                rest ^= (rest & 0x0033) << 2;
                rest ^= (rest & 0x0010) << 1;
                rest ^= (rest & 0x0002) << 3;
                rest ^= (rest & 0x0001) << 1;
                rest ^= neighbour;
                break;
            case 2:
                rest ^= 0xFFFF;
                break;
            default:
                break;
        }

        int count = BitOperations.PopCount((uint)pattern);
        int ones = _state.PatternOnes[kind] = Math.Clamp(_state.PatternOnes[kind] + count - 3, -16, 15);
        int zeros = _state.PatternZeros[kind] = Math.Clamp(_state.PatternZeros[kind] + 13 - count, -16, 15);
        _state.PatternState[kind] = ones < 0 ? (ones < zeros ? 1 : 2) : zeros < 0 ? 2 : 0;
        return rest;
    }

    // What the codes of a tile adapt to.
    private sealed class PlaneState
    {
        internal PlaneState(JpegXrColor color, int components)
        {
            var codes = new JpegXrCodes();
            DcModel = new(0, color, components);
            LowpassModel = new(1, color, components);
            HighpassModel = new(2, color, components);
            DcLevels = [new(codes.AbsLevel, codes.AbsLevelDelta), new(codes.AbsLevel, codes.AbsLevelDelta)];
            LowpassCodes = new(codes);
            HighpassCodes = new(codes);
            GroupCount = new(codes.BlockCount, codes.BlockCountDelta);
            BlockCount = components == 3 ? new(codes.BlockCountChroma, codes.BlockCountChromaDelta) : new(codes.BlockCount, codes.BlockCountDelta);

            DcModel.Reset();
            LowpassModel.Reset();
            HighpassModel.Reset();
            DcLevels[0].Reset();
            DcLevels[1].Reset();
            LowpassCodes.Reset();
            HighpassCodes.Reset();
            GroupCount.Reset();
            BlockCount.Reset();
            LowpassScan.Reset();
            HorizontalScan.Reset();
            VerticalScan.Reset();
        }

        internal JpegXrBitModel DcModel { get; }

        internal JpegXrBitModel LowpassModel { get; }

        internal JpegXrBitModel HighpassModel { get; }

        internal JpegXrAdaptiveCode[] DcLevels { get; }

        internal JpegXrBlockCodes LowpassCodes { get; }

        internal JpegXrBlockCodes HighpassCodes { get; }

        internal JpegXrAdaptiveCode GroupCount { get; }

        internal JpegXrAdaptiveCode BlockCount { get; }

        internal JpegXrScan LowpassScan { get; } = new(vertical: false);

        internal JpegXrScan HorizontalScan { get; } = new(vertical: false);

        internal JpegXrScan VerticalScan { get; } = new(vertical: true);

        internal int CountZero { get; set; } = 1;

        internal int CountMax { get; set; } = 1;

        internal int[] PatternState { get; } = new int[2];

        internal int[] PatternOnes { get; } = [-4, -4];

        internal int[] PatternZeros { get; } = [4, 4];
    }
}
