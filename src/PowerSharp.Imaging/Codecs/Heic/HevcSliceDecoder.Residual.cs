// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Codecs.IsoBmff;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <content>The transform blocks: quantization parameters, coefficients, residual samples and the samples that come of them.</content>
internal sealed partial class HevcSliceDecoder
{
    private const int MaxTransformSamples = 32 * 32;
    private const int MaxPrefix = 32;

    private readonly int[] _residual = new int[MaxTransformSamples];
    private readonly int[] _lumaResidual = new int[MaxTransformSamples];
    private readonly int[] _scratch = new int[MaxTransformSamples];
    private readonly HevcScalingLists? _scalingLists;
    private readonly int _quantizerGroupMask;
    private readonly int _chromaOffsetMask;
    private int _predictedQuantizer;
    private int _quantizerDelta;
    private bool _quantizerDeltaCoded;
    private int _quantizer;
    private int _lastQuantizer;
    private bool _chromaOffsetCoded;
    private int _cbUnitOffset;
    private int _crUnitOffset;
    private int _cbQuantizer;
    private int _crQuantizer;

    // The prediction of clause 8.6.1. The blocks beside the group count only inside the same coding tree block.
    private void StartQuantizerGroup(int x, int y)
    {
        int shift = _sequence.Log2MinCodingBlock;
        int at = ((y >> shift) * _frame.CodingBlockStride) + (x >> shift);
        int left = (x & _treeMask) != 0 ? _frame.Quantizers[at - 1] : _lastQuantizer;
        int above = (y & _treeMask) != 0 ? _frame.Quantizers[at - _frame.CodingBlockStride] : _lastQuantizer;
        _predictedQuantizer = (left + above + 1) >> 1;
        _quantizerDelta = 0;
        _quantizerDeltaCoded = false;
    }

    private void SetQuantizer()
    {
        int offset = 6 * (_sequence.LumaDepth - 8);
        _quantizer = ((_predictedQuantizer + _quantizerDelta + 52 + (2 * offset)) % (52 + offset)) - offset;
        SetChromaQuantizers();
    }

    private void SetChromaQuantizers()
    {
        int format = _sequence.ChromaFormat;
        if (format == 0)
        {
            return;
        }

        int offset = 6 * (_sequence.ChromaDepth - 8);
        int cb = Math.Clamp(_quantizer + _picture.CbOffset + _slice.CbOffset + _cbUnitOffset, -offset, 57);
        int cr = Math.Clamp(_quantizer + _picture.CrOffset + _slice.CrOffset + _crUnitOffset, -offset, 57);
        _cbQuantizer = HevcTables.GetChromaParameter(cb, format) + offset;
        _crQuantizer = HevcTables.GetChromaParameter(cr, format) + offset;
    }

    // delta_qp( ) of clause 7.3.8.14.
    private void DecodeQuantizerDelta()
    {
        if (!_picture.QuantizerDelta || _quantizerDeltaCoded)
        {
            return;
        }

        _quantizerDeltaCoded = true;
        int value = 0;
        while (value < 5 && _decoder.DecodeBin(HevcContext.QuantizerDelta + (value == 0 ? 0 : 1)) != 0)
        {
            value++;
        }

        if (value == 5)
        {
            int bits = 0;
            while (_decoder.DecodeBypass() != 0)
            {
                value += 1 << bits;
                if (++bits > 7)
                {
                    _damaged = true;
                    return;
                }
            }

            value += (int)_decoder.DecodeBypass(bits);
        }

        if (value != 0)
        {
            bool negative = _decoder.DecodeBypass() != 0;
            int half = 3 * (_sequence.LumaDepth - 8);
            if (value > (negative ? 26 : 25) + half)
            {
                _damaged = true;
                return;
            }

            _quantizerDelta = negative ? -value : value;
        }

        SetQuantizer();
    }

    // chroma_qp_offset( ) of clause 7.3.8.15.
    private void DecodeChromaOffset()
    {
        if (!_slice.ChromaOffsets || _chromaOffsetCoded)
        {
            return;
        }

        _chromaOffsetCoded = true;
        _cbUnitOffset = 0;
        _crUnitOffset = 0;
        if (_decoder.DecodeBin(HevcContext.ChromaOffsetFlag) != 0)
        {
            int index = 0;
            while (index < _picture.CbOffsets.Length - 1 && _decoder.DecodeBin(HevcContext.ChromaOffsetIndex) != 0)
            {
                index++;
            }

            _cbUnitOffset = _picture.CbOffsets[index];
            _crUnitOffset = _picture.CrOffsets[index];
        }

        SetChromaQuantizers();
    }

