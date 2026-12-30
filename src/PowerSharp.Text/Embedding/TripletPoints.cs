// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Embedding;

/// <summary>What is wrong with the points of a glyph.</summary>
internal enum TripletFault
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>The data ends inside the coordinates.</summary>
    Truncated,

    /// <summary>A coordinate is outside the 16-bit range.</summary>
    OutOfRange,
}

/// <summary>
/// Turns the points of a simple glyph from the coordinate triplets of WOFF 2.0 ("Triplet encoding") and MicroType Express (section 5.11), which are the same, into the
/// flags and coordinates of a <c>glyf</c> table in the usual compact form: repeated flags, one-byte deltas where they fit and none for 0.
/// </summary>
/// <remarks>
/// A font has 100,000 points and more, whose encodings follow no pattern that a processor could predict. So a point takes no branch: a table has the bits of the 128
/// encodings, a coordinate is always written with two bytes and the position moves by those that count. The arrays are used again for the next glyph.
/// </remarks>
internal sealed class TripletPoints
{
    private const int OnCurvePoint = 0x01;
    private const int RepeatFlag = 0x08;
    private const int XIsSameOrPositive = 0x10;
    private const int YIsSameOrPositive = 0x20;
    private const int OverlapSimple = 0x40;

    private static readonly Encoding[] s_encodings = CreateEncodings();

    private byte[] _flags = [];
    private byte[] _xs = [];
    private byte[] _ys = [];
    private int _count;
    private int _xLength;
    private int _yLength;

    /// <summary>Gets the smallest x of the points, or <see cref="int.MaxValue"/> when there are none.</summary>
    internal int XMin { get; private set; }

    /// <summary>Gets the smallest y of the points, or <see cref="int.MaxValue"/> when there are none.</summary>
    internal int YMin { get; private set; }

    /// <summary>Gets the largest x of the points, or <see cref="int.MinValue"/> when there are none.</summary>
    internal int XMax { get; private set; }

    /// <summary>Gets the largest y of the points, or <see cref="int.MinValue"/> when there are none.</summary>
    internal int YMax { get; private set; }

    /// <summary>Reads the points of a glyph.</summary>
    /// <param name="flags">The flag byte of each point: its low seven bits select the encoding, the high one marks a point off the curve.</param>
    /// <param name="data">The triplets; afterwards the reader is behind them, unless there is a fault.</param>
    /// <param name="overlaps">Whether the first flag says that contours overlap.</param>
    /// <returns>What is wrong with them.</returns>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal TripletFault Read(scoped ReadOnlySpan<byte> flags, ref FontDataReader data, bool overlaps = false)
    {
        // Two bytes are written for each coordinate also when none counts.
        int count = flags.Length;
        if (_flags.Length < count)
        {
            int size = Math.Max(count, 256);
            (_flags, _xs, _ys) = (new byte[size], new byte[(2 * size) + 2], new byte[(2 * size) + 2]);
        }

        // The arrays have room for every point, two bytes for each coordinate and two more; the encodings are 128 and the index has 7 bits. So nothing below needs a check of its own.
        ref byte output = ref MemoryMarshal.GetArrayDataReference(_flags);
        ref byte xs = ref MemoryMarshal.GetArrayDataReference(_xs);
        ref byte ys = ref MemoryMarshal.GetArrayDataReference(_ys);
        ref Encoding encodings = ref MemoryMarshal.GetArrayDataReference(s_encodings);
        ReadOnlySpan<byte> rest = data.Data[data.Position..];
        int position = 0;
        int xPosition = 0;
        int yPosition = 0;

        // The point and its bounds as vectors of x and y: the smallest and the largest of two numbers are branches in the loop otherwise.
        Vector128<int> point = Vector128<int>.Zero;
        var min = Vector128.Create(int.MaxValue);
        var max = Vector128.Create(int.MinValue);
        for (int p = 0; p < flags.Length; p++)
        {
            int flag = flags[p];
            ref readonly Encoding encoding = ref Unsafe.Add(ref encodings, flag & 0x7F);
            uint word = rest.Length - position >= sizeof(uint) ? BinaryPrimitives.ReadUInt32BigEndian(rest[position..]) : ReadTail(rest[position..]);
            position += encoding.Bytes;
            if (position > rest.Length)
            {
                return IsInRange(min, max) ? TripletFault.Truncated : TripletFault.OutOfRange;
            }

            int width = ((int)(word >> encoding.XShift) & encoding.XMask) + encoding.XBase;
            int height = ((int)(word >> encoding.YShift) & encoding.YMask) + encoding.YBase;
            int dx = (width ^ encoding.XSign) - encoding.XSign;
            int dy = (height ^ encoding.YSign) - encoding.YSign;
            point += Vector128.Create(dx, dy, 0, 0);
            min = Vector128.Min(min, point);
            max = Vector128.Max(max, point);
            int bits = Write(ref xs, ref xPosition, dx, width) | (Write(ref ys, ref yPosition, dy, height) << 1);
            Unsafe.Add(ref output, p) = (byte)(bits | (OnCurvePoint ^ (flag >> 7)));
        }

        // No step is longer than the range, so the points cannot go around it unseen: the first one outside is already in the bounds.
        if (!IsInRange(min, max))
        {
            return TripletFault.OutOfRange;
        }

        if (overlaps && count > 0)
        {
            output |= OverlapSimple;
        }

        (_count, _xLength, _yLength) = (count, xPosition, yPosition);
        (XMin, YMin, XMax, YMax) = (min[0], min[1], max[0], max[1]);
        data.Skip(position);
        return TripletFault.None;
    }

