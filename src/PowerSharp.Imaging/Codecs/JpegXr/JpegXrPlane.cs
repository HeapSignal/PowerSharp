// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <summary>
/// An image plane (ITU-T T.832 clauses 8.7 and 9.4 to 9.8): the parsing of its macroblocks, the prediction and the dequantization of
/// their coefficients. The coefficients are written to the places of the samples that the transforms make of them, so that one array
/// for each component is all that is stored.
/// </summary>
internal sealed class JpegXrPlane
{
    private const int PredictedCoefficients = 7;

    private readonly JpegXrPlaneHeader _header;
    private readonly JpegXrCodes _codes;
    private readonly JpegXrColor _color;
    private readonly int _components;
    private readonly int _columns;

    private readonly JpegXrQuantizers _dcQuantizers = new();
    private readonly JpegXrQuantizers _lowpassQuantizers = new();
    private readonly JpegXrQuantizers _highpassQuantizers = new();
    private bool _lowpassUsesDc;
    private bool _highpassUsesLowpass;

    // The values of the macroblock above in a column, until the macroblock of the current row takes their place.
    private readonly int[] _predicted;
    private readonly ushort[] _patterns;
    private readonly int[] _dcAboveLeft;

    // What the bands of one macroblock hand on, one entry for each macroblock.
    private readonly byte[] _dcModes;
    private readonly byte[] _lowpassSets;
    private readonly byte[] _highpassSets;
    private readonly byte[] _highpassModes;
    private readonly byte[] _flexbits;

    private readonly JpegXrBitModel _dcModel;
    private readonly JpegXrBitModel _lowpassModel;
    private readonly JpegXrBitModel _highpassModel;
    private readonly JpegXrScan _lowpassScan = new(vertical: false);
    private readonly JpegXrScan _horizontalScan = new(vertical: false);
    private readonly JpegXrScan _verticalScan = new(vertical: true);

    private readonly JpegXrAdaptiveCode[] _dcLevels;
    private readonly JpegXrBlockCodes _lowpassCodes;
    private readonly JpegXrBlockCodes _highpassCodes;
    private readonly JpegXrAdaptiveCode _groupCount;
    private readonly JpegXrAdaptiveCode _blockCount;
    private int _countZero;
    private int _countMax;

    private readonly int[] _patternState = new int[2];
    private readonly int[] _patternOnes = new int[2];
    private readonly int[] _patternZeros = new int[2];

    internal JpegXrPlane(JpegXrPlaneHeader header, JpegXrCodes codes, int columns, int rows)
    {
        _header = header;
        _codes = codes;
        _color = header.Color;
        _components = header.Components;
        _columns = columns;
        int macroblocks = columns * rows;
        Samples = new int[_components][];
        for (int i = 0; i < _components; i++)
        {
            Samples[i] = new int[macroblocks * BlockColumns(i) * BlockRows(i) * 16];
        }

        _predicted = new int[columns * _components * PredictedCoefficients];
        _patterns = new ushort[columns * _components];
        _dcAboveLeft = new int[_components];
        _dcModes = new byte[macroblocks];
        _lowpassSets = new byte[macroblocks];
        _highpassSets = new byte[macroblocks];
        _highpassModes = new byte[macroblocks];
        _flexbits = new byte[macroblocks * 2];

        _dcModel = new(0, _color, _components);
        _lowpassModel = new(1, _color, _components);
        _highpassModel = new(2, _color, _components);
        _dcLevels = [new(codes.AbsLevel, codes.AbsLevelDelta), new(codes.AbsLevel, codes.AbsLevelDelta)];
        _lowpassCodes = new(codes);
        _highpassCodes = new(codes);
        _groupCount = new(codes.BlockCount, codes.BlockCountDelta);
        _blockCount = _color is JpegXrColor.Yuv420 or JpegXrColor.Yuv422 or JpegXrColor.Yuv444
            ? new(codes.BlockCountChroma, codes.BlockCountChromaDelta)
            : new(codes.BlockCount, codes.BlockCountDelta);
    }

    internal JpegXrPlaneHeader Header => _header;

    /// <summary>Gets the samples of each component; rows of <see cref="Stride"/> values.</summary>
    internal int[][] Samples { get; }

    /// <summary>Gets a value indicating whether the data of the current tile broke a rule that the parsing needs.</summary>
    internal bool IsCorrupt { get; private set; }

    private static ReadOnlySpan<byte> HierarchicalOrder => [0, 1, 4, 5, 2, 3, 6, 7, 8, 9, 12, 13, 10, 11, 14, 15];

    private static ReadOnlySpan<byte> Transpose444 => [0, 4, 8, 12, 1, 5, 9, 13, 2, 6, 10, 14, 3, 7, 11, 15];

    /// <summary>The bytes of the arrays of a plane, to check them against the memory budget before it is made.</summary>
    internal static long MeasureBytes(JpegXrPlaneHeader header, int columns, int rows)
    {
        long samples = 256;
        long chroma = header.Color switch { JpegXrColor.Yuv420 => 64, JpegXrColor.Yuv422 => 128, _ => 256 };
        samples += chroma * (header.Components - 1);
        return (long)columns * rows * ((samples * sizeof(int)) + 6);
    }