    // Clause 8.4.4.1 for one transform block. The place counts in samples of the component.
    private void ReconstructBlock(int component, int x, int y, int log2Size, int mode, bool coded, int scale)
    {
        HeifPlane plane = _frame.Planes[component];
        Span<ushort> target = plane.Samples.AsSpan((y * plane.Stride) + x);
        int depth = component == 0 ? _sequence.LumaDepth : _sequence.ChromaDepth;
        GatherBorder(plane, component, x, y, 1 << log2Size, depth);
        _predictor.Predict(
            target,
            plane.Stride,
            log2Size,
            mode,
            depth,
            smooth: !_sequence.SmoothingDisabled && (component == 0 || _sequence.ChromaFormat == 3),
            strong: _sequence.StrongSmoothing && component == 0,
            filterEdges: component == 0 && !_sequence.BoundaryFilterDisabled && (mode == HevcIntraPredictor.Average || !(_sequence.ImplicitResidualDpcm && _bypass)));

        int count = 1 << (2 * log2Size);
        Span<int> residual = _residual.AsSpan(0, count);
        if (coded)
        {
            residual.Clear();
            DecodeResidual(component, log2Size, mode, depth, residual);
            if (component == 0 && _picture.CrossComponentPrediction)
            {
                residual.CopyTo(_lumaResidual);
            }
        }
        else if (scale == 0)
        {
            return;
        }
        else
        {
            residual.Clear();
        }

        if (scale != 0)
        {
            // Clause 8.6.6.
            for (int i = 0; i < residual.Length; i++)
            {
                residual[i] += (scale * ((_lumaResidual[i] << _sequence.ChromaDepth) >> _sequence.LumaDepth)) >> 3;
            }
        }

        Add(target, plane.Stride, residual, 1 << log2Size, (1 << depth) - 1);
    }

    private static void Add(Span<ushort> target, int stride, ReadOnlySpan<int> residual, int size, int peak)
    {
        for (int y = 0; y < size; y++)
        {
            Span<ushort> row = target.Slice(y * stride, size);
            ReadOnlySpan<int> values = residual.Slice(y * size, size);
            for (int x = 0; x < row.Length; x++)
            {
                row[x] = (ushort)Math.Clamp(row[x] + values[x], 0, peak);
            }
        }
    }

    // The samples around a block (clauses 8.4.4.2.1 and 8.4.4.2.2). They come in groups of four, the least size of a block.
    private void GatherBorder(HeifPlane plane, int component, int x, int y, int size, int depth)
    {
        int shiftX = component == 0 ? 0 : _sequence.ChromaShiftX;
        int shiftY = component == 0 ? 0 : _sequence.ChromaShiftY;
        Span<ushort> border = _predictor.Border[..((4 * size) + 1)];
        ReadOnlySpan<ushort> samples = plane.Samples;
        int stride = plane.Stride;
        int lumaX = x << shiftX;
        int lumaY = y << shiftY;
        int turn = GetTurn(lumaX, lumaY);
        int corner = 2 * size;
        bool any = false;
        for (int row = (2 * size) - 4; row >= 0; row -= 4)
        {
            int at = corner - row - 4;
            if (IsAvailable(turn, lumaX - 1, lumaY + (row << shiftY)))
            {
                int from = ((y + row + 3) * stride) + x - 1;
                border[at] = samples[from];
                border[at + 1] = samples[from - stride];
                border[at + 2] = samples[from - (2 * stride)];
                border[at + 3] = samples[from - (3 * stride)];
                Reach(border, at, ref any);
            }
            else if (any)
            {
                border.Slice(at, 4).Fill(border[at - 1]);
            }
        }

        if (IsAvailable(turn, lumaX - 1, lumaY - 1))
        {
            border[corner] = samples[((y - 1) * stride) + x - 1];
            Reach(border, corner, ref any);
        }
        else if (any)
        {
            border[corner] = border[corner - 1];
        }

        for (int column = 0; column < 2 * size; column += 4)
        {
            int at = corner + 1 + column;
            if (IsAvailable(turn, lumaX + (column << shiftX), lumaY - 1))
            {
                samples.Slice(((y - 1) * stride) + x + column, 4).CopyTo(border[at..]);
                Reach(border, at, ref any);
            }
            else if (any)
            {
                border.Slice(at, 4).Fill(border[at - 1]);
            }
        }

        if (!any)
        {
            border.Fill((ushort)(1 << (depth - 1)));
        }
    }

    // The first samples that exist also stand for all before them.
    private static void Reach(Span<ushort> border, int at, ref bool any)
    {
        if (!any)
        {
            border[..at].Fill(border[at]);
            any = true;
        }
    }

