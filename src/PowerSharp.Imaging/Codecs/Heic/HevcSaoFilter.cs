// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging.Codecs.IsoBmff;

namespace PowerSharp.Imaging.Codecs.Heic;

/// <summary>
/// The sample adaptive offset (clause 8.7.3). It compares samples as they were before this filter: the row above is kept, and the row
/// below is not changed yet.
/// </summary>
internal sealed class HevcSaoFilter
{
    private readonly HevcFrame _frame;
    private readonly HevcSequenceParameters _sequence;
    private readonly HevcLayout _layout;

    private HevcSaoFilter(HevcFrame frame)
    {
        _frame = frame;
        _sequence = frame.Sequence;
        _layout = frame.Layout;
    }

    /// <summary>Filters the picture in place.</summary>
    internal static void Apply(HevcFrame frame, CancellationToken cancellationToken)
    {
        if (!frame.Sequence.SampleAdaptiveOffset)
        {
            return;
        }

        var filter = new HevcSaoFilter(frame);
        for (int component = 0; component < frame.Planes.Length; component++)
        {
            filter.FilterPlane(component, cancellationToken);
        }
    }

    private void FilterPlane(int component, CancellationToken cancellationToken)
    {
        HeifPlane plane = _frame.Planes[component];
        int shiftX = component == 0 ? 0 : _sequence.ChromaShiftX;
        int shiftY = component == 0 ? 0 : _sequence.ChromaShiftY;
        int treeWidth = (1 << _sequence.Log2CodingTree) >> shiftX;
        int treeHeight = (1 << _sequence.Log2CodingTree) >> shiftY;
        int depth = component == 0 ? _sequence.LumaDepth : _sequence.ChromaDepth;
        ushort[] above = new ushort[plane.Width];
        ushort[] current = new ushort[plane.Width];
        ushort[] none = new ushort[plane.Width];
        ReadOnlySpan<HevcSaoParameters> parameters = _frame.Sao.AsSpan(component * _layout.Count, _layout.Count);
        var kinds = new Neighbors[_layout.Columns];
        for (int row = 0; row < _layout.Rows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int column = 0; column < _layout.Columns; column++)
            {
                int address = (row * _layout.Columns) + column;
                kinds[column] = parameters[address].Type == 2 ? FindNeighbors(address, column, row) : default;
            }

            int bottom = Math.Min((row + 1) * treeHeight, plane.Height);
            for (int y = row * treeHeight; y < bottom; y++)
            {
                Span<ushort> target = plane.GetRow(y);
                target.CopyTo(current);
                ReadOnlySpan<ushort> below = y + 1 < plane.Height ? plane.GetRow(y + 1) : none;
                for (int column = 0; column < _layout.Columns; column++)
                {
                    HevcSaoParameters set = parameters[(row * _layout.Columns) + column];
                    if (set.Type == 0 || _frame.SliceOf[(row * _layout.Columns) + column] < 0)
                    {
                        continue;
                    }

                    int left = column * treeWidth;
                    int right = Math.Min(left + treeWidth, plane.Width);
                    if (set.Type == 1)
                    {
                        ApplyBands(target[left..right], set, depth);
                    }
                    else
                    {
                        Neighbors around = kinds[column];
                        bool first = y == row * treeHeight;
                        bool last = y == bottom - 1;
                        ApplyEdges(target, above, current, below, left, right, set, around, first, last, depth);
                    }
                }

                if (_frame.HasUnfiltered)
                {
                    Restore(target, current, y << shiftY, shiftX);
                }

                (above, current) = (current, above);
            }
        }
    }

    // Tells for the eight blocks around a coding tree block whether its samples may be compared with theirs.
    private Neighbors FindNeighbors(int address, int column, int row)
    {
        Neighbors result = default;
        for (int y = -1; y <= 1; y++)
        {
            for (int x = -1; x <= 1; x++)
            {
                if (column + x >= 0 && column + x < _layout.Columns && row + y >= 0 && row + y < _layout.Rows
                    && IsComparable(address, address + (y * _layout.Columns) + x))
                {
                    result = result.With(x, y);
                }
            }
        }

        return result;
    }

    private bool IsComparable(int address, int other)
    {
        int slice = _frame.SliceOf[address];
        int otherSlice = _frame.SliceOf[other];
        if (slice < 0 || otherSlice < 0)
        {
            return false;
        }

        if (slice != otherSlice)
        {
            // What the later one of the two slices says counts.
            int later = _layout.ToTileScan[other] < _layout.ToTileScan[address] ? slice : otherSlice;
            if (!_frame.Slices[later].FilterAcrossSlices)
            {
                return false;
            }
        }

        return _frame.Picture.FilterAcrossTiles || _layout.Tile[address] == _layout.Tile[other];
    }

    private static void ApplyBands(Span<ushort> samples, in HevcSaoParameters set, int depth)
    {
        Span<int> bands = stackalloc int[32];
        bands.Clear();
        bands[set.Class] = set.Offset0;
        bands[(set.Class + 1) & 31] = set.Offset1;
        bands[(set.Class + 2) & 31] = set.Offset2;
        bands[(set.Class + 3) & 31] = set.Offset3;
        int shift = depth - 5;
        int peak = (1 << depth) - 1;
        for (int x = 0; x < samples.Length; x++)
        {
            int sample = samples[x];
            samples[x] = (ushort)Math.Clamp(sample + bands[sample >> shift], 0, peak);
        }
    }

    private static void ApplyEdges(
        Span<ushort> target,
        ReadOnlySpan<ushort> above,
        ReadOnlySpan<ushort> current,
        ReadOnlySpan<ushort> below,
        int left,
        int right,
        in HevcSaoParameters set,
        Neighbors around,
        bool first,
        bool last,
        int depth)
    {
        // Table 8-13: the two samples to compare with lie at opposite sides.
        int stepX = set.Class switch
        {
            0 or 2 => -1,
            1 => 0,
            _ => 1,
        };
        int stepY = set.Class == 0 ? 0 : -1;
        int rowOne = first ? stepY : 0;
        int rowTwo = last ? -stepY : 0;
        ReadOnlySpan<ushort> one = stepY == 0 ? current : above;
        ReadOnlySpan<ushort> two = stepY == 0 ? current : below;

        // Offsets for the values 0 to 4 of edgeIdx before equation 8-412.
        Span<int> offsets = [set.Offset0, set.Offset1, 0, set.Offset2, set.Offset3];
        int peak = (1 << depth) - 1;
        bool leftAllowed = around.Has(Math.Min(stepX, 0), rowOne) && around.Has(Math.Min(-stepX, 0), rowTwo);
        bool rightAllowed = around.Has(Math.Max(stepX, 0), rowOne) && around.Has(Math.Max(-stepX, 0), rowTwo);
        int start = leftAllowed ? left : left + 1;
        int end = rightAllowed ? right : right - 1;
        if (!around.Has(0, rowOne) || !around.Has(0, rowTwo))
        {
            // Only the samples at the ends compare with other blocks than the ones above and below.
            Compare(target, one, current, two, start, left + 1, stepX, offsets, peak);
            Compare(target, one, current, two, right - 1, end, stepX, offsets, peak);
            return;
        }

        Compare(target, one, current, two, start, end, stepX, offsets, peak);
    }

    private static void Compare(
        Span<ushort> target,
        ReadOnlySpan<ushort> one,
        ReadOnlySpan<ushort> current,
        ReadOnlySpan<ushort> two,
        int start,
        int end,
        int stepX,
        ReadOnlySpan<int> offsets,
        int peak)
    {
        if (start >= end)
        {
            return;
        }

        ReadOnlySpan<ushort> middle = current[start..end];
        ReadOnlySpan<ushort> before = one.Slice(start + stepX, middle.Length);
        ReadOnlySpan<ushort> behind = two.Slice(start - stepX, middle.Length);
        Span<ushort> result = target.Slice(start, middle.Length);
        for (int x = 0; x < middle.Length; x++)
        {
            int sample = middle[x];
            int index = 2 + Math.Sign(sample - before[x]) + Math.Sign(sample - behind[x]);
            result[x] = (ushort)Math.Clamp(sample + offsets[index], 0, peak);
        }
    }

    // Puts back the samples of coding units that the filters leave alone.
    private void Restore(Span<ushort> target, ReadOnlySpan<ushort> source, int lumaY, int shiftX)
    {
        int shift = _sequence.Log2MinCodingBlock;
        int width = (1 << shift) >> shiftX;
        ReadOnlySpan<byte> units = _frame.CodingBlocks.AsSpan((lumaY >> shift) * _frame.CodingBlockStride, _frame.CodingBlockStride);
        for (int i = 0; i < units.Length; i++)
        {
            if ((units[i] & HevcFrame.Unfiltered) != 0)
            {
                source.Slice(i * width, width).CopyTo(target[(i * width)..]);
            }
        }
    }

    /// <summary>A bit for each of the nine places around and including a block.</summary>
    private readonly record struct Neighbors(int Bits)
    {
        internal Neighbors With(int x, int y)
        {
            return new(Bits | (1 << (((y + 1) * 3) + x + 1)));
        }

        internal bool Has(int x, int y)
        {
            return (Bits & (1 << (((y + 1) * 3) + x + 1))) != 0;
        }
    }
}