    internal int BlockColumns(int component)
    {
        return component > 0 && _header.HalfWidthChroma ? 2 : 4;
    }

    internal int BlockRows(int component)
    {
        return component > 0 && _color == JpegXrColor.Yuv420 ? 2 : 4;
    }

    internal int Stride(int component)
    {
        return _columns * BlockColumns(component) * 4;
    }

    /// <summary>Starts a tile: all adaptive state is set back.</summary>
    internal void StartTile()
    {
        IsCorrupt = false;
        foreach (JpegXrAdaptiveCode code in _dcLevels)
        {
            code.Reset();
        }

        _lowpassCodes.Reset();
        _highpassCodes.Reset();
        _groupCount.Reset();
        _blockCount.Reset();
        _dcModel.Reset();
        _lowpassModel.Reset();
        _highpassModel.Reset();
        _lowpassScan.Reset();
        _horizontalScan.Reset();
        _verticalScan.Reset();
        _countZero = 1;
        _countMax = 1;
        for (int i = 0; i < 2; i++)
        {
            _patternState[i] = 0;
            _patternOnes[i] = -4;
            _patternZeros[i] = 4;
        }
    }

    /// <summary>TILE_HEADER_DC( ).</summary>
    internal void ReadDcHeader(JpegXrBitReader reader)
    {
        if (_header.DcUniform)
        {
            _dcQuantizers.CopyFrom(_header.Dc);
        }
        else
        {
            IsCorrupt |= !_dcQuantizers.Read(reader, 1, _components);
        }
    }

    /// <summary>TILE_HEADER_LOWPASS( ).</summary>
    internal void ReadLowpassHeader(JpegXrBitReader reader)
    {
        _lowpassUsesDc = false;
        if (_header.LowpassUniform)
        {
            _lowpassQuantizers.CopyFrom(_header.Lowpass);
        }
        else if (reader.ReadFlag())
        {
            _lowpassUsesDc = true;
            _lowpassQuantizers.CopyFrom(_dcQuantizers);
        }
        else
        {
            IsCorrupt |= !_lowpassQuantizers.Read(reader, (int)reader.Read(4) + 1, _components);
        }
    }

    /// <summary>TILE_HEADER_HIGHPASS( ).</summary>
    internal void ReadHighpassHeader(JpegXrBitReader reader)
    {
        _highpassUsesLowpass = false;
        if (_header.HighpassUniform)
        {
            _highpassQuantizers.CopyFrom(_header.Highpass);
        }
        else if (reader.ReadFlag())
        {
            _highpassUsesLowpass = true;
            _highpassQuantizers.CopyFrom(_lowpassQuantizers);
        }
        else
        {
            IsCorrupt |= !_highpassQuantizers.Read(reader, (int)reader.Read(4) + 1, _components);
        }
    }

    internal void ReadLowpassSet(JpegXrBitReader reader, in JpegXrMacroblock at)
    {
        _lowpassSets[at.Index] = !_lowpassUsesDc && _lowpassQuantizers.Count > 1 ? ReadSet(reader, _lowpassQuantizers.Count) : (byte)0;
    }

    internal void ReadHighpassSet(JpegXrBitReader reader, in JpegXrMacroblock at)
    {
        _highpassSets[at.Index] = _highpassUsesLowpass
            ? _lowpassSets[at.Index]
            : _highpassQuantizers.Count > 1 ? ReadSet(reader, _highpassQuantizers.Count) : (byte)0;
    }

    /// <summary>MB_DC( ), the prediction of the DC coefficients and their dequantization.</summary>
    internal void ReadDc(JpegXrBitReader reader, in JpegXrMacroblock at)
    {
        Span<int> values = stackalloc int[JpegXrPlaneHeader.MaxComponents];
        int luma = 0;
        int chroma = 0;
        if (_color is JpegXrColor.Yuv420 or JpegXrColor.Yuv422 or JpegXrColor.Yuv444)
        {
            int present = _codes.DcYuv.Read(reader);
            values[0] = ReadDcValue(reader, _dcModel.Bits(0), 0, (present & 4) != 0);
            values[1] = ReadDcValue(reader, _dcModel.Bits(1), 1, (present & 2) != 0);
            values[2] = ReadDcValue(reader, _dcModel.Bits(1), 1, (present & 1) != 0);
            luma = present >> 2;
            chroma = BitOperations.PopCount((uint)present & 3);
        }
        else
        {
            for (int i = 0; i < _components; i++)
            {
                bool present = reader.ReadFlag();
                values[i] = ReadDcValue(reader, _dcModel.Bits(i == 0 ? 0 : 1), 0, present);
                if (present && i == 0)
                {
                    luma++;
                }
                else if (present)
                {
                    chroma++;
                }
            }
        }

        _dcModel.Update(luma, chroma);
        if (at.Adapts)
        {
            _dcLevels[0].Adapt();
            _dcLevels[1].Adapt();
        }

        PredictDc(values, at);
        for (int i = 0; i < _components; i++)
        {
            Samples[i][Origin(i, at)] = values[i] * Scale(_dcQuantizers[0, i], i == 0 ? 1 : 0);
        }
    }