    // The turn of a 4x4 block inside its coding tree block.
    private int GetTurn(int x, int y)
    {
        return Interleave((x & _treeMask) >> 2) | (Interleave((y & _treeMask) >> 2) << 1);
    }

    private static int Interleave(int value)
    {
        return (value & 1) | ((value & 2) << 1) | ((value & 4) << 2) | ((value & 8) << 3);
    }

    // Clause 6.4.1 for the current block and a place at its left or above it.
    private bool IsAvailable(int turn, int x, int y)
    {
        if (x < 0 || y < 0 || x >= _sequence.Width || y >= _sequence.Height)
        {
            return false;
        }

        int column = x < _treeX ? -1 : x > _treeX + _treeMask ? 1 : 0;
        if (y < _treeY)
        {
            return column < 0 ? _aboveLeftAvailable : column > 0 ? _aboveRightAvailable : _aboveAvailable;
        }

        return y <= _treeY + _treeMask && column <= 0 && (column < 0 ? _leftAvailable : GetTurn(x, y) < turn);
    }

    // residual_coding( ) of clause 7.3.8.11, then the clauses 8.6.2 to 8.6.5.
    private void DecodeResidual(int component, int log2Size, int mode, int depth, Span<int> block)
    {
        bool skip = _picture.TransformSkip && !_bypass && log2Size <= _picture.Log2MaxTransformSkip
            && _decoder.DecodeBin(HevcContext.TransformSkip + (component == 0 ? 0 : 1)) != 0;
        int scan = HevcScan.Diagonal;
        if (log2Size == 2 || (log2Size == 3 && (component == 0 || _sequence.ChromaFormat == 3)))
        {
            scan = mode is >= 6 and <= 14 ? HevcScan.Vertical : mode is >= 22 and <= 30 ? HevcScan.Horizontal : HevcScan.Diagonal;
        }

        int prefixX = DecodeLastPrefix(HevcContext.LastX, component, log2Size);
        int prefixY = DecodeLastPrefix(HevcContext.LastY, component, log2Size);
        int lastX = DecodeLastSuffix(prefixX);
        int lastY = DecodeLastSuffix(prefixY);
        if (scan == HevcScan.Vertical)
        {
            (lastX, lastY) = (lastY, lastX);
        }

        bool direct = _sequence.ImplicitResidualDpcm && (skip || _bypass) && mode is HevcIntraPredictor.Horizontal or HevcIntraPredictor.Vertical;
        var scaler = new Scaler(this, component, log2Size, skip, depth);
        (int columns, int rows) = DecodeCoefficients(component, log2Size, scan, lastX, lastY, skip, hideSigns: _picture.SignHiding && !_bypass && !(direct && skip), scaler, block);
        if (!skip && !_bypass)
        {
            HevcInverseTransform.Transform(block, log2Size, columns, rows, sine: component == 0 && log2Size == 2, depth, _scratch);
            return;
        }

        if (_sequence.TransformSkipRotation && log2Size == 2)
        {
            block.Reverse();
        }

        if (skip)
        {
            int up = 5 + log2Size;
            int down = 20 - depth;
            for (int i = 0; i < block.Length; i++)
            {
                block[i] = ((block[i] << up) + (1 << (down - 1))) >> down;
            }
        }

        if (direct)
        {
            Accumulate(block, 1 << log2Size, mode == HevcIntraPredictor.Horizontal ? 1 : 1 << log2Size);
        }
    }

    // Clause 8.6.5: each value adds to the one before it in its row or in its column.
    private static void Accumulate(Span<int> block, int size, int distance)
    {
        for (int i = distance; i < block.Length; i++)
        {
            if (distance != 1 || (i & (size - 1)) != 0)
            {
                block[i] += block[i - distance];
            }
        }
    }

    private int DecodeLastPrefix(int context, int component, int log2Size)
    {
        int offset = component == 0 ? (3 * (log2Size - 2)) + ((log2Size - 1) >> 2) : 15;
        int shift = component == 0 ? (log2Size + 1) >> 2 : log2Size - 2;
        int most = (log2Size << 1) - 1;
        int value = 0;
        while (value < most && _decoder.DecodeBin(context + offset + (value >> shift)) != 0)
        {
            value++;
        }

        return value;
    }

    private int DecodeLastSuffix(int prefix)
    {
        if (prefix <= 3)
        {
            return prefix;
        }

        int bits = (prefix >> 1) - 1;
        return ((2 + (prefix & 1)) << bits) + (int)_decoder.DecodeBypass(bits);
    }

