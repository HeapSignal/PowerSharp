// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging.Codecs.IsoBmff;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>
/// Decodes the coding tree units of slices whose blocks are all predicted from their own picture (clauses 7.3.8, 8.4 and 8.6): it reads
/// the syntax and reconstructs each transform block at once. The loop filters follow when the picture is complete.
/// </summary>
internal sealed partial class HevcSliceDecoder
{
    private const int SavedContexts = HevcContext.Count + 4;
    private const int ChromaModeFromLuma = 4;

    private readonly HevcFrame _frame;
    private readonly HevcSequenceParameters _sequence;
    private readonly HevcPictureParameters _picture;
    private readonly HevcLayout _layout;
    private readonly HevcIntraPredictor _predictor = new();
    private readonly byte[] _wavefrontContexts = new byte[SavedContexts];
    private readonly byte[] _segmentContexts = new byte[SavedContexts];
    private readonly int[] _chromaModes = new int[4];
    private readonly bool[] _chromaFromLuma = new bool[4];
    private readonly int _treeMask;
    private HevcArithmeticDecoder _decoder = new([], 0);
    private HevcSliceHeader _slice = null!;
    private int _sliceIndex = -1;
    private int _nextTurn;
    private bool _damaged;

    // The coding tree block.
    private int _treeX;
    private int _treeY;
    private bool _leftAvailable;
    private bool _aboveAvailable;
    private bool _aboveLeftAvailable;
    private bool _aboveRightAvailable;
    private bool _filterLeft;
    private bool _filterTop;

    // The coding unit.
    private int _unitX;
    private int _unitY;
    private int _unitHalf;
    private bool _unitSplit;
    private bool _bypass;
    private int _maxDepth;

    internal HevcSliceDecoder(HevcFrame frame)
    {
        _frame = frame;
        _sequence = frame.Sequence;
        _picture = frame.Picture;
        _layout = frame.Layout;
        _treeMask = (1 << _sequence.Log2CodingTree) - 1;
        _scalingLists = _sequence.ScalingLists is null ? null : _picture.ScalingLists ?? _sequence.ScalingLists;
        _quantizerGroupMask = (1 << (_sequence.Log2CodingTree - _picture.QuantizerDeltaDepth)) - 1;
        _chromaOffsetMask = (1 << (_sequence.Log2CodingTree - _picture.ChromaOffsetDepth)) - 1;
    }

    /// <summary>Gets a value that tells whether every coding tree block had its turn.</summary>
    internal bool IsComplete => _nextTurn == _layout.Count;