    /// <summary>MB_LP( ), the prediction of the lowpass coefficients, their dequantization and the choice of the highpass mode.</summary>
    internal void ReadLowpass(JpegXrBitReader reader, in JpegXrMacroblock at)
    {
        if (at.StartsTotals)
        {
            _lowpassScan.ResetTotals();
        }

        bool joint = _header.HalfWidthChroma;
        int groups = joint ? 2 : _components;
        uint pattern = ReadLowpassPattern(reader, groups);
        Span<int> values = stackalloc int[JpegXrPlaneHeader.MaxComponents * 16];
        values.Clear();
        int luma = 0;
        int chroma = 0;
        for (int i = 0; i < groups && !IsCorrupt; i++)
        {
            int nonZero = 0;
            bool isJoint = joint && i > 0;
            if (((pattern >> i) & 1) != 0)
            {
                nonZero = isJoint ? ReadJointLowpass(reader, values) : ReadLowpassBlock(reader, i, values.Slice(i * 16, 16));
            }

            if (i == 0)
            {
                luma += nonZero;
            }
            else
            {
                chroma += nonZero;
            }

            int bits = _lowpassModel.Bits(i == 0 ? 0 : 1);
            if (bits == 0)
            {
                continue;
            }

            if (isJoint)
            {
                int count = _color == JpegXrColor.Yuv420 ? 4 : 8;
                for (int k = 1; k < count; k++)
                {
                    int place = TransposeHalf(k);
                    Refine(reader, ref values[16 + place], bits);
                    Refine(reader, ref values[32 + place], bits);
                }
            }
            else
            {
                for (int k = 1; k < 16; k++)
                {
                    Refine(reader, ref values[(i * 16) + Transpose444[k]], bits);
                }
            }
        }

        _lowpassModel.Update(luma, chroma);
        if (at.Adapts)
        {
            _lowpassCodes.Adapt();
        }

        PredictLowpass(values, at);

        // Clause 9.6.3.2 does not say it, but the codestreams of ITU-T T.834 decode only when the mode comes from the values before their
        // dequantization, where the components have the weights that they were coded with.
        _highpassModes[at.Index] = (byte)ChooseHighpassMode(values);
        for (int i = 0; i < _components; i++)
        {
            int scale = Scale(_lowpassQuantizers[_lowpassSets[at.Index], i], i == 0 ? 1 : 0);
            int columns = BlockColumns(i);
            int count = columns * BlockRows(i);
            int origin = Origin(i, at);
            int stride = Stride(i);
            ReadOnlySpan<int> block = values.Slice(i * 16, 16);
            for (int j = 1; j < count; j++)
            {
                Samples[i][origin + (j / columns * 4 * stride) + (j % columns * 4)] = block[j] * scale;
            }
        }
    }

    /// <summary>MB_CBPHP( ) with MB_HP( ) or MB_HP_FLEX( ): the highpass coefficients, before their low bits, prediction and scaling.</summary>
    /// <param name="reader">The data.</param>
    /// <param name="at">The macroblock.</param>
    /// <param name="flexbits">Whether the low bits of each block follow the block.</param>
    /// <param name="trim">How many of the low bits were left out.</param>
    internal void ReadHighpass(JpegXrBitReader reader, in JpegXrMacroblock at, bool flexbits, int trim)
    {
        ReadPatterns(reader, at);
        if (at.StartsTotals)
        {
            _horizontalScan.ResetTotals();
            _verticalScan.ResetTotals();
        }

        JpegXrScan scan = _highpassModes[at.Index] == 1 ? _verticalScan : _horizontalScan;
        int luma = 0;
        int chroma = 0;
        for (int i = 0; i < _components && !IsCorrupt; i++)
        {
            int index = i == 0 ? 0 : 1;
            int bits = _highpassModel.Bits(index);
            int columns = BlockColumns(i);
            int count = columns * BlockRows(i);
            int origin = Origin(i, at);
            int stride = Stride(i);
            uint pattern = _patterns[(at.Column * _components) + i];
            for (int block = 0; block < count && !IsCorrupt; block++)
            {
                int place = count == 16 ? HierarchicalOrder[block] : block;
                Span<int> samples = Samples[i].AsSpan(origin + (place / columns * 4 * stride) + (place % columns * 4));
                if (((pattern >> block) & 1) != 0)
                {
                    int nonZero = ReadHighpassBlock(reader, index, scan, samples, stride, bits);
                    luma += index == 0 ? nonZero : 0;
                    chroma += index == 0 ? 0 : nonZero;
                }

                if (flexbits)
                {
                    ReadFlexbits(reader, samples, stride, bits, trim);
                }
            }
        }

        _flexbits[at.Index * 2] = (byte)_highpassModel.Bits(0);
        _flexbits[(at.Index * 2) + 1] = (byte)_highpassModel.Bits(1);
        _highpassModel.Update(luma, chroma);
        if (at.Adapts)
        {
            _highpassCodes.Adapt();
            _groupCount.Adapt();
            _blockCount.Adapt();
        }
    }