    private (int Columns, int Rows) DecodeCoefficients(
        int component,
        int log2Size,
        int scan,
        int lastX,
        int lastY,
        bool skip,
        bool hideSigns,
        in Scaler scaler,
        Span<int> block)
    {
        ReadOnlySpan<byte> groups = HevcScan.GetOrder(log2Size - 2, scan);
        ReadOnlySpan<byte> places = HevcScan.GetOrder(2, scan);
        int lastGroup = groups.IndexOf((byte)(((lastY >> 2) << 4) | (lastX >> 2)));
        int lastPlace = places.IndexOf((byte)(((lastY & 3) << 4) | (lastX & 3)));
        bool chroma = component != 0;
        bool single = _sequence.TransformSkipContext && (skip || _bypass);
        int lastColumn = (1 << (log2Size - 2)) - 1;
        ulong codedGroups = 0;
        int columns = 0;
        int rows = 0;
        int greater = 1;
        Span<byte> found = stackalloc byte[16];
        for (int group = lastGroup; group >= 0; group--)
        {
            int groupX = groups[group] & 15;
            int groupY = groups[group] >> 4;
            int bit = (groupY * 8) + groupX;
            int right = groupX < lastColumn ? (int)(codedGroups >> (bit + 1)) & 1 : 0;
            int below = groupY < lastColumn ? (int)(codedGroups >> (bit + 8)) & 1 : 0;
            bool inferred = group < lastGroup && group > 0;
            if (inferred && _decoder.DecodeBin(HevcContext.CodedSubBlock + (chroma ? 2 : 0) + (right | below)) == 0)
            {
                continue;
            }

            codedGroups |= 1UL << bit;
            int count = 0;
            int next = 15;
            if (group == lastGroup)
            {
                found[count++] = (byte)lastPlace;
                next = lastPlace - 1;
            }

            count = DecodeSignificance(log2Size, scan, chroma, single, group, right | (below << 1), (groupX | groupY) != 0, inferred, next, places, found, count);
            if (count == 0)
            {
                continue;
            }

            columns = Math.Max(columns, (groupX * 4) + 4);
            rows = Math.Max(rows, (groupY * 4) + 4);
            DecodeLevels(component, group, skip, hideSigns, found[..count], ref greater, places, (groupX * 4) + (groupY << (log2Size + 2)), log2Size, scaler, block);
        }

        // The first group always counts, but a block of only the first coefficient is worth its own way.
        return lastX == 0 && lastY == 0 ? (1, 1) : (Math.Max(columns, 4), Math.Max(rows, 4));
    }

    // The flags sig_coeff_flag of a sub-block with the contexts of clause 9.3.4.2.5. It gives the number of places in "found".
    private int DecodeSignificance(
        int log2Size,
        int scan,
        bool chroma,
        bool single,
        int group,
        int pattern,
        bool behindFirst,
        bool inferred,
        int next,
        ReadOnlySpan<byte> places,
        Span<byte> found,
        int count)
    {
        int start = HevcContext.Significant + (chroma ? 27 : 0);
        ReadOnlySpan<byte> table = log2Size == 2 ? HevcTables.SmallBlockContext : HevcTables.SubBlockContext.Slice(pattern * 16, 16);
        int offset = start;
        if (log2Size == 3)
        {
            offset += chroma || scan == HevcScan.Diagonal ? 9 : 15;
        }
        else if (log2Size > 3)
        {
            offset += chroma ? 12 : 21;
        }

        if (log2Size > 2 && !chroma && behindFirst)
        {
            offset += 3;
        }

        int fixedContext = HevcContext.Significant + (chroma ? 43 : 42);
        for (int n = next; n > 0; n--)
        {
            int place = places[n];
            int context = single ? fixedContext : offset + table[((place >> 4) * 4) + (place & 15)];
            if (_decoder.DecodeBin(context) != 0)
            {
                found[count++] = (byte)n;
                inferred = false;
            }
        }

        if (next >= 0)
        {
            int context = single ? fixedContext : group == 0 ? start : offset + table[0];
            if (inferred || _decoder.DecodeBin(context) != 0)
            {
                found[count++] = 0;
            }
        }

        return count;
    }