    /// <summary>Decodes a slice segment.</summary>
    /// <param name="payload">The buffer with the RBSP.</param>
    /// <param name="length">The bytes of the RBSP.</param>
    /// <param name="header">Its header.</param>
    /// <param name="cancellationToken">Stops the decoder.</param>
    /// <returns>Whether the segment is decoded up to its end.</returns>
    internal bool Decode(byte[] payload, int length, HevcSliceHeader header, CancellationToken cancellationToken)
    {
        int turn = _layout.ToTileScan[header.SegmentAddress];
        if (turn < _nextTurn || (header.Dependent && (turn != _nextTurn || _damaged)))
        {
            return false;
        }

        if (!header.Dependent)
        {
            _sliceIndex = _frame.Slices.Count;
            _frame.Slices.Add(header);
            _slice = header;
        }

        _damaged = false;
        _decoder = new HevcArithmeticDecoder(payload, length);
        _decoder.Restart(header.ByteLength);
        _cbUnitOffset = 0;
        _crUnitOffset = 0;
        _quantizerDelta = 0;
        bool first = true;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int address = _layout.FromTileScan[turn];
            StartTree(turn, address, first && !header.Dependent, first);
            first = false;
            DecodeTree(address);
            if (_damaged || _decoder.IsPastEnd)
            {
                _frame.SliceOf[address] = -1;
                _damaged = true;
                return false;
            }

            _nextTurn = ++turn;
            if (_picture.WavefrontSync && IsSecondOfTileRow(address))
            {
                _decoder.Save(_wavefrontContexts);
            }

            if (_decoder.DecodeTerminate())
            {
                _decoder.Save(_segmentContexts);
                return !_decoder.IsPastEnd;
            }

            if (turn == _layout.Count)
            {
                _damaged = true;
                return false;
            }

            int next = _layout.FromTileScan[turn];
            if (IsStartOfTile(turn, next) || (_picture.WavefrontSync && IsStartOfTileRow(next)))
            {
                if (!_decoder.DecodeTerminate())
                {
                    _damaged = true;
                    return false;
                }

                _decoder.Restart(_decoder.BytePosition);
            }
        }
    }

    private bool IsStartOfTile(int turn, int address)
    {
        return turn == 0 || _layout.Tile[_layout.FromTileScan[turn - 1]] != _layout.Tile[address];
    }

    private bool IsStartOfTileRow(int address)
    {
        return address % _layout.Columns == 0 || _layout.Tile[address - 1] != _layout.Tile[address];
    }

    private bool IsSecondOfTileRow(int address)
    {
        return !IsStartOfTileRow(address) && IsStartOfTileRow(address - 1);
    }

    // The initialization of clause 9.3.2.1, and what the blocks around the tree block may be used for.
    private void StartTree(int turn, int address, bool startOfSlice, bool startOfSegment)
    {
        int columns = _layout.Columns;
        int column = address % columns;
        int row = address / columns;
        _treeX = column << _sequence.Log2CodingTree;
        _treeY = row << _sequence.Log2CodingTree;
        _frame.SliceOf[address] = _sliceIndex;
        _leftAvailable = column > 0 && IsSameSliceAndTile(address, address - 1);
        _aboveAvailable = row > 0 && IsSameSliceAndTile(address, address - columns);
        _aboveLeftAvailable = row > 0 && column > 0 && IsSameSliceAndTile(address, address - columns - 1);
        _aboveRightAvailable = row > 0 && column + 1 < columns && IsSameSliceAndTile(address, address - columns + 1);
        _filterLeft = column > 0 && IsFilteredAcross(address, address - 1);
        _filterTop = row > 0 && IsFilteredAcross(address, address - columns);

        bool startOfTile = IsStartOfTile(turn, address);
        bool startOfRow = _picture.WavefrontSync && IsStartOfTileRow(address);
        if (startOfTile || (startOfRow && !_aboveRightAvailable) || (startOfSlice && !startOfRow))
        {
            _decoder.InitializeContexts(_slice.Quantizer);
        }
        else if (startOfRow)
        {
            _decoder.Load(_wavefrontContexts);
        }
        else if (startOfSegment)
        {
            _decoder.Load(_segmentContexts);
        }

        if (startOfTile || startOfRow || startOfSlice)
        {
            _lastQuantizer = _slice.Quantizer;
        }
    }

    private bool IsSameSliceAndTile(int address, int other)
    {
        return _frame.SliceOf[other] == _sliceIndex && _layout.Tile[other] == _layout.Tile[address];
    }

    private bool IsFilteredAcross(int address, int other)
    {
        return (_picture.FilterAcrossTiles || _layout.Tile[other] == _layout.Tile[address])
            && (_slice.FilterAcrossSlices || _frame.SliceOf[other] == _sliceIndex);
    }

    private void DecodeTree(int address)
    {
        if (_slice.LumaSao || _slice.ChromaSao)
        {
            DecodeSao(address);
        }

        DecodeQuadtree(_treeX, _treeY, _sequence.Log2CodingTree, 0);
    }

    // sao( ) of clause 7.3.8.3.
    private void DecodeSao(int address)
    {
        HevcSaoParameters[] parameters = _frame.Sao;
        int count = _layout.Count;
        int source = _leftAvailable && _decoder.DecodeBin(HevcContext.SaoMerge) != 0 ? address - 1
            : _aboveAvailable && _decoder.DecodeBin(HevcContext.SaoMerge) != 0 ? address - _layout.Columns
            : -1;
        int components = _frame.Planes.Length;
        if (source >= 0)
        {
            for (int component = 0; component < components; component++)
            {
                parameters[(component * count) + address] = parameters[(component * count) + source];
            }

            return;
        }

        for (int component = 0; component < components; component++)
        {
            if (!(component == 0 ? _slice.LumaSao : _slice.ChromaSao))
            {
                continue;
            }

            ref HevcSaoParameters current = ref parameters[(component * count) + address];
            if (component == 2)
            {
                ref HevcSaoParameters cb = ref parameters[count + address];
                current.Type = cb.Type;
                current.Class = cb.Class;
            }
            else
            {
                current.Type = (byte)(_decoder.DecodeBin(HevcContext.SaoType) == 0 ? 0 : 1 + _decoder.DecodeBypass());
            }

            if (current.Type != 0)
            {
                DecodeSaoOffsets(ref current, component);
            }
        }
    }

    private void DecodeSaoOffsets(ref HevcSaoParameters parameters, int component)
    {
        int depth = component == 0 ? _sequence.LumaDepth : _sequence.ChromaDepth;
        int most = (1 << (Math.Min(depth, 10) - 5)) - 1;
        Span<int> offsets = stackalloc int[4];
        for (int i = 0; i < offsets.Length; i++)
        {
            while (offsets[i] < most && _decoder.DecodeBypass() != 0)
            {
                offsets[i]++;
            }
        }

        if (parameters.Type == 1)
        {
            for (int i = 0; i < offsets.Length; i++)
            {
                if (offsets[i] != 0 && _decoder.DecodeBypass() != 0)
                {
                    offsets[i] = -offsets[i];
                }
            }

            parameters.Class = (byte)_decoder.DecodeBypass(5);
        }
        else
        {
            offsets[2] = -offsets[2];
            offsets[3] = -offsets[3];
            if (component < 2)
            {
                parameters.Class = (byte)_decoder.DecodeBypass(2);
            }
        }

        int scale = 1 << (component == 0 ? _picture.LumaSaoShift : _picture.ChromaSaoShift);
        parameters.Offset0 = (short)(offsets[0] * scale);
        parameters.Offset1 = (short)(offsets[1] * scale);
        parameters.Offset2 = (short)(offsets[2] * scale);
        parameters.Offset3 = (short)(offsets[3] * scale);
    }

    // coding_quadtree( ) of clause 7.3.8.4.
    private void DecodeQuadtree(int x, int y, int log2Size, int depth)
    {
        int size = 1 << log2Size;
        bool split = log2Size > _sequence.Log2MinCodingBlock
            && (x + size > _sequence.Width || y + size > _sequence.Height || _decoder.DecodeBin(HevcContext.SplitCodingUnit + CountDeeperNeighbors(x, y, depth)) != 0);
        if (size > _quantizerGroupMask)
        {
            StartQuantizerGroup(x, y);
        }

        if (size > _chromaOffsetMask)
        {
            _chromaOffsetCoded = false;
        }

        if (!split)
        {
            DecodeCodingUnit(x, y, log2Size, depth);
            return;
        }

        int half = size >> 1;
        for (int i = 0; i < 4 && !_damaged; i++)
        {
            int partX = x + ((i & 1) * half);
            int partY = y + ((i >> 1) * half);
            if (partX < _sequence.Width && partY < _sequence.Height)
            {
                DecodeQuadtree(partX, partY, log2Size - 1, depth + 1);
            }
        }
    }

    // Clause 9.3.4.2.2.
    private int CountDeeperNeighbors(int x, int y, int depth)
    {
        int shift = _sequence.Log2MinCodingBlock;
        int at = ((y >> shift) * _frame.CodingBlockStride) + (x >> shift);
        int count = 0;
        if ((x & _treeMask) != 0 || _leftAvailable)
        {
            count += (_frame.CodingBlocks[at - 1] & HevcFrame.DepthMask) > depth ? 1 : 0;
        }

        if ((y & _treeMask) != 0 || _aboveAvailable)
        {
            count += (_frame.CodingBlocks[at - _frame.CodingBlockStride] & HevcFrame.DepthMask) > depth ? 1 : 0;
        }

        return count;
    }

    // coding_unit( ) of clause 7.3.8.5 for a slice of type I.
    private void DecodeCodingUnit(int x, int y, int log2Size, int depth)
    {
        int size = 1 << log2Size;
        _unitX = x;
        _unitY = y;
        _unitHalf = size >> 1;
        _bypass = _picture.TransformBypass && _decoder.DecodeBin(HevcContext.TransformBypass) != 0;
        _unitSplit = log2Size == _sequence.Log2MinCodingBlock && _decoder.DecodeBin(HevcContext.PartMode) == 0;
        SetQuantizer();
        bool pcm = !_unitSplit && _sequence.Pcm && log2Size >= _sequence.Log2MinPcm && log2Size <= _sequence.Log2MaxPcm && _decoder.DecodeTerminate();
        if (pcm)
        {
            SetMode(x, y, size, HevcIntraPredictor.Average);
            MarkEdges(x, y, size);
            DecodePcm(x, y, log2Size);
        }
        else
        {
            DecodeModes(x, y, size);
            _maxDepth = _sequence.MaxIntraDepth + (_unitSplit ? 1 : 0);
            DecodeTransformTree(x, y, x, y, log2Size, 0, 0, 1, 1);
        }

        bool unfiltered = _bypass || (pcm && _sequence.PcmWithoutLoopFilter);
        _frame.HasUnfiltered |= unfiltered;
        int shift = _sequence.Log2MinCodingBlock;
        for (int row = y >> shift; row < (y + size) >> shift; row++)
        {
            int at = (row * _frame.CodingBlockStride) + (x >> shift);
            _frame.CodingBlocks.AsSpan(at, size >> shift).Fill((byte)(depth | (unfiltered ? HevcFrame.Unfiltered : 0)));
            _frame.Quantizers.AsSpan(at, size >> shift).Fill((sbyte)_quantizer);
        }

        _lastQuantizer = _quantizer;
    }

    private void DecodeModes(int x, int y, int size)
    {
        int parts = _unitSplit ? 4 : 1;
        int partSize = _unitSplit ? size >> 1 : size;
        int fromNeighbors = 0;
        for (int i = 0; i < parts; i++)
        {
            fromNeighbors |= _decoder.DecodeBin(HevcContext.PreviousLumaMode) << i;
        }

        for (int i = 0; i < parts; i++)
        {
            int partX = x + ((i & 1) * partSize);
            int partY = y + ((i >> 1) * partSize);
            SetMode(partX, partY, partSize, DecodeLumaMode(partX, partY, ((fromNeighbors >> i) & 1) != 0));
        }

        if (_sequence.ChromaFormat == 0)
        {
            return;
        }

        int chromaParts = _sequence.ChromaFormat == 3 ? parts : 1;
        for (int i = 0; i < chromaParts; i++)
        {
            int luma = GetMode(x + ((i & 1) * partSize), y + ((i >> 1) * partSize));
            int coded = _decoder.DecodeBin(HevcContext.ChromaMode) == 0 ? ChromaModeFromLuma : (int)_decoder.DecodeBypass(2);
            _chromaFromLuma[i] = coded == ChromaModeFromLuma;
            _chromaModes[i] = GetChromaMode(coded, luma);
        }
    }

    // Clause 8.4.2.
    private int DecodeLumaMode(int x, int y, bool fromNeighbors)
    {
        int left = (x & _treeMask) != 0 || _leftAvailable ? GetMode(x - 1, y) : HevcIntraPredictor.Average;
        int above = (y & _treeMask) != 0 ? GetMode(x, y - 1) : HevcIntraPredictor.Average;
        int first;
        int second;
        int third;
        if (left == above)
        {
            (first, second, third) = left < 2
                ? (HevcIntraPredictor.Planar, HevcIntraPredictor.Average, HevcIntraPredictor.Vertical)
                : (left, 2 + ((left + 29) % 32), 2 + ((left - 1) % 32));
        }
        else
        {
            first = left;
            second = above;
            third = left != HevcIntraPredictor.Planar && above != HevcIntraPredictor.Planar ? HevcIntraPredictor.Planar
                : left != HevcIntraPredictor.Average && above != HevcIntraPredictor.Average ? HevcIntraPredictor.Average
                : HevcIntraPredictor.Vertical;
        }

        if (fromNeighbors)
        {
            return _decoder.DecodeBypass() == 0 ? first : _decoder.DecodeBypass() == 0 ? second : third;
        }

        if (first > second)
        {
            (first, second) = (second, first);
        }

        if (first > third)
        {
            (first, third) = (third, first);
        }

        if (second > third)
        {
            (second, third) = (third, second);
        }

        int mode = (int)_decoder.DecodeBypass(5);
        mode += mode >= first ? 1 : 0;
        mode += mode >= second ? 1 : 0;
        mode += mode >= third ? 1 : 0;
        return mode;
    }

    // Clause 8.4.3.
    private int GetChromaMode(int coded, int luma)
    {
        int mode = coded switch
        {
            0 => HevcIntraPredictor.Planar,
            1 => HevcIntraPredictor.Vertical,
            2 => HevcIntraPredictor.Horizontal,
            3 => HevcIntraPredictor.Average,
            _ => -1,
        };
        mode = mode < 0 ? luma : mode == luma ? 34 : mode;
        return _sequence.ChromaFormat == 2 ? HevcTables.HalfWidthChromaMode[mode] : mode;
    }

    private int GetMode(int x, int y)
    {
        return _frame.Blocks[((y >> 2) * _frame.BlockStride) + (x >> 2)] >> HevcFrame.ModeShift;
    }

    private void SetMode(int x, int y, int size, int mode)
    {
        for (int row = y >> 2; row < (y + size) >> 2; row++)
        {
            _frame.Blocks.AsSpan((row * _frame.BlockStride) + (x >> 2), size >> 2).Fill((byte)(mode << HevcFrame.ModeShift));
        }
    }

    // Clause 8.7.2.2. All blocks are intra blocks, so every edge on the grid of eight samples has the strength 2.
    private void MarkEdges(int x, int y, int size)
    {
        if (_slice.DeblockingDisabled)
        {
            return;
        }

        byte[] blocks = _frame.Blocks;
        int at = ((y >> 2) * _frame.BlockStride) + (x >> 2);
        if ((x & 7) == 0 && ((x & _treeMask) != 0 || _filterLeft))
        {
            for (int i = 0; i < size >> 2; i++)
            {
                blocks[at + (i * _frame.BlockStride)] |= HevcFrame.LeftEdge;
            }
        }

        if ((y & 7) == 0 && ((y & _treeMask) != 0 || _filterTop))
        {
            for (int i = 0; i < size >> 2; i++)
            {
                blocks[at + i] |= HevcFrame.TopEdge;
            }
        }
    }

    // pcm_sample( ) of clause 7.3.8.7.
    private void DecodePcm(int x, int y, int log2Size)
    {
        int start = _decoder.BytePosition;
        var reader = new HevcBitReader(_decoder.GetRest(start));
        for (int component = 0; component < _frame.Planes.Length; component++)
        {
            int shiftX = component == 0 ? 0 : _sequence.ChromaShiftX;
            int shiftY = component == 0 ? 0 : _sequence.ChromaShiftY;
            int bits = component == 0 ? _sequence.PcmLumaDepth : _sequence.PcmChromaDepth;
            int shift = (component == 0 ? _sequence.LumaDepth : _sequence.ChromaDepth) - bits;
            HeifPlane plane = _frame.Planes[component];
            for (int row = 0; row < (1 << log2Size) >> shiftY; row++)
            {
                Span<ushort> samples = plane.Samples.AsSpan((((y >> shiftY) + row) * plane.Stride) + (x >> shiftX), (1 << log2Size) >> shiftX);
                for (int i = 0; i < samples.Length; i++)
                {
                    samples[i] = (ushort)(reader.Read(bits) << shift);
                }
            }
        }

        _damaged |= reader.Overrun;
        _decoder.Restart(start + (int)((reader.Position + 7) >> 3));
    }

    // transform_tree( ) of clause 7.3.8.8. The flags of a chroma component are two bits when it has two blocks one above the other.
    private void DecodeTransformTree(int x, int y, int baseX, int baseY, int log2Size, int depth, int index, int codedCb, int codedCr)
    {
        bool split = log2Size <= _sequence.Log2MaxTransform && log2Size > _sequence.Log2MinTransform && depth < _maxDepth && !(_unitSplit && depth == 0)
            ? _decoder.DecodeBin(HevcContext.SplitTransform + 5 - log2Size) != 0
            : log2Size > _sequence.Log2MaxTransform || (_unitSplit && depth == 0);
        int format = _sequence.ChromaFormat;
        if (format == 0)
        {
            codedCb = 0;
            codedCr = 0;
        }
        else if (log2Size > 2 || format == 3)
        {
            bool two = format == 2 && (!split || log2Size == 3);
            codedCb = DecodeChromaFlags(codedCb, depth, two);
            codedCr = DecodeChromaFlags(codedCr, depth, two);
        }

        if (!split)
        {
            bool codedLuma = _decoder.DecodeBin(HevcContext.CodedLuma + (depth == 0 ? 1 : 0)) != 0;
            DecodeTransformUnit(x, y, baseX, baseY, log2Size, index, codedLuma, codedCb, codedCr);
            return;
        }

        int half = 1 << (log2Size - 1);
        for (int i = 0; i < 4 && !_damaged; i++)
        {
            DecodeTransformTree(x + ((i & 1) * half), y + ((i >> 1) * half), x, y, log2Size - 1, depth + 1, i, codedCb, codedCr);
        }
    }

    private int DecodeChromaFlags(int parent, int depth, bool two)
    {
        if (parent == 0)
        {
            return 0;
        }

        int flags = _decoder.DecodeBin(HevcContext.CodedChroma + depth);
        return two ? flags | (_decoder.DecodeBin(HevcContext.CodedChroma + depth) << 1) : flags;
    }

    // transform_unit( ) of clause 7.3.8.10 with the reconstruction of its blocks.
    private void DecodeTransformUnit(int x, int y, int baseX, int baseY, int log2Size, int index, bool codedLuma, int codedCb, int codedCr)
    {
        MarkEdges(x, y, 1 << log2Size);
        bool codedChroma = (codedCb | codedCr) != 0;
        if (codedLuma || codedChroma)
        {
            DecodeQuantizerDelta();
            if (codedChroma && !_bypass)
            {
                DecodeChromaOffset();
            }
        }

        ReconstructBlock(0, x, y, log2Size, GetMode(x, y), codedLuma, 0);
        int format = _sequence.ChromaFormat;
        if (format == 0 || _damaged)
        {
            return;
        }

        int log2Chroma = log2Size - (format == 3 ? 0 : 1);
        if (log2Chroma < 2)
        {
            if (index != 3)
            {
                return;
            }

            // Four luma blocks of 4x4 samples share the chroma blocks.
            log2Chroma = 2;
            x = baseX;
            y = baseY;
        }

        int part = _unitSplit && format == 3 ? (x >= _unitX + _unitHalf ? 1 : 0) + (y >= _unitY + _unitHalf ? 2 : 0) : 0;
        bool scaled = _picture.CrossComponentPrediction && format == 3 && codedLuma && _chromaFromLuma[part];
        for (int component = 1; component <= 2; component++)
        {
            int coded = component == 1 ? codedCb : codedCr;
            int scale = scaled ? DecodeResidualScale(component - 1) : 0;
            for (int half = 0; half < (format == 2 ? 2 : 1); half++)
            {
                ReconstructBlock(
                    component,
                    x >> _sequence.ChromaShiftX,
                    (y >> _sequence.ChromaShiftY) + (half << log2Chroma),
                    log2Chroma,
                    _chromaModes[part],
                    ((coded >> half) & 1) != 0,
                    scale);
            }
        }
    }

    // cross_comp_pred( ) of clause 7.3.8.12.
    private int DecodeResidualScale(int component)
    {
        int log2 = 0;
        while (log2 < 4 && _decoder.DecodeBin(HevcContext.ResidualScale + (component * 4) + log2) != 0)
        {
            log2++;
        }

        return log2 == 0 ? 0
            : _decoder.DecodeBin(HevcContext.ResidualScaleSign + component) != 0 ? -(1 << (log2 - 1))
            : 1 << (log2 - 1);
    }
}