    /// <summary>MB_FLEXBITS( ).</summary>
    internal void ReadFlexbits(JpegXrBitReader reader, in JpegXrMacroblock at, int trim)
    {
        for (int i = 0; i < _components; i++)
        {
            int bits = _flexbits[(at.Index * 2) + (i == 0 ? 0 : 1)];
            int columns = BlockColumns(i);
            int count = columns * BlockRows(i);
            int origin = Origin(i, at);
            int stride = Stride(i);
            for (int block = 0; block < count; block++)
            {
                int place = count == 16 ? HierarchicalOrder[block] : block;
                ReadFlexbits(reader, Samples[i].AsSpan(origin + (place / columns * 4 * stride) + (place % columns * 4)), stride, bits, trim);
            }
        }
    }

    /// <summary>The dequantization of the highpass coefficients and their prediction from the block to the left or above (clause 9.6.3).</summary>
    internal void FinishHighpass(in JpegXrMacroblock at)
    {
        int mode = _highpassModes[at.Index];
        for (int i = 0; i < _components; i++)
        {
            int scale = Scale(_highpassQuantizers[_highpassSets[at.Index], i], 1);
            int stride = Stride(i);
            int width = BlockColumns(i) * 4;
            int height = BlockRows(i) * 4;
            Span<int> samples = Samples[i].AsSpan(Origin(i, at));
            for (int y = 0; y < height; y++)
            {
                Span<int> row = samples.Slice(y * stride, width);
                bool lowpassRow = (y & 3) == 0;
                for (int x = 0; x < width; x++)
                {
                    if (!lowpassRow || (x & 3) != 0)
                    {
                        row[x] *= scale;
                    }
                }

                if (mode == 0 && !lowpassRow)
                {
                    for (int x = 4; x < width; x += 4)
                    {
                        row[x] += row[x - 4];
                    }
                }
                else if (mode == 1 && lowpassRow && y > 0)
                {
                    Span<int> above = samples.Slice((y - 4) * stride, width);
                    for (int x = 0; x < width; x++)
                    {
                        if ((x & 3) != 0)
                        {
                            row[x] += above[x];
                        }
                    }
                }
            }
        }
    }

    private static byte ReadSet(JpegXrBitReader reader, int count)
    {
        // Table 48. A value beyond the last set comes from damaged data only.
        int bits = count switch { < 4 => 1, < 6 => 2, < 10 => 3, _ => 4 };
        return reader.ReadFlag() ? (byte)Math.Min(reader.Read(bits) + 1, (uint)count - 1) : (byte)0;
    }

    // Tables 53 and 54.
    private static void Refine(JpegXrBitReader reader, ref int value, int bits)
    {
        int low = (int)reader.Read(bits);
        if (value > 0)
        {
            value = (value << bits) + low;
        }
        else if (value < 0)
        {
            value = (value << bits) - low;
        }
        else
        {
            value = low != 0 && reader.ReadFlag() ? -low : low;
        }
    }

    // Tables 84 and 85.
    private static void ReadFlexbits(JpegXrBitReader reader, Span<int> samples, int stride, int bits, int trim)
    {
        int left = bits - trim;
        if (left <= 0)
        {
            return;
        }

        for (int n = 1; n < 16; n++)
        {
            ref int sample = ref samples[((n & 3) * stride) + (n >> 2)];
            int low = (int)reader.Read(left);
            bool negative = sample < 0 || (sample == 0 && low != 0 && reader.ReadFlag());
            sample += (negative ? -low : low) << trim;
        }
    }

    // Table 149.
    private int Scale(int parameter, int shift)
    {
        if (parameter == 0)
        {
            return 1;
        }

        if (_header.Scaled)
        {
            return parameter < 16 ? parameter << shift : (16 + (parameter & 15)) << ((parameter >> 4) - 1 + shift);
        }

        return parameter switch
        {
            < 32 => (parameter + 3) >> 2,
            < 48 => (16 + (parameter & 15) + 1) >> 1,
            _ => (16 + (parameter & 15)) << ((parameter >> 4) - 3),
        };
    }

    private static int TransposeHalf(int index)
    {
        // iTranspose420 and iTranspose422 exchange the second and the third of four places.
        return (index & 3) is 1 or 2 ? index ^ 3 : index;
    }

    private int Origin(int component, in JpegXrMacroblock at)
    {
        return (at.Row * BlockRows(component) * 4 * Stride(component)) + (at.Column * BlockColumns(component) * 4);
    }