    /// <summary>Writes the flags and the coordinates.</summary>
    /// <param name="glyph">The glyph; from the position on it has room for five bytes a point.</param>
    /// <param name="position">Where the flags begin.</param>
    /// <returns>The position after the coordinates.</returns>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal int Write(Span<byte> glyph, int position)
    {
        // The last flag is written again with its count for each repetition. A flag that is not repeated has the next one, or a coordinate, in the place of the count.
        int last = -1;
        int repeat = 0;
        int length = 0;
        foreach (byte flag in _flags.AsSpan(0, _count))
        {
            if (flag == last && repeat < byte.MaxValue)
            {
                repeat++;
                glyph[position] = (byte)(flag | RepeatFlag);
                glyph[position + 1] = (byte)repeat;
                length = 2;
                continue;
            }

            position += length;
            glyph[position] = flag;
            last = flag;
            repeat = 0;
            length = 1;
        }

        position += length;
        _xs.AsSpan(0, _xLength).CopyTo(glyph[position..]);
        position += _xLength;
        _ys.AsSpan(0, _yLength).CopyTo(glyph[position..]);
        return position + _yLength;
    }

    // Without points the bounds are the ends of the numbers, the smallest above the largest. The numbers behind x and y are 0.
    private static bool IsInRange(Vector128<int> min, Vector128<int> max)
    {
        return !Vector128.LessThanAny(min, Vector128.Create((int)short.MinValue)) && !Vector128.GreaterThanAny(max, Vector128.Create((int)short.MaxValue));
    }

    // Writes a delta: nothing for 0, one byte for its size up to 255, else an int16. Returns the bits for x of the flag; those for y are one place higher.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Write(ref byte output, ref int position, int delta, int size)
    {
        int isZero = (size - 1) >>> 31;
        int isShort = (size - 256) >>> 31;
        int isPositive = -delta >>> 31;

        // The byte of a short one is the first of the two. Chosen with a mask: a branch could not be predicted.
        int swapped = BinaryPrimitives.ReverseEndianness(unchecked((ushort)delta));
        int bytes = swapped ^ ((swapped ^ size) & -isShort);
        BinaryPrimitives.WriteUInt16LittleEndian(MemoryMarshal.CreateSpan(ref Unsafe.Add(ref output, position), sizeof(ushort)), unchecked((ushort)bytes));
        position += 2 - isShort - isZero;
        return ((isShort - isZero) << 1) | ((isZero | (isShort & isPositive)) << 4);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint ReadTail(ReadOnlySpan<byte> rest)
    {
        uint word = 0;
        for (int i = 0; i < rest.Length; i++)
        {
            word |= (uint)rest[i] << (24 - (8 * i));
        }

        return word;
    }

    private static Encoding[] CreateEncodings()
    {
        var encodings = new Encoding[128];
        for (int code = 0; code < encodings.Length; code++)
        {
            int xSign = (code & 1) - 1;
            int ySign = ((code >> 1) & 1) - 1;
            encodings[code] = code switch
            {
                < 10 => new Encoding(1, 0, 0, 0, 0, 24, 0xFF, (code & 14) << 7, xSign),
                < 20 => new Encoding(1, 24, 0xFF, ((code - 10) & 14) << 7, xSign, 0, 0, 0, 0),
                < 84 => new Encoding(1, 28, 0x0F, 1 + ((code - 20) & 0x30), xSign, 24, 0x0F, 1 + (((code - 20) & 0x0C) << 2), ySign),
                < 120 => new Encoding(2, 24, 0xFF, 1 + (((code - 84) / 12) << 8), xSign, 16, 0xFF, 1 + ((((code - 84) % 12) >> 2) << 8), ySign),
                < 124 => new Encoding(3, 20, 0xFFF, 0, xSign, 8, 0xFFF, 0, ySign),
                _ => new Encoding(4, 16, 0xFFFF, 0, xSign, 0, 0xFFFF, 0, ySign),
            };
        }

        return encodings;
    }

    // One of the 128 encodings: how many bytes it has and, for each coordinate, where its bits are in the first four bytes, what is added to them, and -1 for a negative one.
    private readonly struct Encoding(int bytes, int xShift, int xMask, int xBase, int xSign, int yShift, int yMask, int yBase, int ySign)
    {
        internal readonly ushort XMask = (ushort)xMask;
        internal readonly ushort YMask = (ushort)yMask;
        internal readonly ushort XBase = (ushort)xBase;
        internal readonly ushort YBase = (ushort)yBase;
        internal readonly byte Bytes = (byte)bytes;
        internal readonly byte XShift = (byte)xShift;
        internal readonly byte YShift = (byte)yShift;
        internal readonly sbyte XSign = (sbyte)xSign;
        internal readonly sbyte YSign = (sbyte)ySign;
    }
}
