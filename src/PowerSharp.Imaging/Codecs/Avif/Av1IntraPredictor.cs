// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Avif;

/// <summary>The intra predictors of AV1 (specification, sections 7.11.2 and 7.11.5). One instance belongs to one tile decoder.</summary>
internal sealed class Av1IntraPredictor
{
    internal const int DcMode = 0;
    internal const int VerticalMode = 1;
    internal const int HorizontalMode = 2;
    internal const int LastDirectionalMode = 8;
    internal const int SmoothMode = 9;
    internal const int SmoothVerticalMode = 10;
    internal const int SmoothHorizontalMode = 11;
    internal const int PaethMode = 12;
    internal const int ChromaFromLumaMode = 13;

    /// <summary>Where sample 0 of an edge is; upsampling and the corner need some in front of it.</summary>
    private const int EdgeStart = 16;

    private readonly ushort[] _above = new ushort[EdgeStart + 288];
    private readonly ushort[] _left = new ushort[EdgeStart + 288];
    private readonly ushort[] _edge = new ushort[160];
    private readonly short[] _luma = new short[32 * 32];
    private readonly int _bitDepth;
    private readonly int _peak;
    private readonly bool _filterEdges;

    /// <summary>Creates the predictor.</summary>
    /// <param name="bitDepth">The bits of a sample.</param>
    /// <param name="filterEdges">enable_intra_edge_filter.</param>
    internal Av1IntraPredictor(int bitDepth, bool filterEdges)
    {
        _bitDepth = bitDepth;
        _peak = (1 << bitDepth) - 1;
        _filterEdges = filterEdges;
    }

    private static ReadOnlySpan<short> ModeAngles => [0, 90, 180, 45, 135, 113, 157, 203, 67];

    /// <summary>The position of a transform block and what is known around it.</summary>
    /// <param name="X">The column of the first sample.</param>
    /// <param name="Y">The row of the first sample.</param>
    /// <param name="WidthLog2">The base 2 logarithm of the width.</param>
    /// <param name="HeightLog2">The base 2 logarithm of the height.</param>
    /// <param name="ColumnEnd">The columns of the plane, in whole mode info units.</param>
    /// <param name="RowEnd">The rows of the plane, in whole mode info units.</param>
    /// <param name="HaveLeft">Whether there are samples on the left.</param>
    /// <param name="HaveAbove">Whether there are samples above.</param>
    /// <param name="HaveAboveRight">Whether there are samples above on the right.</param>
    /// <param name="HaveBelowLeft">Whether there are samples on the left below.</param>
    /// <param name="SmoothNeighbor">Whether a block above or on the left uses a smooth mode.</param>
    internal readonly record struct Area(
        int X,
        int Y,
        int WidthLog2,
        int HeightLog2,
        int ColumnEnd,
        int RowEnd,
        bool HaveLeft,
        bool HaveAbove,
        bool HaveAboveRight,
        bool HaveBelowLeft,
        bool SmoothNeighbor);

    /// <summary>Predicts a transform block.</summary>
    /// <param name="plane">The samples of the plane.</param>
    /// <param name="stride">The samples of a row.</param>
    /// <param name="area">The block.</param>
    /// <param name="mode">The intra mode; chroma from luma counts as DC.</param>
    /// <param name="angleDelta">What is added to the angle of a directional mode, in steps of 3 degrees.</param>
    /// <param name="filterMode">The mode of the recursive filter, or -1.</param>
    internal void Predict(ushort[] plane, int stride, in Area area, int mode, int angleDelta, int filterMode)
    {
        int width = 1 << area.WidthLog2;
        int height = 1 << area.HeightLog2;
        ReadEdges(plane, stride, area, width, height);
        Span<ushort> target = plane.AsSpan((area.Y * stride) + area.X);
        if (filterMode >= 0)
        {
            PredictRecursive(target, stride, width, height, filterMode);
        }
        else if (mode is >= VerticalMode and <= LastDirectionalMode)
        {
            PredictDirectional(target, stride, area, width, height, ModeAngles[mode] + (angleDelta * 3));
        }
        else if (mode == DcMode)
        {
            PredictDc(target, stride, area, width, height);
        }
        else if (mode == PaethMode)
        {
            PredictPaeth(target, stride, width, height);
        }
        else
        {
            PredictSmooth(target, stride, area, width, height, mode);
        }
    }