    // DECODE_DC( ) of table 49.
    private int ReadDcValue(JpegXrBitReader reader, int bits, int chroma, bool present)
    {
        int value = present ? JpegXrBlockCodes.ReadLevel(reader, _dcLevels[chroma]) - 1 : 0;
        value = (value << bits) | (int)reader.Read(bits);
        return value != 0 && reader.ReadFlag() ? -value : value;
    }

    // Tables 128 to 130.
    private void PredictDc(Span<int> values, in JpegXrMacroblock at)
    {
        int width = _components * PredictedCoefficients;
        Span<int> above = _predicted.AsSpan(at.Column * width, width);
        Span<int> left = at.IsLeftEdge ? default : _predicted.AsSpan((at.Column - 1) * width, width);
        int mode = (at.IsLeftEdge, at.IsTopEdge) switch
        {
            (true, true) => 3,
            (true, false) => 1,
            (false, true) => 0,
            _ => ChooseDcMode(above, left),
        };
        _dcModes[at.Index] = (byte)mode;
        for (int i = 0; i < _components; i++)
        {
            int place = i * PredictedCoefficients;
            values[i] += mode switch
            {
                0 => left[place],
                1 => above[place],
                2 => (above[place] + left[place] + (i > 0 && _header.HalfWidthChroma ? 1 : 0)) >> 1,
                _ => 0,
            };
            _dcAboveLeft[i] = above[place];
            above[place] = values[i];
        }
    }

    private int ChooseDcMode(ReadOnlySpan<int> above, ReadOnlySpan<int> left)
    {
        long horizontal = Distance(_dcAboveLeft[0], left[0]);
        long vertical = Distance(_dcAboveLeft[0], above[0]);
        if (_color is not (JpegXrColor.Luma or JpegXrColor.Components))
        {
            int scale = _color switch { JpegXrColor.Yuv420 => 8, JpegXrColor.Yuv422 => 4, _ => 2 };
            const int U = PredictedCoefficients;
            const int V = PredictedCoefficients * 2;
            horizontal = (horizontal * scale) + Distance(_dcAboveLeft[1], left[U]) + Distance(_dcAboveLeft[2], left[V]);
            vertical = (vertical * scale) + Distance(_dcAboveLeft[1], above[U]) + Distance(_dcAboveLeft[2], above[V]);
        }

        return horizontal * 4 < vertical ? 1 : vertical * 4 < horizontal ? 0 : 2;

        static long Distance(int first, int second)
        {
            return Math.Abs((long)first - second);
        }
    }

    // CBPLP of table 53.
    private uint ReadLowpassPattern(JpegXrBitReader reader, int groups)
    {
        if (_color is not (JpegXrColor.Yuv420 or JpegXrColor.Yuv422 or JpegXrColor.Yuv444))
        {
            uint flags = 0;
            for (int i = 0; i < groups; i++)
            {
                flags |= reader.Read(1) << i;
            }

            return flags;
        }

        int max = (groups * 4) - 5;
        int pattern;
        if (_countZero <= 0 || _countMax < 0)
        {
            pattern = (_color == JpegXrColor.Yuv444 ? _codes.LowpassPattern444 : _codes.LowpassPattern42X).Read(reader);
            pattern = _countMax < _countZero ? max - pattern : pattern;
        }
        else
        {
            pattern = (int)reader.Read(groups);
        }

        _countZero = Math.Clamp(_countZero + (pattern == 0 ? -3 : 1), -8, 7);
        _countMax = Math.Clamp(_countMax + (pattern == max ? -3 : 1), -8, 7);
        return (uint)pattern;
    }

    private int ReadLowpassBlock(JpegXrBitReader reader, int component, Span<int> values)
    {
        Span<int> runs = stackalloc int[JpegXrBlockCodes.MaxCoefficients];
        Span<int> levels = stackalloc int[JpegXrBlockCodes.MaxCoefficients];
        int count = _lowpassCodes.ReadBlock(reader, component == 0 ? 0 : 1, 1, runs, levels);
        int place = 1;
        for (int k = 0; k < count; k++)
        {
            place += runs[k];
            if (place > 15)
            {
                IsCorrupt = true;
                return count;
            }

            values[_lowpassScan.Next(place)] = levels[k];
            place++;
        }

        return count;
    }

    // The U and V values of YUV420 and YUV422 follow each other in one block.
    private int ReadJointLowpass(JpegXrBitReader reader, Span<int> values)
    {
        ReadOnlySpan<byte> remap = [4, 1, 2, 3, 5, 6, 7];
        Span<int> runs = stackalloc int[JpegXrBlockCodes.MaxCoefficients];
        Span<int> levels = stackalloc int[JpegXrBlockCodes.MaxCoefficients];
        bool quarter = _color == JpegXrColor.Yuv420;
        int length = quarter ? 6 : 14;
        int count = _lowpassCodes.ReadBlock(reader, 1, quarter ? 10 : 2, runs, levels);
        int place = 0;
        for (int k = 0; k < count; k++)
        {
            place += runs[k];
            if (place >= length)
            {
                IsCorrupt = true;
                return count;
            }

            int target = remap[(place >> 1) + (quarter ? 1 : 0)];
            values[(((place & 1) + 1) * 16) + TransposeHalf(target)] = levels[k];
            place++;
        }

        return count;
    }

