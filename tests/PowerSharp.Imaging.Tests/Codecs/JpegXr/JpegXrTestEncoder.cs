// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;

namespace PowerSharp.Imaging.Tests.Codecs.JpegXr;

/// <summary>
/// A lossless JPEG XR encoder for the tests, written from ITU-T T.832: every step of the decoding process undone in the reverse order. It shares no code
/// with the decoder and holds its own copy of the code tables; the weights between two tables are the differences of the lengths of their codes.
/// </summary>
internal sealed class JpegXrTestEncoder
{
    /// <summary>The internal colour formats, with the numbers of INTERNAL_CLR_FMT.</summary>
    internal enum InternalColor
    {
        Luma = 0,
        Yuv420 = 1,
        Yuv422 = 2,
        Yuv444 = 3,
        Yuvk = 4,
        Components = 6,
    }

    /// <summary>Gets the internal colour format.</summary>
    internal InternalColor Color { get; init; }

    /// <summary>Gets OUTPUT_CLR_FMT.</summary>
    internal int OutputColor { get; init; }

    /// <summary>Gets OUTPUT_BITDEPTH.</summary>
    internal int OutputDepth { get; init; } = 1;

    internal int Width { get; init; }

    internal int Height { get; init; }

    /// <summary>Gets the values of the components, of whole macroblocks.</summary>
    internal int[][] Planes { get; init; } = [];

    /// <summary>Gets the values of an interleaved alpha plane.</summary>
    internal int[]? Alpha { get; init; }

    internal int Overlap { get; init; }

    internal bool Frequency { get; init; }

    internal bool HardTiles { get; init; }

    /// <summary>Gets the macroblock columns of the tiles.</summary>
    internal int[] TileWidths { get; init; } = [];

    /// <summary>Gets the macroblock rows of the tiles.</summary>
    internal int[] TileHeights { get; init; } = [];

    /// <summary>Gets BANDS_PRESENT.</summary>
    internal int Bands { get; init; }

    /// <summary>Gets TRIM_FLEXBITS of every tile.</summary>
    internal int Trim { get; init; }

    internal bool ShortHeader { get; init; } = true;

    /// <summary>Gets SHIFT_BITS, or LEN_MANTISSA and EXP_BIAS, for the depths that have them.</summary>
    internal byte[] DepthBytes { get; init; } = [];

    /// <summary>Gets the other flags of the image header: 4 for RED_BLUE_NOT_SWAPPED_FLAG, 2 for PREMULTIPLIED_ALPHA_FLAG.</summary>
    internal int Flags { get; init; }

    private int Columns => (Width + 15) / 16;

    private int Rows => (Height + 15) / 16;

    /// <summary>Writes a file with one image.</summary>
    /// <param name="pixelFormat">The last byte of the pixel format identifier.</param>
    /// <param name="alphaImage">An image for the alpha channel.</param>
    /// <param name="entries">Further entries of the directory: the tag, the type, the count and the value or the bytes.</param>
    internal byte[] ToFile(byte pixelFormat, JpegXrTestEncoder? alphaImage = null, params (int Tag, int Type, int Count, byte[] Value)[] entries)
    {
        byte[] image = Encode();
        byte[] alpha = alphaImage?.Encode() ?? [];
        byte[] identifier = [0x24, 0xC3, 0xDD, 0x6F, 0x03, 0x4E, 0xFE, 0x4B, 0xB1, 0x85, 0x3D, 0x77, 0x76, 0x8D, 0xC9, pixelFormat];
        List<(int Tag, int Type, int Count, byte[] Value)> all =
        [
            (0xBC01, 1, 16, identifier), (0xBC80, 4, 1, Bytes(Width)), (0xBC81, 4, 1, Bytes(Height)), (0xBCC0, 4, 1, []), (0xBCC1, 4, 1, Bytes(image.Length)), .. entries,
        ];
        if (alphaImage is not null)
        {
            all.Add((0xBCC2, 4, 1, []));
            all.Add((0xBCC3, 4, 1, Bytes(alpha.Length)));
        }

        all.Sort(static (a, b) => a.Tag.CompareTo(b.Tag));
        int directory = 8 + 2 + (all.Count * 12) + 4;
        int imageAt = directory + all.Sum(static e => e.Value.Length > 4 ? (e.Value.Length + 1) & ~1 : 0);
        using var output = new MemoryStream();
        output.Write([(byte)'I', (byte)'I', 0xBC, 1, 8, 0, 0, 0, (byte)all.Count, 0]);
        int at = directory;
        using var values = new MemoryStream();
        foreach ((int tag, int type, int count, byte[] value) in all)
        {
            output.Write(Bytes(tag | (type << 16)));
            output.Write(Bytes(count));
            if (value.Length > 4)
            {
                output.Write(Bytes(at));
                values.Write(value);
                values.Write(new byte[value.Length & 1]);
                at += (value.Length + 1) & ~1;
            }
            else
            {
                output.Write(tag switch { 0xBCC0 => Bytes(imageAt), 0xBCC2 => Bytes(imageAt + image.Length), _ => [.. value, .. new byte[4 - value.Length]] });
            }
        }

        output.Write(new byte[4]);
        output.Write(values.ToArray());
        output.Write(image);
        output.Write(alpha);
        return output.ToArray();
    }