    /// <summary>Adds the scaled luma to a chroma block that holds its DC prediction (section 7.11.5).</summary>
    /// <param name="luma">The luma plane.</param>
    /// <param name="lumaStride">The samples of a luma row.</param>
    /// <param name="plane">The chroma plane.</param>
    /// <param name="stride">The samples of a chroma row.</param>
    /// <param name="area">The chroma block.</param>
    /// <param name="subX">The horizontal subsampling.</param>
    /// <param name="subY">The vertical subsampling.</param>
    /// <param name="lumaEndX">The column behind the last luma sample of the block that is decoded.</param>
    /// <param name="lumaEndY">The row behind the last luma sample of the block that is decoded.</param>
    /// <param name="alpha">The factor, in eighths.</param>
    internal void AddChromaFromLuma(ushort[] luma, int lumaStride, ushort[] plane, int stride, in Area area, int subX, int subY, int lumaEndX, int lumaEndY, int alpha)
    {
        int width = 1 << area.WidthLog2;
        int height = 1 << area.HeightLog2;
        int sum = 0;
        int shift = 3 - subX - subY;
        for (int i = 0; i < height; i++)
        {
            int y = Math.Min((area.Y + i) << subY, lumaEndY - (1 << subY));
            ReadOnlySpan<ushort> row = luma.AsSpan(y * lumaStride, lumaStride);
            ReadOnlySpan<ushort> below = subY == 0 ? default : luma.AsSpan((y + 1) * lumaStride, lumaStride);
            for (int j = 0; j < width; j++)
            {
                int x = Math.Min((area.X + j) << subX, lumaEndX - (1 << subX));
                int total = row[x];
                if (subX != 0)
                {
                    total += row[x + 1];
                }

                if (subY != 0)
                {
                    total += below[x] + below[x + 1];
                }

                total <<= shift;
                _luma[(i << area.WidthLog2) + j] = (short)total;
                sum += total;
            }
        }

        int bits = area.WidthLog2 + area.HeightLog2;
        int average = (sum + ((1 << bits) >> 1)) >> bits;
        for (int i = 0; i < height; i++)
        {
            Span<ushort> target = plane.AsSpan(((area.Y + i) * stride) + area.X, width);
            ReadOnlySpan<short> source = _luma.AsSpan(i << area.WidthLog2, width);
            for (int j = 0; j < target.Length; j++)
            {
                int scaled = alpha * (source[j] - average);
                scaled = scaled < 0 ? -((32 - scaled) >> 6) : (scaled + 32) >> 6;
                target[j] = (ushort)Math.Clamp(target[j] + scaled, 0, _peak);
            }
        }
    }

    private static ReadOnlySpan<byte> SmoothWeights(int log2)
    {
        return log2 switch
        {
            2 => Av1Tables.SmWeightsTx4x4,
            3 => Av1Tables.SmWeightsTx8x8,
            4 => Av1Tables.SmWeightsTx16x16,
            5 => Av1Tables.SmWeightsTx32x32,
            _ => Av1Tables.SmWeightsTx64x64,
        };
    }

    private void ReadEdges(ushort[] plane, int stride, in Area area, int width, int height)
    {
        int length = width + height;
        int at = (area.Y * stride) + area.X;
        Span<ushort> above = _above.AsSpan(EdgeStart, length + 16);
        Span<ushort> left = _left.AsSpan(EdgeStart, length + 16);
        int middle = 1 << (_bitDepth - 1);
        if (area.HaveAbove)
        {
            int count = Math.Min(area.ColumnEnd - area.X, area.HaveAboveRight ? Math.Min(2 * width, length) : width);
            plane.AsSpan(at - stride, count).CopyTo(above);
            above[count..].Fill(above[count - 1]);
        }
        else
        {
            above.Fill(area.HaveLeft ? plane[at - 1] : (ushort)(middle - 1));
        }

        if (area.HaveLeft)
        {
            int count = Math.Min(area.RowEnd - area.Y, area.HaveBelowLeft ? Math.Min(2 * height, length) : height);
            for (int i = 0; i < count; i++)
            {
                left[i] = plane[at - 1 + (i * stride)];
            }

            left[count..].Fill(left[count - 1]);
        }
        else
        {
            left.Fill(area.HaveAbove ? plane[at - stride] : (ushort)(middle + 1));
        }

        ushort corner = area.HaveAbove
            ? plane[at - stride - (area.HaveLeft ? 1 : 0)]
            : area.HaveLeft ? plane[at - 1] : (ushort)middle;
        _above[EdgeStart - 1] = corner;
        _left[EdgeStart - 1] = corner;
    }