    // Tables 132 to 134.
    private void PredictLowpass(Span<int> values, in JpegXrMacroblock at)
    {
        int width = _components * PredictedCoefficients;
        int dcMode = _dcModes[at.Index];
        byte set = _lowpassSets[at.Index];
        int mode = dcMode switch
        {
            0 when set == _lowpassSets[at.Index - 1] => 0,
            1 when set == _lowpassSets[at.Index - _columns] => 1,
            _ => 2,
        };
        Span<int> above = _predicted.AsSpan(at.Column * width, width);
        ReadOnlySpan<int> source = mode == 0 ? _predicted.AsSpan((at.Column - 1) * width, width) : above;
        for (int i = 0; i < _components; i++)
        {
            Span<int> block = values.Slice(i * 16, 16);
            ReadOnlySpan<int> from = source.Slice(i * PredictedCoefficients, PredictedCoefficients);
            Span<int> kept = above.Slice(i * PredictedCoefficients, PredictedCoefficients);
            if (i == 0 || !_header.HalfWidthChroma)
            {
                if (mode == 0)
                {
                    block[4] += from[4];
                    block[8] += from[5];
                    block[12] += from[6];
                }
                else if (mode == 1)
                {
                    block[1] += from[1];
                    block[2] += from[2];
                    block[3] += from[3];
                }

                block[1..5].CopyTo(kept[1..]);
                kept[5] = block[8];
                kept[6] = block[12];
                continue;
            }

            if (_color == JpegXrColor.Yuv420)
            {
                if (mode < 2)
                {
                    int place = mode == 0 ? 2 : 1;
                    block[place] += from[place];
                }
            }
            else
            {
                if (mode == 0)
                {
                    block[4] += from[4];
                    block[2] += from[2];
                    block[6] += from[6];
                }
                else if (mode == 1)
                {
                    block[4] += from[4];
                    block[1] += from[5];
                }

                if (dcMode == 1)
                {
                    block[5] += block[1];
                }
            }

            block[1..PredictedCoefficients].CopyTo(kept[1..]);
        }
    }

    // Table 135.
    private int ChooseHighpassMode(ReadOnlySpan<int> values)
    {
        long horizontal = Sum(values, 1, 2, 3);
        long vertical = Sum(values, 4, 8, 12);
        if (_color is not (JpegXrColor.Luma or JpegXrColor.Components))
        {
            for (int i = 1; i <= 2; i++)
            {
                ReadOnlySpan<int> block = values.Slice(i * 16, 16);
                horizontal += Math.Abs((long)block[1]);
                switch (_color)
                {
                    case JpegXrColor.Yuv420:
                        vertical += Math.Abs((long)block[2]);
                        break;
                    case JpegXrColor.Yuv422:
                        vertical += Math.Abs((long)block[2]) + Math.Abs((long)block[6]);
                        horizontal += Math.Abs((long)block[5]);
                        break;
                    default:
                        vertical += Math.Abs((long)block[4]);
                        break;
                }
            }
        }

        return horizontal * 4 < vertical ? 0 : vertical * 4 < horizontal ? 1 : 2;

        static long Sum(ReadOnlySpan<int> block, int a, int b, int c)
        {
            return Math.Abs((long)block[a]) + Math.Abs((long)block[b]) + Math.Abs((long)block[c]);
        }
    }

    private int ReadHighpassBlock(JpegXrBitReader reader, int chroma, JpegXrScan scan, Span<int> samples, int stride, int bits)
    {
        Span<int> runs = stackalloc int[JpegXrBlockCodes.MaxCoefficients];
        Span<int> levels = stackalloc int[JpegXrBlockCodes.MaxCoefficients];
        int count = _highpassCodes.ReadBlock(reader, chroma, 1, runs, levels);
        int place = 1;
        for (int k = 0; k < count; k++)
        {
            place += runs[k];
            if (place > 15)
            {
                IsCorrupt = true;
                return count;
            }

            int target = scan.Next(place);
            samples[((target >> 2) * stride) + (target & 3)] = levels[k] << bits;
            place++;
        }

        return count;
    }