    private void DecodeLevels(
        int component,
        int group,
        bool skip,
        bool hideSigns,
        ReadOnlySpan<byte> found,
        ref int greater,
        ReadOnlySpan<byte> places,
        int origin,
        int log2Size,
        in Scaler scaler,
        Span<int> block)
    {
        int contextSet = (group == 0 || component != 0 ? 0 : 2) + (greater == 0 ? 1 : 0);
        int greaterContext = HevcContext.Greater1 + (component != 0 ? 16 : 0) + (contextSet * 4);
        greater = 1;
        int flagged = Math.Min(found.Length, 8);
        int flags = 0;
        int firstGreater = -1;
        for (int i = 0; i < flagged; i++)
        {
            if (_decoder.DecodeBin(greaterContext + Math.Min(greater, 3)) != 0)
            {
                flags |= 1 << i;
                greater = 0;
                firstGreater = firstGreater < 0 ? i : firstGreater;
            }
            else if (greater > 0)
            {
                greater++;
            }
        }

        int two = firstGreater >= 0 ? _decoder.DecodeBin(HevcContext.Greater2 + (component != 0 ? 4 : 0) + contextSet) : 0;
        bool hidden = hideSigns && found[0] - found[^1] > 3;
        int signCount = found.Length - (hidden ? 1 : 0);
        uint signs = _decoder.DecodeBypass(signCount) << (32 - signCount);
        int statistics = (component == 0 ? 2 : 0) + (skip || _bypass ? 1 : 0);
        int rice = _sequence.PersistentRice ? _decoder.RiceStatistics[statistics] / 4 : 0;
        bool firstRemaining = true;
        int sum = 0;
        for (int i = 0; i < found.Length; i++)
        {
            int level = i < 8 ? 1 + ((flags >> i) & 1) + (i == firstGreater ? two : 0) : 1;
            if (level == (i >= 8 ? 1 : i == firstGreater ? 3 : 2))
            {
                int remaining = DecodeRemaining(rice);
                level += remaining;
                if (_sequence.PersistentRice && firstRemaining)
                {
                    UpdateStatistics(ref _decoder.RiceStatistics[statistics], remaining);
                }

                firstRemaining = false;
                if (level > 3 << rice && (rice < 4 || _sequence.PersistentRice))
                {
                    rice++;
                }
            }

            sum += level;
            bool negative = signs >> 31 != 0;
            signs <<= 1;
            if (hidden && i == found.Length - 1)
            {
                negative = (sum & 1) != 0;
            }

            int place = places[found[i]];
            int at = origin + ((place >> 4) << log2Size) + (place & 15);
            block[at] = scaler.Scale(Math.Clamp(negative ? -level : level, short.MinValue, short.MaxValue), at);
        }
    }

    // Equation 9-23.
    private static void UpdateStatistics(ref byte statistics, int remaining)
    {
        if (remaining >= 3 << (statistics / 4))
        {
            statistics++;
        }
        else if (2 * remaining < 1 << (statistics / 4) && statistics > 0)
        {
            statistics--;
        }
    }

    // coeff_abs_level_remaining with the binarization of clause 9.3.3.11. No valid number is greater than 32768.
    private int DecodeRemaining(int rice)
    {
        int prefix = 0;
        while (prefix < MaxPrefix && _decoder.DecodeBypass() != 0)
        {
            prefix++;
        }

        if (prefix <= 3)
        {
            return (prefix << rice) + (int)_decoder.DecodeBypass(rice);
        }

        int bits = prefix - 3 + rice;
        if (bits > 16)
        {
            _damaged = true;
            return 0;
        }

        return (((1 << (prefix - 3)) + 2) << rice) + (int)_decoder.DecodeBypass(bits);
    }

    /// <summary>Clause 8.6.3 for the coefficients of one block.</summary>
    private readonly ref struct Scaler
    {
        private readonly ReadOnlySpan<byte> _factors;
        private readonly long _level;
        private readonly int _shift;

        internal Scaler(HevcSliceDecoder decoder, int component, int log2Size, bool skip, int depth)
        {
            if (decoder._bypass)
            {
                return;
            }

            int quantizer = component switch
            {
                0 => decoder._quantizer + (6 * (decoder._sequence.LumaDepth - 8)),
                1 => decoder._cbQuantizer,
                _ => decoder._crQuantizer,
            };
            _level = (long)HevcTables.LevelScale[quantizer % 6] << (quantizer / 6);
            _shift = depth + log2Size - 5;
            if (decoder._scalingLists is { } lists && !(skip && log2Size > 2))
            {
                _factors = lists.GetFactors(log2Size, component);
            }
            else
            {
                _level *= 16;
            }
        }

        internal int Scale(int level, int at)
        {
            if (_shift == 0)
            {
                return level;
            }

            long scaled = level * _level * (_factors.IsEmpty ? 1 : _factors[at]);
            return (int)Math.Clamp((scaled + (1L << (_shift - 1))) >> _shift, short.MinValue, short.MaxValue);
        }
    }
}