    private void PredictDc(Span<ushort> target, int stride, in Area area, int width, int height)
    {
        int sum = 0;
        int count = 0;
        if (area.HaveLeft)
        {
            foreach (ushort sample in _left.AsSpan(EdgeStart, height))
            {
                sum += sample;
            }

            count += height;
        }

        if (area.HaveAbove)
        {
            foreach (ushort sample in _above.AsSpan(EdgeStart, width))
            {
                sum += sample;
            }

            count += width;
        }

        int value = count == 0 ? 1 << (_bitDepth - 1) : (sum + (count >> 1)) / count;
        for (int i = 0; i < height; i++)
        {
            target.Slice(i * stride, width).Fill((ushort)value);
        }
    }

    private void PredictPaeth(Span<ushort> target, int stride, int width, int height)
    {
        ReadOnlySpan<ushort> above = _above.AsSpan(EdgeStart, width);
        int corner = _above[EdgeStart - 1];
        for (int i = 0; i < height; i++)
        {
            Span<ushort> row = target.Slice(i * stride, width);
            int left = _left[EdgeStart + i];
            for (int j = 0; j < row.Length; j++)
            {
                int top = above[j];
                int toLeft = Math.Abs(top - corner);
                int toTop = Math.Abs(left - corner);
                int toCorner = Math.Abs(top + left - (2 * corner));
                row[j] = (ushort)(toLeft <= toTop && toLeft <= toCorner ? left : toTop <= toCorner ? top : corner);
            }
        }
    }

    private void PredictSmooth(Span<ushort> target, int stride, in Area area, int width, int height, int mode)
    {
        ReadOnlySpan<ushort> above = _above.AsSpan(EdgeStart, width);
        ReadOnlySpan<ushort> left = _left.AsSpan(EdgeStart, height);
        ReadOnlySpan<byte> weightsX = SmoothWeights(area.WidthLog2)[..width];
        ReadOnlySpan<byte> weightsY = SmoothWeights(area.HeightLog2);
        int bottom = left[height - 1];
        int right = above[width - 1];
        for (int i = 0; i < height; i++)
        {
            Span<ushort> row = target.Slice(i * stride, width);
            int weight = weightsY[i];
            int side = left[i];
            if (mode == SmoothMode)
            {
                int constant = ((256 - weight) * bottom) + (256 * right) + 256;
                for (int j = 0; j < row.Length; j++)
                {
                    row[j] = (ushort)(((weight * above[j]) + (weightsX[j] * (side - right)) + constant) >> 9);
                }
            }
            else if (mode == SmoothVerticalMode)
            {
                int constant = ((256 - weight) * bottom) + 128;
                for (int j = 0; j < row.Length; j++)
                {
                    row[j] = (ushort)(((weight * above[j]) + constant) >> 8);
                }
            }
            else
            {
                for (int j = 0; j < row.Length; j++)
                {
                    row[j] = (ushort)(((weightsX[j] * (side - right)) + (256 * right) + 128) >> 8);
                }
            }
        }
    }

    private void PredictRecursive(Span<ushort> target, int stride, int width, int height, int mode)
    {
        ReadOnlySpan<sbyte> taps = Av1Tables.IntraFilterTaps.Slice(mode * 56, 56);
        Span<int> p = stackalloc int[7];
        for (int y = 0; y < height; y += 2)
        {
            for (int x = 0; x < width; x += 4)
            {
                for (int i = 0; i < 5; i++)
                {
                    p[i] = y == 0
                        ? _above[EdgeStart + x + i - 1]
                        : x == 0 && i == 0 ? _left[EdgeStart + y - 1] : target[((y - 1) * stride) + x + i - 1];
                }

                p[5] = x == 0 ? _left[EdgeStart + y] : target[(y * stride) + x - 1];
                p[6] = x == 0 ? _left[EdgeStart + y + 1] : target[((y + 1) * stride) + x - 1];
                for (int i = 0; i < 8; i++)
                {
                    int sum = 0;
                    for (int k = 0; k < 7; k++)
                    {
                        sum += taps[(i * 7) + k] * p[k];
                    }

                    sum = sum < 0 ? -((8 - sum) >> 4) : (sum + 8) >> 4;
                    target[((y + (i >> 2)) * stride) + x + (i & 3)] = (ushort)Math.Clamp(sum, 0, _peak);
                }
            }
        }
    }