    // MB_CBPHP( ) of table 57: which blocks have highpass coefficients.
    private void ReadPatterns(JpegXrBitReader reader, in JpegXrMacroblock at)
    {
        ReadOnlySpan<byte> bitCounts = [0, 2, 1, 2, 2, 0];
        ReadOnlySpan<byte> offsets = [0, 4, 2, 8, 12, 1];
        ReadOnlySpan<byte> patterns = [0, 15, 3, 12, 1, 2, 4, 8, 5, 6, 9, 10, 7, 11, 13, 14];
        ReadOnlySpan<byte> shifts = [0, 1, 4, 5];
        Span<int> differences = stackalloc int[JpegXrPlaneHeader.MaxComponents];
        differences.Clear();
        int coded = _color is JpegXrColor.Cmyk or JpegXrColor.Components ? _components : 1;
        for (int i = 0; i < coded; i++)
        {
            int groups = RefinePattern(reader, _groupCount.Read(reader));
            for (int group = 0; group < 4; group++)
            {
                if (((groups >> group) & 1) == 0)
                {
                    continue;
                }

                int value = _blockCount.Read(reader) + 1;
                int chroma = 0;
                if (value >= 6)
                {
                    chroma = _codes.Ternary.Read(reader) + 1;
                    value += value >= 9 ? _codes.Ternary.Read(reader) : 0;
                    value -= 6;
                }

                int blocks = patterns[offsets[value] + (int)reader.Read(bitCounts[value])];
                differences[i] |= blocks << (group * 4);
                for (int k = 0; k < 2; k++)
                {
                    if (((chroma >> k) & 1) == 0)
                    {
                        continue;
                    }

                    differences[k + 1] |= _color switch
                    {
                        JpegXrColor.Yuv444 => RefinePattern(reader, _codes.ChromaBlockCount.Read(reader) + 1) << (group * 4),
                        JpegXrColor.Yuv422 => shifts[_codes.Ternary.Read(reader) + 1] << shifts[group],
                        _ => 1 << group,
                    };
                }
            }
        }

        for (int i = 0; i < _components; i++)
        {
            int place = (at.Column * _components) + i;
            int blocks = BlockColumns(i) * BlockRows(i);
            int neighbour = 1;
            if (!at.IsLeftEdge)
            {
                neighbour = _patterns[place - _components] >> (blocks == 16 ? 5 : 1);
            }
            else if (!at.IsTopEdge)
            {
                neighbour = _patterns[place] >> (blocks switch { 16 => 10, 8 => 6, _ => 2 });
            }

            _patterns[place] = (ushort)PredictPattern(differences[i], i == 0 ? 0 : 1, blocks, neighbour & 1);
        }
    }

    // REFINE_CBPHP( ) of table 58.
    private int RefinePattern(JpegXrBitReader reader, int count)
    {
        ReadOnlySpan<byte> pairs = [3, 5, 6, 9, 10, 12];
        return count switch
        {
            1 => 1 << (int)reader.Read(2),
            2 => pairs[_codes.PairPattern.Read(reader)],
            3 => 15 ^ (1 << (int)reader.Read(2)),
            4 => 15,
            _ => 0,
        };
    }

    // Tables 66 to 68 and 106.
    private int PredictPattern(int pattern, int index, int blocks, int neighbour)
    {
        if (_patternState[index] == 0)
        {
            pattern ^= neighbour;
            if (blocks == 8)
            {
                pattern ^= (pattern & 0x01) << 1;
                pattern ^= (pattern & 0x03) << 2;
                pattern ^= (pattern & 0x0C) << 2;
                pattern ^= (pattern & 0x30) << 2;
            }
            else
            {
                pattern ^= 0x02 & (pattern << 1);
                if (blocks == 4)
                {
                    pattern ^= (pattern & 0x03) << 2;
                }
                else
                {
                    pattern ^= 0x10 & (pattern << 3);
                    pattern ^= 0x20 & (pattern << 1);
                    pattern ^= (pattern & 0x33) << 2;
                    pattern ^= (pattern & 0xCC) << 6;
                    pattern ^= (pattern & 0x3300) << 2;
                }
            }
        }
        else if (_patternState[index] == 2)
        {
            pattern ^= (1 << blocks) - 1;
        }

        int ones = BitOperations.PopCount((uint)pattern) * (16 / blocks);
        _patternOnes[index] = Math.Clamp(_patternOnes[index] + ones - 3, -16, 15);
        _patternZeros[index] = Math.Clamp(_patternZeros[index] + 13 - ones, -16, 15);
        _patternState[index] = _patternOnes[index] < 0
            ? _patternOnes[index] < _patternZeros[index] ? 1 : 2
            : _patternZeros[index] < 0 ? 2 : 0;
        return pattern;
    }
}

/// <summary>Where a macroblock is and which steps of the adaptation it takes.</summary>
/// <param name="Column">The column in the image.</param>
/// <param name="Row">The row in the image.</param>
/// <param name="Index">The place in arrays of one entry for each macroblock.</param>
/// <param name="IsLeftEdge">Whether the macroblock is in the first column of its tile.</param>
/// <param name="IsTopEdge">Whether the macroblock is in the first row of its tile.</param>
/// <param name="StartsTotals">Whether the totals of the scanning orders start again.</param>
/// <param name="Adapts">Whether the code tables are chosen again after the macroblock.</param>
internal readonly record struct JpegXrMacroblock(int Column, int Row, int Index, bool IsLeftEdge, bool IsTopEdge, bool StartsTotals, bool Adapts);