    /// <summary>Writes the CODED_IMAGE( ).</summary>
    internal byte[] Encode()
    {
        int[] widths = TileWidths.Length == 0 ? [Columns] : TileWidths;
        int[] heights = TileHeights.Length == 0 ? [Rows] : TileHeights;
        bool tiled = widths.Length > 1 || heights.Length > 1;
        bool index = tiled || Frequency;
        var writer = new BitWriter();
        foreach (byte letter in "WMPHOTO\0"u8)
        {
            writer.Write(letter, 8);
        }

        writer.Write(1, 4);
        writer.Write(HardTiles ? 1 : 0, 1);
        writer.Write(1, 3);
        writer.Write(tiled ? 1 : 0, 1);
        writer.Write(Frequency ? 1 : 0, 1);
        writer.Write(0, 3);
        writer.Write(index ? 1 : 0, 1);
        writer.Write(Overlap, 2);
        writer.Write(ShortHeader ? 1 : 0, 1);
        writer.Write(1, 1);
        writer.Write(0, 1);
        writer.Write(Trim > 0 ? 1 : 0, 1);
        writer.Write(0, 1);
        writer.Write(Flags | (Alpha is null ? 0 : 1), 3);
        writer.Write(OutputColor, 4);
        writer.Write(OutputDepth, 4);
        writer.Write(Width - 1, ShortHeader ? 16 : 32);
        writer.Write(Height - 1, ShortHeader ? 16 : 32);
        if (tiled)
        {
            writer.Write(widths.Length - 1, 12);
            writer.Write(heights.Length - 1, 12);
            foreach (int size in (int[])[.. widths.SkipLast(1), .. heights.SkipLast(1)])
            {
                writer.Write(size, ShortHeader ? 8 : 16);
            }
        }

        List<PlaneEncoder> planes = [new(Color, Planes, Columns, Rows, Bands, Trim)];
        WritePlaneHeader(writer, Color, Planes.Length);
        if (Alpha is not null)
        {
            planes.Add(new(InternalColor.Luma, [Alpha], Columns, Rows, Bands, Trim));
            WritePlaneHeader(writer, InternalColor.Luma, 1);
        }

        foreach (PlaneEncoder plane in planes)
        {
            plane.Transform(Overlap, HardTiles ? widths : [Columns], HardTiles ? heights : [Rows]);
        }

        List<byte[]> packets = [];
        int top = 0;
        foreach (int height in heights)
        {
            int left = 0;
            foreach (int width in widths)
            {
                packets.AddRange(EncodeTile(planes, left, top, width, height));
                left += width;
            }

            top += height;
        }

        if (index)
        {
            writer.Write(1, 16);
            int at = 0;
            foreach (byte[] packet in packets)
            {
                writer.Write(0xFB, 8);
                writer.Write(at, 32);
                at += packet.Length;
            }
        }

        // SUBSEQUENT_BYTES with a profile of four bytes: the main profile, level 255, the last one.
        writer.Write(4, 16);
        writer.Write(111, 8);
        writer.Write(255, 8);
        writer.Write(1, 16);
        return [.. writer.ToArray(), .. packets.SelectMany(static packet => packet)];
    }

    private static byte[] Bytes(int value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }

    private void WritePlaneHeader(BitWriter writer, InternalColor color, int components)
    {
        writer.Write((int)color, 3);
        writer.Write(0, 1);
        writer.Write(Bands, 4);
        if (color is InternalColor.Yuv420 or InternalColor.Yuv422 or InternalColor.Yuv444)
        {
            writer.Write(0, 8);
        }
        else if (color == InternalColor.Components)
        {
            writer.Write(components - 1, 4);
            writer.Write(0, 4);
        }

        foreach (byte value in DepthBytes)
        {
            writer.Write(value, 8);
        }

        // The quantization parameter 1 for all bands and components.
        for (int band = 0; band < (Bands switch { 3 => 1, 2 => 2, _ => 3 }); band++)
        {
            writer.Write(1, band == 0 ? 1 : 2);
            if (components > 1)
            {
                writer.Write(0, 2);
            }

            writer.Write(1, 8);
        }

        writer.Align();
    }