    private void PredictDirectional(Span<ushort> target, int stride, in Area area, int width, int height, int angle)
    {
        if (angle == 90)
        {
            for (int i = 0; i < height; i++)
            {
                _above.AsSpan(EdgeStart, width).CopyTo(target[(i * stride)..]);
            }

            return;
        }

        if (angle == 180)
        {
            for (int i = 0; i < height; i++)
            {
                target.Slice(i * stride, width).Fill(_left[EdgeStart + i]);
            }

            return;
        }

        int upAbove = 0;
        int upLeft = 0;
        if (_filterEdges)
        {
            FilterEdges(area, width, height, angle, out upAbove, out upLeft);
        }

        if (angle < 90)
        {
            PredictFromAbove(target, stride, width, height, Av1Tables.DrIntraDerivative[angle], upAbove);
        }
        else if (angle > 180)
        {
            PredictFromLeft(target, stride, width, height, Av1Tables.DrIntraDerivative[270 - angle], upLeft);
        }
        else
        {
            PredictFromBoth(target, stride, width, height, Av1Tables.DrIntraDerivative[180 - angle], Av1Tables.DrIntraDerivative[angle - 90], upAbove, upLeft);
        }
    }

    private void PredictFromAbove(Span<ushort> target, int stride, int width, int height, int dx, int up)
    {
        int last = (width + height - 1) << up;
        ReadOnlySpan<ushort> above = _above.AsSpan(EdgeStart, last + 1);
        for (int i = 0; i < height; i++)
        {
            Span<ushort> row = target.Slice(i * stride, width);
            int index = (i + 1) * dx;
            int position = index >> (6 - up);
            int shift = ((index << up) >> 1) & 31;
            for (int j = 0; j < row.Length; j++)
            {
                row[j] = position < last
                    ? (ushort)(((above[position] * (32 - shift)) + (above[position + 1] * shift) + 16) >> 5)
                    : above[last];
                position += 1 << up;
            }
        }
    }

    private void PredictFromLeft(Span<ushort> target, int stride, int width, int height, int dy, int up)
    {
        ReadOnlySpan<ushort> left = _left.AsSpan(EdgeStart);
        for (int j = 0; j < width; j++)
        {
            int index = (j + 1) * dy;
            int position = index >> (6 - up);
            int shift = ((index << up) >> 1) & 31;
            for (int i = 0; i < height; i++)
            {
                target[(i * stride) + j] = (ushort)(((left[position] * (32 - shift)) + (left[position + 1] * shift) + 16) >> 5);
                position += 1 << up;
            }
        }
    }

    private void PredictFromBoth(Span<ushort> target, int stride, int width, int height, int dx, int dy, int upAbove, int upLeft)
    {
        ReadOnlySpan<ushort> above = _above;
        ReadOnlySpan<ushort> left = _left;
        for (int i = 0; i < height; i++)
        {
            Span<ushort> row = target.Slice(i * stride, width);
            for (int j = 0; j < row.Length; j++)
            {
                int index = (j << 6) - ((i + 1) * dx);
                int position = index >> (6 - upAbove);
                if (position >= -(1 << upAbove))
                {
                    int shift = ((index << upAbove) >> 1) & 31;
                    position += EdgeStart;
                    row[j] = (ushort)(((above[position] * (32 - shift)) + (above[position + 1] * shift) + 16) >> 5);
                }
                else
                {
                    index = (i << 6) - ((j + 1) * dy);
                    position = (index >> (6 - upLeft)) + EdgeStart;
                    int shift = ((index << upLeft) >> 1) & 31;
                    row[j] = (ushort)(((left[position] * (32 - shift)) + (left[position + 1] * shift) + 16) >> 5);
                }
            }
        }
    }