/// <summary>The codes for the runs and levels of the blocks of one band (ITU-T T.832 clauses 8.7.13 and 8.7.18.5 to 8.7.18.8).</summary>
/// <param name="codes">The code tables.</param>
internal sealed partial class JpegXrBlockCodes(JpegXrCodes codes)
{
    internal const int MaxCoefficients = 16;

    private readonly JpegXrAdaptiveCode[] _first = [new(codes.FirstIndex, codes.FirstIndexDelta), new(codes.FirstIndex, codes.FirstIndexDelta)];

    // Two contexts for the first component and two for the others.
    private readonly JpegXrAdaptiveCode[] _next =
    [
        new(codes.Index, codes.IndexDelta), new(codes.Index, codes.IndexDelta),
        new(codes.Index, codes.IndexDelta), new(codes.Index, codes.IndexDelta),
    ];

    private readonly JpegXrAdaptiveCode[] _levels = [new(codes.AbsLevel, codes.AbsLevelDelta), new(codes.AbsLevel, codes.AbsLevelDelta)];

    /// <summary>DECODE_ABS_LEVEL( ) of table 50.</summary>
    internal static int ReadLevel(JpegXrBitReader reader, JpegXrAdaptiveCode code)
    {
        ReadOnlySpan<byte> starts = [2, 3, 4, 6, 10, 14];
        ReadOnlySpan<byte> bits = [0, 0, 1, 2, 2, 2];
        int index = code.Read(reader);
        if (index < 6)
        {
            return starts[index] + (int)reader.Read(bits[index]);
        }

        int count = (int)reader.Read(4) + 4;
        if (count == 19)
        {
            count += (int)reader.Read(2);
            if (count == 22)
            {
                count += (int)reader.Read(3);
            }
        }

        return 2 + (1 << count) + (int)reader.Read(count);
    }

    internal void Reset()
    {
        foreach (JpegXrAdaptiveCode[] group in (ReadOnlySpan<JpegXrAdaptiveCode[]>)[_first, _next, _levels])
        {
            foreach (JpegXrAdaptiveCode code in group)
            {
                code.Reset();
            }
        }
    }

    internal void Adapt()
    {
        foreach (JpegXrAdaptiveCode[] group in (ReadOnlySpan<JpegXrAdaptiveCode[]>)[_first, _next, _levels])
        {
            foreach (JpegXrAdaptiveCode code in group)
            {
                code.Adapt();
            }
        }
    }

    /// <summary>DECODE_BLOCK( ) of table 72: the coefficients that are not zero, each with the zeros before it.</summary>
    /// <param name="reader">The data.</param>
    /// <param name="chroma">0 for the first component, 1 for the others.</param>
    /// <param name="location">The place where the block starts, out of 16.</param>
    /// <param name="runs">Takes the zeros before each coefficient.</param>
    /// <param name="levels">Takes the coefficients.</param>
    /// <returns>The number of coefficients. In damaged data the places can go beyond the block, which the caller checks.</returns>
    internal int ReadBlock(JpegXrBitReader reader, int chroma, int location, Span<int> runs, Span<int> levels)
    {
        int index = _first[chroma].Read(reader);
        bool negative = reader.ReadFlag();
        bool direct = (index & 1) != 0;
        int next = index >> 2;
        int context = (index & 1) & next;
        int level = (index & 2) != 0 ? ReadLevel(reader, _levels[context]) : 1;
        levels[0] = negative ? -level : level;
        runs[0] = direct ? 0 : ReadRun(reader, 15 - location);
        location += runs[0] + 1;
        int count = 1;
        while (next != 0 && count < MaxCoefficients)
        {
            runs[count] = (next & 1) != 0 ? 0 : ReadRun(reader, 15 - location);
            location += runs[count] + 1;
            index = location switch
            {
                < 15 => _next[(chroma * 2) + context].Read(reader),
                15 => codes.IndexAtEnd.Read(reader),
                _ => (int)reader.Read(1),
            };
            next = index >> 1;
            context &= next;
            negative = reader.ReadFlag();
            level = (index & 1) != 0 ? ReadLevel(reader, _levels[context]) : 1;
            levels[count] = negative ? -level : level;
            count++;
        }

        return count;
    }

    // DECODE_RUN( ) of table 73. A longest run below 1 comes from damaged data only; the place then ends beyond the block.
    private int ReadRun(JpegXrBitReader reader, int longest)
    {
        ReadOnlySpan<byte> starts = [1, 2, 3, 5, 7, 1, 2, 3, 5, 7, 1, 2, 3, 4, 5];
        ReadOnlySpan<byte> bits = [0, 0, 1, 1, 3, 0, 0, 1, 1, 2, 0, 0, 0, 0, 1];
        if (longest < 2)
        {
            return 1;
        }

        if (longest < 5)
        {
            return codes.ShortRun[longest - 2].Read(reader) + 1;
        }

        int index = codes.RunIndex.Read(reader) + (longest switch { < 7 => 10, < 11 => 5, _ => 0 });
        return starts[index] + (int)reader.Read(bits[index]);
    }
}