    private IEnumerable<byte[]> EncodeTile(List<PlaneEncoder> planes, int left, int top, int width, int height)
    {
        int bands = 4 - Bands;
        int count = Frequency ? bands : 1;
        BitWriter[] writers = [.. Enumerable.Range(0, count).Select(static _ => new BitWriter())];
        BitWriter For(int band)
        {
            return writers[Frequency ? band : 0];
        }

        foreach (BitWriter writer in writers)
        {
            writer.Write(1, 24);
            writer.Write(0, 8);
        }

        if (Trim > 0)
        {
            For(bands - 1).Write(Trim, 4);
        }

        foreach (PlaneEncoder plane in planes)
        {
            plane.StartTile();
        }

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                foreach (PlaneEncoder plane in planes)
                {
                    plane.EncodeMacroblock(left + x, top + y, x, y, width, For, Frequency);
                }
            }
        }

        foreach (BitWriter writer in writers)
        {
            writer.Align();
            yield return writer.ToArray();
        }
    }

    /// <summary>Bits, the most significant one first.</summary>
    internal sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _free;

        internal void Write(long value, int count)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                if (_free == 0)
                {
                    _bytes.Add(0);
                    _free = 8;
                }

                _free--;
                _bytes[^1] |= (byte)(((value >> i) & 1) << _free);
            }
        }

        internal void Write(string code)
        {
            foreach (char bit in code)
            {
                Write(bit - '0', 1);
            }
        }

        internal void Align()
        {
            _free = 0;
        }

        internal byte[] ToArray()
        {
            return [.. _bytes];
        }
    }

    /// <summary>A code that changes between tables; the weights are the bits that a neighbouring table would save.</summary>
    private sealed class Code(params string[] tables)
    {
        private readonly string[][] _tables = [.. tables.Select(static table => table.Split(' '))];
        private int _table;
        private int _down;
        private int _up;

        internal void Reset()
        {
            _table = _tables.Length > 2 ? 1 : 0;
            _down = 0;
            _up = 0;
        }

        internal void Write(BitWriter writer, int value)
        {
            writer.Write(_tables[_table][value]);
            if (_tables.Length == 2)
            {
                _down += _tables[0][value].Length - _tables[1][value].Length;
                _up = _down;
                return;
            }

            // Between two tables there is one set of weights; at the first and the last table both sums take the only one.
            int lower = Math.Max(_table - 1, 0);
            int upper = Math.Min(_table, _tables.Length - 2);
            _down += _tables[lower][value].Length - _tables[lower + 1][value].Length;
            _up += _tables[upper][value].Length - _tables[upper + 1][value].Length;
        }

        internal void Adapt()
        {
            int step = _down < -8 && _table > 0 ? -1 : _up > 8 && _table < _tables.Length - 1 ? 1 : 0;
            _table += step;
            _down = step != 0 ? 0 : Math.Clamp(_down, -64, 64);
            _up = step != 0 ? 0 : Math.Clamp(_up, -64, 64);
        }
    }

    private sealed class BlockCode
    {
        private static readonly string[] s_first =
        [
            "00001 000001 0000000 0000001 00100 010 00101 1 00110 0001 00111 011", "0010 00010 000000 000001 0011 010 00011 11 011 100 00001 101",
            "11 001 0000000 0000001 00001 010 0000010 011 100 101 0000011 0001", "001 11 0000000 00001 00010 010 0000001 011 00011 100 000001 101",
            "010 1 0000001 0001 0000010 011 00000000 0010 0000011 0011 00000001 00001",
        ];

        private static readonly string[] s_next = ["1 00000 001 00001 01 0001", "01 0000 10 0001 11 001", "0000 0001 01 10 11 001", "00000 00001 01 1 0001 001"];

        private readonly Code[] _first = [new(s_first), new(s_first)];
        private readonly Code[] _next = [new(s_next), new(s_next), new(s_next), new(s_next)];
        private readonly Code[] _levels = [Levels(), Levels()];

        internal static Code Levels()
        {
            return new Code("01 10 11 001 0001 00000 00001", "1 01 001 0001 00001 000000 000001");
        }

        internal static void WriteLevel(BitWriter writer, Code code, int level)
        {
            int[] starts = [2, 3, 4, 6, 10, 14, 18];
            int[] bits = [0, 0, 1, 2, 2, 2];
            int index = Array.FindLastIndex(starts, start => level >= start);
            code.Write(writer, index);
            if (index < 6)
            {
                writer.Write(level - starts[index], bits[index]);
                return;
            }

            int length = BitOperations.Log2((uint)level - 2);
            writer.Write(Math.Min(length - 4, 15), 4);
            if (length >= 19)
            {
                writer.Write(Math.Min(length - 19, 3), 2);
                if (length >= 22)
                {
                    writer.Write(length - 22, 3);
                }
            }

            writer.Write(level - 2 - (1L << length), length);
        }

        internal void Each(Action<Code> action)
        {
            Array.ForEach(_first, action);
            Array.ForEach(_next, action);
            Array.ForEach(_levels, action);
        }

        /// <summary>DECODE_BLOCK( ) undone, for a list of coefficients in the order of the scan.</summary>
        internal void Write(BitWriter writer, int chroma, int location, List<(int Place, int Value)> coefficients)
        {
            int context = 0;
            int previous = location - 1;
            for (int k = 0; k < coefficients.Count; k++)
            {
                (int place, int value) = coefficients[k];
                int run = place - previous - 1;
                int next = k + 1 == coefficients.Count ? 0 : coefficients[k + 1].Place == place + 1 ? 1 : 2;
                int level = Math.Abs(value);
                int large = level > 1 ? 1 : 0;
                if (k == 0)
                {
                    int adjacent = run == 0 ? 1 : 0;
                    _first[chroma].Write(writer, adjacent | (large << 1) | (next << 2));
                    context = adjacent & next;
                }
                else
                {
                    if (run > 0)
                    {
                        WriteRun(writer, run, 15 - location);
                    }

                    location += run + 1;
                    if (location < 15)
                    {
                        _next[(chroma * 2) + context].Write(writer, large | (next << 1));
                    }
                    else
                    {
                        writer.Write(location == 15 ? ((string[])["0", "110", "10", "111"])[large | (next << 1)] : large == 0 ? "0" : "1");
                    }

                    context &= next;
                }

                writer.Write(value < 0 ? 1 : 0, 1);
                if (large != 0)
                {
                    WriteLevel(writer, _levels[context], level);
                }

                if (k == 0)
                {
                    if (run > 0)
                    {
                        WriteRun(writer, run, 15 - location);
                    }

                    location += run + 1;
                }

                previous = place;
            }
        }

        private static void WriteRun(BitWriter writer, int run, int longest)
        {
            if (longest < 5)
            {
                string[] codes = longest switch { 2 => ["1", "0"], 3 => ["1", "01", "00"], 4 => ["1", "01", "001", "000"], _ => [string.Empty] };
                writer.Write(codes[run - 1]);
                return;
            }

            int[] starts = longest < 7 ? [1, 2, 3, 4, 5] : [1, 2, 3, 5, 7];
            int[] bits = longest < 7 ? [0, 0, 0, 0, 1] : longest < 11 ? [0, 0, 1, 1, 2] : [0, 0, 1, 1, 3];
            int index = Array.FindLastIndex(starts, start => run >= start);
            writer.Write(((string[])["1", "01", "001", "0000", "0001"])[index]);
            writer.Write(run - starts[index], bits[index]);
        }
    }

    /// <summary>The number of low bits that are sent apart (clause 8.12).</summary>
    private sealed class Model(int start, int lumaWeight, double chromaWeight)
    {
        private readonly int[] _state = new int[2];

        internal int[] Bits { get; } = new int[2];

        internal void Reset()
        {
            _state.AsSpan().Clear();
            Bits.AsSpan().Fill(start);
        }

        internal void Update(int luma, int chroma)
        {
            int[] means = [luma * lumaWeight, (int)Math.Floor(chroma * chromaWeight)];
            for (int i = 0; i < 2; i++)
            {
                int delta = (means[i] - 70) >> 2;
                if (delta <= -8)
                {
                    _state[i] += Math.Max(delta + 4, -16);
                    if (_state[i] < -8)
                    {
                        _state[i] = Bits[i] == 0 ? -8 : 0;
                        Bits[i] = Math.Max(Bits[i] - 1, 0);
                    }
                }
                else if (delta >= 8)
                {
                    _state[i] += Math.Min(delta - 4, 15);
                    if (_state[i] > 8)
                    {
                        _state[i] = Bits[i] == 15 ? 8 : 0;
                        Bits[i] = Math.Min(Bits[i] + 1, 15);
                    }
                }
            }
        }
    }

    private sealed class Scan(params int[] start)
    {
        private readonly int[] _totals = new int[16];
        private int[] _order = [];

        internal int[] Order => _order;

        internal void Reset()
        {
            _order = [0, .. start];
        }

        internal void ResetTotals()
        {
            for (int i = 1; i < 16; i++)
            {
                _totals[i] = 34 - (2 * i);
            }
        }

        internal void Use(int place)
        {
            _totals[place]++;
            if (place > 1 && _totals[place] > _totals[place - 1])
            {
                (_totals[place], _totals[place - 1]) = (_totals[place - 1], _totals[place]);
                (_order[place], _order[place - 1]) = (_order[place - 1], _order[place]);
            }
        }
    }

    private sealed class PlaneEncoder
    {
        private static readonly int[] s_hierarchy = [0, 1, 4, 5, 2, 3, 6, 7, 8, 9, 12, 13, 10, 11, 14, 15];
        private static readonly int[] s_permutation = [0, 8, 4, 13, 2, 15, 3, 14, 1, 12, 5, 9, 7, 11, 6, 10];

        // The patterns of four blocks by the number of their class, with the bits that choose one of a class.
        private static readonly int[][] s_patterns = [[0], [1, 2, 4, 8], [3, 12], [5, 6, 9, 10], [7, 11, 13, 14], [15]];
        private static readonly string[] s_ternary = ["1", "01", "00"];

        private readonly InternalColor _color;
        private readonly int[][] _samples;
        private readonly int _columns;
        private readonly int _rows;
        private readonly int _bands;
        private readonly int _trim;

        // The coefficients before the prediction: DC and lowpass of each macroblock and component.
        private readonly int[,][] _low;
        private readonly int[,] _patterns;

        private readonly Code[] _dcLevels = [BlockCode.Levels(), BlockCode.Levels()];
        private readonly BlockCode _lowpass = new();
        private readonly BlockCode _highpass = new();
        private readonly Code _groups = new("1 01 001 0000 0001", "1 000 001 010 011");
        private readonly Code _blocks;
        private readonly Model _dcModel;
        private readonly Model _lowpassModel;
        private readonly Model _highpassModel;
        private readonly Scan _lowpassScan = new(4, 1, 5, 8, 2, 9, 6, 12, 3, 10, 13, 7, 14, 11, 15);
        private readonly Scan _horizontalScan = new(4, 1, 5, 8, 2, 9, 6, 12, 3, 10, 13, 7, 14, 11, 15);
        private readonly Scan _verticalScan = new(1, 2, 5, 4, 3, 6, 9, 8, 7, 12, 15, 13, 10, 11, 14);
        private readonly int[] _state = new int[2];
        private readonly int[] _ones = new int[2];
        private readonly int[] _zeros = new int[2];
        private int _countZero;
        private int _countMax;

        internal PlaneEncoder(InternalColor color, int[][] planes, int columns, int rows, int bands, int trim)
        {
            _color = color;
            _samples = [.. planes.Select(static plane => (int[])plane.Clone())];
            _columns = columns;
            _rows = rows;
            _bands = bands;
            _trim = trim;
            _low = new int[columns * rows, planes.Length][];
            _patterns = new int[columns * rows, planes.Length];
            _blocks = IsYuv
                ? new("010 00000 0010 00001 00010 1 011 00011 0011", "1 001 010 0001 000001 011 00001 0000000 0000001")
                : new("1 01 001 0000 0001", "1 000 001 010 011");

            // Table 116.
            (int dc, double low, double high) = color switch
            {
                InternalColor.Luma => (0, 0, 0),
                InternalColor.Yuv420 => (120, 37, 2),
                InternalColor.Yuv422 => (120, 18, 1),
                _ => planes.Length switch { 2 => (240, 12, 1.0), 3 => (120, 6, 8 / 16.0), _ => (80, 4, 5 / 16.0) },
            };
            _dcModel = new(8, 240, dc);
            _lowpassModel = new(4, 12, low);
            _highpassModel = new(0, 1, high);
        }

        private bool IsYuv => _color is InternalColor.Yuv420 or InternalColor.Yuv422 or InternalColor.Yuv444;

        private bool IsHalf => _color is InternalColor.Yuv420 or InternalColor.Yuv422;

        /// <summary>The filters and transforms of clause 9.9 undone.</summary>
        internal void Transform(int overlap, int[] widths, int[] heights)
        {
            for (int i = 0; i < _samples.Length; i++)
            {
                int across = BlockColumns(i);
                int down = BlockRows(i);
                int stride = _columns * across * 4;
                int[] samples = _samples[i];
                if (overlap > 0)
                {
                    Filter(samples, stride, 1, widths, heights, across * 4, down * 4, half: false);
                }

                for (int y = 0; y < _rows * down * 4; y += 4)
                {
                    for (int x = 0; x < stride; x += 4)
                    {
                        Transform4x4(samples, (y * stride) + x, 1, stride);
                    }
                }

                if (overlap > 1)
                {
                    Filter(samples, stride, 4, widths, heights, across, down, half: across == 2);
                }

                for (int row = 0; row < _rows; row++)
                {
                    for (int column = 0; column < _columns; column++)
                    {
                        int origin = (row * down * 4 * stride) + (column * across * 4);
                        if (across == 4)
                        {
                            Transform4x4(samples, origin, 4, stride * 4);
                        }
                        else
                        {
                            TransformHalf(samples, origin, stride * 4, down);
                        }

                        int[] low = new int[16];
                        for (int k = 0; k < across * down; k++)
                        {
                            low[k] = samples[origin + (k / across * 4 * stride) + (k % across * 4)];
                        }

                        _low[(row * _columns) + column, i] = low;
                    }
                }
            }
        }

        internal void StartTile()
        {
            Array.ForEach(_dcLevels, static code => code.Reset());
            _lowpass.Each(static code => code.Reset());
            _highpass.Each(static code => code.Reset());
            _groups.Reset();
            _blocks.Reset();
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
                _state[i] = 0;
                _ones[i] = -4;
                _zeros[i] = 4;
            }
        }

        internal void EncodeMacroblock(int column, int row, int x, int y, int tileWidth, Func<int, BitWriter> writers, bool frequency)
        {
            bool starts = x % 16 == 0;
            bool adapts = starts || x == tileWidth - 1;
            int at = (row * _columns) + column;
            int mode = EncodeDc(writers(0), at, x, y);
            if (adapts)
            {
                Array.ForEach(_dcLevels, static code => code.Adapt());
            }

            if (_bands == 3)
            {
                return;
            }

            if (starts)
            {
                _lowpassScan.ResetTotals();
                _horizontalScan.ResetTotals();
                _verticalScan.ResetTotals();
            }

            EncodeLowpass(writers(1), at, mode);
            if (adapts)
            {
                _lowpass.Each(static code => code.Adapt());
            }

            if (_bands == 2)
            {
                return;
            }

            EncodeHighpass(writers(2), _bands == 0 ? writers(3) : null, at, x, y, frequency);
            if (adapts)
            {
                _highpass.Each(static code => code.Adapt());
                _groups.Adapt();
                _blocks.Adapt();
            }
        }

        private static void Transform4x4(int[] samples, int origin, int right, int down)
        {
            int[] c = new int[16];
            for (int i = 0; i < 16; i++)
            {
                c[i] = samples[origin + ((i >> 2) * down) + ((i & 3) * right)];
            }

            Hadamard(ref c[4], ref c[7], ref c[8], ref c[11], 0);
            Hadamard(ref c[1], ref c[2], ref c[13], ref c[14], 0);
            Hadamard(ref c[5], ref c[6], ref c[9], ref c[10], 0);
            Hadamard(ref c[0], ref c[3], ref c[12], ref c[15], 0);
            OddOdd(ref c[10], ref c[11], ref c[14], ref c[15]);
            Odd(ref c[8], ref c[12], ref c[9], ref c[13]);
            Odd(ref c[2], ref c[3], ref c[6], ref c[7]);
            Hadamard(ref c[0], ref c[1], ref c[4], ref c[5], 1);
            for (int i = 0; i < 16; i++)
            {
                samples[origin + ((i >> 2) * down) + ((i & 3) * right)] = c[s_permutation[i]];
            }
        }

        private static void TransformHalf(int[] samples, int origin, int down, int rows)
        {
            for (int y = 0; y < rows; y += 2)
            {
                int at = origin + (y * down);
                (samples[at + 4], samples[at + down]) = (samples[at + down], samples[at + 4]);
                if (y == 0)
                {
                    Hadamard(ref samples[at], ref samples[at + 4], ref samples[at + down], ref samples[at + down + 4], 0);
                }
                else
                {
                    Hadamard(ref samples[at], ref samples[at + down], ref samples[at + 4], ref samples[at + down + 4], 0);
                }
            }

            if (rows == 4)
            {
                ref int first = ref samples[origin];
                ref int second = ref samples[origin + (down * 2)];
                second -= first;
                first += (second + 1) >> 1;
            }
        }

        // Its own inverse.
        private static void Hadamard(ref int a, ref int b, ref int c, ref int d, int round)
        {
            a += d;
            b -= c;
            int half = (a - b + round) >> 1;
            (c, d) = (half - d, half - c);
            a -= d;
            b += c;
        }

        private static void Odd(ref int a, ref int b, ref int c, ref int d)
        {
            a += d;
            b -= c;
            d = ((a + 1) >> 1) - d;
            c += (b + 1) >> 1;
            d -= ((3 * c) + 4) >> 3;
            c += ((3 * d) + 4) >> 3;
            b -= ((3 * a) + 4) >> 3;
            a += ((3 * b) + 4) >> 3;
            c -= (a + 1) >> 1;
            d += b >> 1;
            a += c;
            b -= d;
        }

        private static void OddOdd(ref int a, ref int b, ref int c, ref int d)
        {
            b = -b;
            c = -c;
            d += a;
            c -= b;
            int first = d >> 1;
            int second = c >> 1;
            a -= first;
            b += second;
            a += ((b * 3) + 4) >> 3;
            b -= ((a * 3) + 3) >> 2;
            a += ((b * 3) + 3) >> 3;
            b -= second;
            a += first;
            c += b;
            d -= a;
        }

        private static void Filter(int[] samples, int stride, int step, int[] widths, int[] heights, int across, int down, bool half)
        {
            ref int At(int x, int y)
            {
                return ref samples[(y * stride * step) + (x * step)];
            }

            int top = 0;
            foreach (int height in heights)
            {
                int bottom = top + (height * down);
                int left = 0;
                foreach (int width in widths)
                {
                    int right = left + (width * across);
                    if (half)
                    {
                        Half(left, top, right - 1, bottom - 1);
                    }
                    else
                    {
                        Full(left, top, right, bottom);
                    }

                    left = right;
                }

                top = bottom;
            }

            void Full(int left, int top, int right, int bottom)
            {
                foreach ((int x, int y) in (ReadOnlySpan<(int, int)>)[(left, top), (right - 2, top), (left, bottom - 2), (right - 2, bottom - 2)])
                {
                    Pre4(ref At(x, y), ref At(x + 1, y), ref At(x, y + 1), ref At(x + 1, y + 1));
                }

                for (int x = left + 2; x < right - 2; x += 4)
                {
                    foreach (int y in (ReadOnlySpan<int>)[top, top + 1, bottom - 2, bottom - 1])
                    {
                        Pre4(ref At(x, y), ref At(x + 1, y), ref At(x + 2, y), ref At(x + 3, y));
                    }
                }

                for (int y = top + 2; y < bottom - 2; y += 4)
                {
                    foreach (int x in (ReadOnlySpan<int>)[left, left + 1, right - 2, right - 1])
                    {
                        Pre4(ref At(x, y), ref At(x, y + 1), ref At(x, y + 2), ref At(x, y + 3));
                    }

                    for (int x = left + 2; x < right - 2; x += 4)
                    {
                        Pre4x4(samples, (y * stride * step) + (x * step), step, stride * step);
                    }
                }
            }

            void Half(int left, int top, int right, int bottom)
            {
                At(right, bottom) -= At(right - 1, bottom);
                At(left, bottom) -= At(left + 1, bottom);
                At(right, top) -= At(right - 1, top);
                At(left, top) -= At(left + 1, top);
                for (int x = left + 1; x < right; x += 2)
                {
                    Pre2(ref At(x, top), ref At(x + 1, top));
                    Pre2(ref At(x, bottom), ref At(x + 1, bottom));
                }

                for (int y = top + 1; y < bottom; y += 2)
                {
                    Pre2(ref At(left, y), ref At(left, y + 1));
                    Pre2(ref At(right, y), ref At(right, y + 1));
                    for (int x = left + 1; x < right; x += 2)
                    {
                        Pre2x2(ref At(x, y), ref At(x + 1, y), ref At(x, y + 1), ref At(x + 1, y + 1));
                    }
                }

                At(right, bottom) += At(right - 1, bottom);
                At(left, bottom) += At(left + 1, bottom);
                At(right, top) += At(right - 1, top);
                At(left, top) += At(left + 1, top);
            }
        }

        private static void Pre4x4(int[] samples, int origin, int right, int down)
        {
            int[] c = new int[16];
            for (int i = 0; i < 16; i++)
            {
                c[i] = samples[origin + ((i >> 2) * down) + ((i & 3) * right)];
            }

            HadamardPre(ref c[5], ref c[6], ref c[9], ref c[10]);
            HadamardPre(ref c[4], ref c[7], ref c[8], ref c[11]);
            HadamardPre(ref c[1], ref c[2], ref c[13], ref c[14]);
            HadamardPre(ref c[0], ref c[3], ref c[12], ref c[15]);
            Scale(ref c[5], ref c[10]);
            Scale(ref c[4], ref c[11]);
            Scale(ref c[1], ref c[14]);
            Scale(ref c[0], ref c[15]);
            OddOddPre(ref c[10], ref c[11], ref c[14], ref c[15]);
            Rotate(ref c[6], ref c[2]);
            Rotate(ref c[7], ref c[3]);
            Rotate(ref c[9], ref c[8]);
            Rotate(ref c[13], ref c[12]);
            Hadamard(ref c[5], ref c[6], ref c[9], ref c[10], 0);
            Hadamard(ref c[4], ref c[7], ref c[8], ref c[11], 0);
            Hadamard(ref c[1], ref c[2], ref c[13], ref c[14], 0);
            Hadamard(ref c[0], ref c[3], ref c[12], ref c[15], 0);
            for (int i = 0; i < 16; i++)
            {
                samples[origin + ((i >> 2) * down) + ((i & 3) * right)] = c[i];
            }
        }

        private static void Pre4(ref int a, ref int b, ref int c, ref int d)
        {
            b += c;
            a += d;
            c -= (b + 1) >> 1;
            d -= (a + 1) >> 1;
            Rotate(ref c, ref d);
            c = -c;
            d = -d;
            b -= c;
            a -= d;
            c += b >> 1;
            d += a >> 1;
            b -= ((c * 3) + 4) >> 3;
            a -= ((d * 3) + 4) >> 3;
            Scale(ref b, ref c);
            Scale(ref a, ref d);
            c += (b + 1) >> 1;
            d += (a + 1) >> 1;
            b -= c;
            a -= d;
        }

        private static void Pre2x2(ref int a, ref int b, ref int c, ref int d)
        {
            b += c;
            a += d;
            c -= (b + 1) >> 1;
            d -= (a + 1) >> 1;
            Pre2(ref a, ref b);
            c += (b + 1) >> 1;
            d += (a + 1) >> 1;
            b -= c;
            a -= d;
        }

        private static void Pre2(ref int a, ref int b)
        {
            b -= (a + 2) >> 2;
            a -= b >> 13;
            a -= b >> 9;
            a -= b >> 5;
            a -= (b + 1) >> 1;
            b -= (a + 2) >> 2;
        }

        private static void Rotate(ref int a, ref int b)
        {
            b -= (a + 1) >> 1;
            a += (b + 1) >> 1;
        }

        private static void Scale(ref int a, ref int b)
        {
            b += a >> 10;
            b -= a >> 7;
            b -= (a * 3) >> 4;
            a -= (b * 3) >> 3;
            b = (a >> 1) - b;
            a -= b;
        }

        private static void HadamardPre(ref int a, ref int b, ref int c, ref int d)
        {
            b -= c;
            a += d;
            (c, d) = (d, c);
            c = ((a - b) >> 1) - c;
            d += b >> 1;
            a -= ((d * 3) + 4) >> 3;
            b += c;
        }

        private static void OddOddPre(ref int a, ref int b, ref int c, ref int d)
        {
            d += a;
            c -= b;
            int first = d >> 1;
            int second = c >> 1;
            a -= first;
            b += second;
            a += ((b * 3) + 4) >> 3;
            b -= ((a * 3) + 2) >> 2;
            a += ((b * 3) + 6) >> 3;
            b -= second;
            a += first;
            c += b;
            d -= a;
        }

        private int BlockColumns(int component)
        {
            return component > 0 && IsHalf ? 2 : 4;
        }

        private int BlockRows(int component)
        {
            return component > 0 && _color == InternalColor.Yuv420 ? 2 : 4;
        }

        private int EncodeDc(BitWriter writer, int at, int x, int y)
        {
            int mode = (x, y) switch { (0, 0) => 3, (0, _) => 1, (_, 0) => 0, _ => ChooseDcMode(at) };
            int[] rest = new int[_samples.Length];
            for (int i = 0; i < rest.Length; i++)
            {
                rest[i] = _low[at, i][0] - (mode switch
                {
                    0 => _low[at - 1, i][0],
                    1 => _low[at - _columns, i][0],
                    2 => (_low[at - 1, i][0] + _low[at - _columns, i][0] + (i > 0 && IsHalf ? 1 : 0)) >> 1,
                    _ => 0,
                });
            }

            int[] present = [.. rest.Select((value, i) => Math.Abs(value) >> _dcModel.Bits[Math.Min(i, 1)] != 0 ? 1 : 0)];
            if (IsYuv)
            {
                writer.Write(((string[])["10", "001", "00001", "0001", "11", "010", "00000", "011"])[(present[0] * 4) + (present[1] * 2) + present[2]]);
            }

            for (int i = 0; i < rest.Length; i++)
            {
                int bits = _dcModel.Bits[Math.Min(i, 1)];
                int size = Math.Abs(rest[i]);
                if (!IsYuv)
                {
                    writer.Write(present[i], 1);
                }

                if (present[i] != 0)
                {
                    BlockCode.WriteLevel(writer, _dcLevels[IsYuv ? Math.Min(i, 1) : 0], (size >> bits) + 1);
                }

                writer.Write(size & ((1 << bits) - 1), bits);
                if (size != 0)
                {
                    writer.Write(rest[i] < 0 ? 1 : 0, 1);
                }
            }

            _dcModel.Update(present[0], present.Skip(1).Sum());
            return mode;
        }

        private int ChooseDcMode(int at)
        {
            long across = 0;
            long down = 0;
            int components = _color is InternalColor.Luma or InternalColor.Components ? 1 : 3;
            for (int i = 0; i < components; i++)
            {
                int corner = _low[at - _columns - 1, i][0];
                int weight = i > 0 || components == 1 ? 1 : _color switch { InternalColor.Yuv420 => 8, InternalColor.Yuv422 => 4, _ => 2 };
                across += weight * Math.Abs((long)corner - _low[at - 1, i][0]);
                down += weight * Math.Abs((long)corner - _low[at - _columns, i][0]);
            }

            return across * 4 < down ? 1 : down * 4 < across ? 0 : 2;
        }

        private void EncodeLowpass(BitWriter writer, int at, int mode)
        {
            int[][] rest = [.. Enumerable.Range(0, _samples.Length).Select(i => (int[])_low[at, i].Clone())];
            for (int i = 0; i < rest.Length; i++)
            {
                int[]? left = mode == 0 ? _low[at - 1, i] : null;
                int[]? above = mode == 1 ? _low[at - _columns, i] : null;
                (int Place, int[]? From, int Source)[] predictions = (i > 0, _color) switch
                {
                    (true, InternalColor.Yuv420) => [(2, left, 2), (1, above, 1)],
                    (true, InternalColor.Yuv422) => [(4, left, 4), (2, left, 2), (6, left, 6), (4, above, 4), (1, above, 5), (5, above is null ? null : _low[at, i], 1)],
                    _ => [(4, left, 4), (8, left, 8), (12, left, 12), (1, above, 1), (2, above, 2), (3, above, 3)],
                };
                foreach ((int place, int[]? from, int source) in predictions)
                {
                    rest[i][place] -= from?[source] ?? 0;
                }
            }

            int groups = IsHalf ? 2 : rest.Length;
            var lists = new List<(int Place, int Value)>[groups];
            for (int i = 0; i < groups; i++)
            {
                lists[i] = List(i);
            }

            WriteLowpassPattern(writer, [.. lists.Select(static list => list.Count > 0 ? 1 : 0)]);
            for (int i = 0; i < groups; i++)
            {
                int bits = _lowpassModel.Bits[Math.Min(i, 1)];
                bool joint = i > 0 && IsHalf;
                if (lists[i].Count > 0)
                {
                    // The component before this one may have changed the order of the scan.
                    lists[i] = List(i);
                    _lowpass.Write(writer, Math.Min(i, 1), !joint ? 1 : _color == InternalColor.Yuv420 ? 10 : 2, lists[i]);
                    foreach ((int place, _) in lists[i])
                    {
                        if (!joint)
                        {
                            _lowpassScan.Use(place);
                        }
                    }
                }

                if (bits == 0)
                {
                    continue;
                }

                for (int k = 1; k < (joint ? BlockRows(1) * 2 : 16); k++)
                {
                    foreach (int component in (int[])(joint ? [1, 2] : [i]))
                    {
                        WriteLowBits(writer, rest[component][joint ? Half(k) : ((k & 3) << 2) | (k >> 2)], bits, 0);
                    }
                }
            }

            _lowpassModel.Update(lists[0].Count, lists.Skip(1).Sum(static list => list.Count));

            List<(int Place, int Value)> List(int group)
            {
                List<(int Place, int Value)> list = [];
                foreach ((int place, int component, int target) in LowpassOrder(group))
                {
                    int value = rest[component][target];
                    int size = Math.Abs(value) >> _lowpassModel.Bits[Math.Min(group, 1)];
                    if (size != 0)
                    {
                        list.Add((place, value < 0 ? -size : size));
                    }
                }

                return list;
            }
        }

        // The coefficients in the order in which their codes come: the place for the runs, the component and the place in the block.
        private IEnumerable<(int Place, int Component, int Target)> LowpassOrder(int group)
        {
            if (group == 0 || !IsHalf)
            {
                int[] order = [.. _lowpassScan.Order];
                for (int place = 1; place < 16; place++)
                {
                    yield return (place, group, order[place]);
                }

                yield break;
            }

            bool quarter = _color == InternalColor.Yuv420;
            int[] remap = quarter ? [1, 2, 3] : [4, 1, 2, 3, 5, 6, 7];
            for (int k = 0; k < remap.Length * 2; k++)
            {
                yield return (k + (quarter ? 10 : 2), (k & 1) + 1, Half(remap[k >> 1]));
            }
        }

        private static int Half(int index)
        {
            return ((int[])[0, 2, 1, 3, 4, 6, 5, 7])[index];
        }

        private void WriteLowpassPattern(BitWriter writer, int[] present)
        {
            if (!IsYuv)
            {
                Array.ForEach(present, bit => writer.Write(bit, 1));
                return;
            }

            int pattern = present.Select(static (bit, i) => bit << i).Sum();
            int most = (1 << present.Length) - 1;
            if (_countZero <= 0 || _countMax < 0)
            {
                string[] codes = most == 7 ? ["0", "100", "1010", "1011", "1100", "1101", "1110", "1111"] : ["0", "10", "110", "111"];
                writer.Write(codes[_countMax < _countZero ? most - pattern : pattern]);
            }
            else
            {
                writer.Write(pattern, present.Length);
            }

            _countZero = Math.Clamp(_countZero + (pattern == 0 ? -3 : 1), -8, 7);
            _countMax = Math.Clamp(_countMax + (pattern == most ? -3 : 1), -8, 7);
        }

        private static void WriteLowBits(BitWriter writer, int value, int bits, int trim)
        {
            if (bits <= trim)
            {
                return;
            }

            int size = Math.Abs(value);
            int low = (size & ((1 << bits) - 1)) >> trim;
            writer.Write(low, bits - trim);
            if (size >> bits == 0 && low != 0)
            {
                writer.Write(value < 0 ? 1 : 0, 1);
            }
        }

        private int ChooseHighpassMode(int at)
        {
            long across = 0;
            long down = 0;
            for (int i = 0; i < (_color is InternalColor.Luma or InternalColor.Components ? 1 : 3); i++)
            {
                (int[] right, int[] below) = (i, _color) switch
                {
                    (0, _) => ((int[])[1, 2, 3], (int[])[4, 8, 12]),
                    (_, InternalColor.Yuv420) => ([1], [2]),
                    (_, InternalColor.Yuv422) => ([1, 5], [2, 6]),
                    _ => ([1], [4]),
                };
                across += right.Sum(k => (long)Math.Abs(_low[at, i][k]));
                down += below.Sum(k => (long)Math.Abs(_low[at, i][k]));
            }

            return across * 4 < down ? 0 : down * 4 < across ? 1 : 2;
        }

        private void EncodeHighpass(BitWriter writer, BitWriter? flexbits, int at, int x, int y, bool frequency)
        {
            int mode = ChooseHighpassMode(at);
            Scan scan = mode == 1 ? _verticalScan : _horizontalScan;
            int[][][] blocks = new int[_samples.Length][][];
            for (int i = 0; i < blocks.Length; i++)
            {
                int across = BlockColumns(i);
                int count = across * BlockRows(i);
                int stride = _columns * across * 4;
                int origin = (at / _columns * BlockRows(i) * 4 * stride) + (at % _columns * across * 4);
                blocks[i] = new int[count][];
                int pattern = 0;
                for (int b = 0; b < count; b++)
                {
                    int place = count == 16 ? s_hierarchy[b] : b;
                    int from = origin + (place / across * 4 * stride) + (place % across * 4);
                    int[] block = new int[16];
                    for (int k = 1; k < 16; k++)
                    {
                        int sample = from + ((k >> 2) * stride) + (k & 3);
                        block[k] = _samples[i][sample];
                        if (mode == 0 && (k & 3) == 0 && place % across > 0)
                        {
                            block[k] -= _samples[i][sample - 4];
                        }
                        else if (mode == 1 && k < 4 && place >= across)
                        {
                            block[k] -= _samples[i][sample - (stride * 4)];
                        }

                        pattern |= Math.Abs(block[k]) >> _highpassModel.Bits[Math.Min(i, 1)] != 0 ? 1 << b : 0;
                    }

                    blocks[i][b] = block;
                }

                _patterns[at, i] = pattern;
            }

            WritePatterns(writer, at, x, y);
            int[] sums = new int[2];
            for (int i = 0; i < blocks.Length; i++)
            {
                int chroma = Math.Min(i, 1);
                int bits = _highpassModel.Bits[chroma];
                foreach (int[] block in blocks[i])
                {
                    List<(int Place, int Value)> list = [];
                    for (int place = 1; place < 16; place++)
                    {
                        int value = block[scan.Order[place]];
                        int size = Math.Abs(value) >> bits;
                        if (size != 0)
                        {
                            list.Add((place, value < 0 ? -size : size));
                        }
                    }

                    _highpass.Write(writer, chroma, 1, list);
                    list.ForEach(entry => scan.Use(entry.Place));
                    sums[chroma] += list.Count;
                    if (flexbits is not null && !frequency)
                    {
                        WriteFlexbits(flexbits, block, bits);
                    }
                }
            }

            if (flexbits is not null && frequency)
            {
                for (int i = 0; i < blocks.Length; i++)
                {
                    Array.ForEach(blocks[i], block => WriteFlexbits(flexbits, block, _highpassModel.Bits[Math.Min(i, 1)]));
                }
            }

            _highpassModel.Update(sums[0], sums[1]);
        }

        private void WriteFlexbits(BitWriter writer, int[] block, int bits)
        {
            for (int k = 1; k < 16; k++)
            {
                WriteLowBits(writer, block[((k & 3) << 2) | (k >> 2)], bits, _trim);
            }
        }

        private void WritePatterns(BitWriter writer, int at, int x, int y)
        {
            int[] rest = new int[_samples.Length];
            for (int i = 0; i < rest.Length; i++)
            {
                int count = BlockColumns(i) * BlockRows(i);
                int neighbour = x > 0 ? _patterns[at - 1, i] >> (count == 16 ? 5 : 1) : y > 0 ? _patterns[at - _columns, i] >> (count switch { 16 => 10, 8 => 6, _ => 2 }) : 1;
                rest[i] = UndoPrediction(_patterns[at, i], Math.Min(i, 1), count, neighbour & 1);
            }

            for (int i = 0; i < (IsYuv ? 1 : rest.Length); i++)
            {
                int[] luma = [.. Enumerable.Range(0, 4).Select(g => (rest[i] >> (g * 4)) & 15)];
                int[][] chroma = [.. Enumerable.Range(0, 4).Select(g => IsYuv ? (int[])[ChromaGroup(rest[1], g), ChromaGroup(rest[2], g)] : [0, 0])];
                int groups = Enumerable.Range(0, 4).Where(g => luma[g] != 0 || chroma[g][0] != 0 || chroma[g][1] != 0).Sum(static g => 1 << g);
                _groups.Write(writer, BitOperations.PopCount((uint)groups));
                WriteRefinement(writer, groups);
                for (int g = 0; g < 4; g++)
                {
                    if (((groups >> g) & 1) == 0)
                    {
                        continue;
                    }

                    int kind = Array.FindIndex(s_patterns, set => set.Contains(luma[g]));
                    int both = (chroma[g][0] != 0 ? 1 : 0) + (chroma[g][1] != 0 ? 2 : 0);
                    _blocks.Write(writer, both == 0 ? kind - 1 : Math.Min(kind + 5, 8));
                    if (both != 0)
                    {
                        writer.Write(s_ternary[both - 1]);
                        if (kind >= 3)
                        {
                            writer.Write(s_ternary[kind - 3]);
                        }
                    }

                    writer.Write(Array.IndexOf(s_patterns[kind], luma[g]), BitOperations.Log2((uint)s_patterns[kind].Length));
                    foreach (int part in chroma[g])
                    {
                        if (part != 0 && _color == InternalColor.Yuv444)
                        {
                            writer.Write(((string[])["1", "01", "000", "001"])[BitOperations.PopCount((uint)part) - 1]);
                            WriteRefinement(writer, part);
                        }
                        else if (part != 0 && _color == InternalColor.Yuv422)
                        {
                            writer.Write(s_ternary[part - 1]);
                        }
                    }
                }
            }
        }

        // The blocks of a component in one of the four groups: four of 4:4:4, an upper and a lower one of 4:2:2, one of 4:2:0.
        private int ChromaGroup(int pattern, int group)
        {
            int[] upper = [0, 1, 4, 5];
            return _color switch
            {
                InternalColor.Yuv444 => (pattern >> (group * 4)) & 15,
                InternalColor.Yuv422 => ((pattern >> upper[group]) & 1) | (((pattern >> (upper[group] + 2)) & 1) << 1),
                _ => (pattern >> group) & 1,
            };
        }

        private static void WriteRefinement(BitWriter writer, int pattern)
        {
            switch (BitOperations.PopCount((uint)pattern))
            {
                case 1:
                    writer.Write(BitOperations.Log2((uint)pattern), 2);
                    break;
                case 2:
                    writer.Write(((string[])["00", "01", "100", "101", "110", "111"])[Array.IndexOf([3, 5, 6, 9, 10, 12], pattern)]);
                    break;
                case 3:
                    writer.Write(BitOperations.Log2((uint)pattern ^ 15), 2);
                    break;
                default:
                    break;
            }
        }

        private int UndoPrediction(int pattern, int index, int count, int neighbour)
        {
            int rest = pattern;
            if (_state[index] == 0)
            {
                // Pairs of a mask and a shift, the last step first.
                (int Mask, int Shift)[] steps = count switch
                {
                    16 => [(0x3300, 2), (0x00CC, 6), (0x0033, 2), (0x0010, 1), (0x0002, 3), (0x0001, 1)],
                    8 => [(0x30, 2), (0x0C, 2), (0x03, 2), (0x01, 1)],
                    _ => [(0x03, 2), (0x01, 1)],
                };
                foreach ((int mask, int shift) in steps)
                {
                    rest ^= (rest & mask) << shift;
                }

                rest ^= neighbour;
            }
            else if (_state[index] == 2)
            {
                rest ^= (1 << count) - 1;
            }

            int ones = BitOperations.PopCount((uint)pattern) * (16 / count);
            _ones[index] = Math.Clamp(_ones[index] + ones - 3, -16, 15);
            _zeros[index] = Math.Clamp(_zeros[index] + 13 - ones, -16, 15);
            _state[index] = _ones[index] < 0 ? (_ones[index] < _zeros[index] ? 1 : 2) : _zeros[index] < 0 ? 2 : 0;
            return rest;
        }
    }

    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Color} {Width}x{Height} overlap {Overlap}");
    }
}