    private void FilterEdges(in Area area, int width, int height, int angle, out int upAbove, out int upLeft)
    {
        int sum = width + height;
        if (angle is > 90 and < 180 && sum >= 24)
        {
            int corner = ((_left[EdgeStart] * 5) + (_above[EdgeStart - 1] * 6) + (_above[EdgeStart] * 5) + 8) >> 4;
            _above[EdgeStart - 1] = (ushort)corner;
            _left[EdgeStart - 1] = (ushort)corner;
        }

        int fromAbove = Math.Abs(angle - 90);
        int fromLeft = Math.Abs(angle - 180);
        if (area.HaveAbove)
        {
            int count = Math.Min(width, area.ColumnEnd - area.X) + (angle < 90 ? height : 0) + 1;
            FilterEdge(_above, count, FilterStrength(sum, area.SmoothNeighbor, fromAbove));
        }

        if (area.HaveLeft)
        {
            int count = Math.Min(height, area.RowEnd - area.Y) + (angle > 180 ? width : 0) + 1;
            FilterEdge(_left, count, FilterStrength(sum, area.SmoothNeighbor, fromLeft));
        }

        upAbove = UsesUpsampling(sum, area.SmoothNeighbor, fromAbove) ? 1 : 0;
        if (upAbove != 0)
        {
            Upsample(_above, width + (angle < 90 ? height : 0));
        }

        upLeft = UsesUpsampling(sum, area.SmoothNeighbor, fromLeft) ? 1 : 0;
        if (upLeft != 0)
        {
            Upsample(_left, height + (angle > 180 ? width : 0));
        }
    }

    // Section 7.11.2.9.
    private static int FilterStrength(int sum, bool smooth, int distance)
    {
        if (smooth)
        {
            return sum switch
            {
                <= 8 => distance >= 64 ? 2 : distance >= 40 ? 1 : 0,
                <= 16 => distance >= 48 ? 2 : distance >= 20 ? 1 : 0,
                <= 24 => distance >= 4 ? 3 : 0,
                _ => 3,
            };
        }

        return sum switch
        {
            <= 8 => distance >= 56 ? 1 : 0,
            <= 16 => distance >= 40 ? 1 : 0,
            <= 24 => distance >= 32 ? 3 : distance >= 16 ? 2 : distance >= 8 ? 1 : 0,
            <= 32 => distance >= 32 ? 3 : distance >= 4 ? 2 : 1,
            _ => 3,
        };
    }

    // Section 7.11.2.10.
    private static bool UsesUpsampling(int sum, bool smooth, int distance)
    {
        return distance is > 0 and < 40 && sum <= (smooth ? 8 : 16);
    }

    // Section 7.11.2.12.
    private void FilterEdge(ushort[] buffer, int count, int strength)
    {
        if (strength == 0)
        {
            return;
        }

        ReadOnlySpan<byte> kernel = strength switch
        {
            1 => [0, 4, 8],
            2 => [0, 5, 6],
            _ => [2, 4, 4],
        };
        Span<ushort> edge = _edge.AsSpan(0, count);
        Span<ushort> target = buffer.AsSpan(EdgeStart - 1, count);
        target.CopyTo(edge);
        for (int i = 1; i < count; i++)
        {
            int outer = edge[Math.Max(i - 2, 0)] + edge[Math.Min(i + 2, count - 1)];
            int inner = edge[i - 1] + edge[Math.Min(i + 1, count - 1)];
            target[i] = (ushort)(((outer * kernel[0]) + (inner * kernel[1]) + (edge[i] * kernel[2]) + 8) >> 4);
        }
    }

    // Section 7.11.2.11.
    private void Upsample(ushort[] buffer, int count)
    {
        Span<ushort> copy = _edge.AsSpan(0, count + 3);
        copy[0] = buffer[EdgeStart - 1];
        buffer.AsSpan(EdgeStart - 1, count + 1).CopyTo(copy[1..]);
        copy[count + 2] = buffer[EdgeStart + count - 1];
        buffer[EdgeStart - 2] = copy[0];
        for (int i = 0; i < count; i++)
        {
            int sum = (9 * (copy[i + 1] + copy[i + 2])) - copy[i] - copy[i + 3];
            buffer[EdgeStart + (2 * i) - 1] = (ushort)Math.Clamp((sum + 8) >> 4, 0, _peak);
            buffer[EdgeStart + (2 * i)] = copy[i + 2];
        }
    }
}
