// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// Decompresses one LZCOMP block of a MicroType Express font (W3C Member Submission "MicroType Express (MTX) Font Format", section 3.3
/// and the sample code of appendix C; chapter 12 section 6.18.2, FR-LYT-355).
/// </summary>
/// <remarks>
/// <para>
/// A block is a bit stream, most significant bit first: a run-length flag (absent for MTX version 1), the 24-bit length of the
/// LZCOMP output, then symbols coded with three adaptive Huffman trees. The symbol tree codes literals (0 to 255), copy commands
/// (whose value also gives the first length bits and the number of 3-bit distance symbols) and the single-byte copies DUP2, DUP4 and
/// DUP6; the length tree codes further 2-bit length chunks behind a continue bit (0x4); the distance tree codes the 3-bit distance
/// chunks. Distances count to the tail of the copied string; a distance of 512 or more adds one to the length. The history starts with
/// the 7,168 preload bytes of the sample code, so copies can reach back before the first output byte. When the run-length flag is
/// set, the LZCOMP output is run-length coded: its first byte is the escape byte, an escape followed by 0 is the escape byte itself
/// and an escape followed by a count and a byte is that many copies of the byte.
/// </para>
/// <para>
/// The sample code's prose says that a set high bit of a length chunk stops the length; its code, which this decoder follows, stops on
/// a clear one. Every size is checked before it is allocated: the stated length and the run-length output count against
/// <c>Font.MaxDecompressedSize</c> through <see cref="MtxContext"/>. A symbol that reads past the block, a copy that starts before the
/// preload or ends after the stated length, and a length that cannot fit make the font unusable (PS1201).
/// </para>
/// </remarks>
internal static class Lzcomp
{
    /// <summary>The number of preload bytes in front of the history: 2 x 32 x 96 + 4 x 256.</summary>
    public const int PreloadLength = (2 * 32 * 96) + (4 * 256);

    /// <summary>The distance from which a copy is one byte longer than its coded length (<c>max_2Byte_Dist</c>).</summary>
    public const int LongDistance = 512;

    // Copies of up to this many bytes copy this many; the history has as much room at its end.
    private const int CopyBlock = 16;

    private const int ChunkBits = 3;
    private const int MinLength = 2;
    private const int ContinueBit = 0x4;
    private const int LiteralCount = 256;

    /// <summary>Decompresses one block.</summary>
    /// <param name="block">The compressed block.</param>
    /// <param name="hasRunLengthFlag"><see langword="false"/> for MTX version 1, whose blocks start without the run-length flag.</param>
    /// <param name="context">The budget and the diagnostics of the font being decoded.</param>
    /// <param name="blockOffset">The offset of the block in the MicroType Express data, for diagnostics.</param>
    /// <returns>The decompressed bytes. An empty block decompresses to nothing.</returns>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static ReadOnlyMemory<byte> Decompress(ReadOnlySpan<byte> block, bool hasRunLengthFlag, MtxContext context, long blockOffset)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (block.IsEmpty)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        var bits = new BitInput(block);
        bool runLength = hasRunLengthFlag && bits.ReadBit();
        int length = (int)bits.ReadBits(24);
        if (bits.IsFaulted)
        {
            context.Fail(blockOffset, "An LZCOMP block of the MicroType Express data ends inside its header.");
        }

        if (length == 0)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        // SetDistRange: the fewest 3-bit distance chunks whose range (8, 64, 512, ...) reaches the length; at most 8 for 24 bits.
        int ranges = 1;
        while ((1L << (ChunkBits * ranges)) < length)
        {
            ranges++;
        }

        int dup2 = LiteralCount + ((1 << ChunkBits) * ranges);
        context.Produce(length);
        var distances = new ChunkTree();
        var lengths = new ChunkTree();

        // Each byte is written before a copy or the caller reads it.
        byte[] window = GC.AllocateUninitializedArray<byte>(PreloadLength + length + CopyBlock);
        Preload(window);
        var symbols = new SymbolTree(dup2 + 3);
        int position = PreloadLength;
        int end = PreloadLength + length;

        // Written without checks where the position is known to be below the end, which has room for one block behind it.
        ref byte history = ref MemoryMarshal.GetArrayDataReference(window);
        while (position < end)
        {
            int symbol = symbols.Read(ref bits);
            if (bits.IsFaulted)
            {
                Truncated(context, blockOffset);
            }

            if (symbol < LiteralCount)
            {
                Unsafe.Add(ref history, position++) = (byte)symbol;
            }
            else if (symbol >= dup2)
            {
                Unsafe.Add(ref history, position) = Unsafe.Add(ref history, position - (2 * (symbol - dup2 + 1)));
                position++;
            }
            else
            {
                long copyLength = DecodeLength(symbol, ref bits, lengths, end - position, out int distanceRanges);
                long distance = DecodeDistance(ref bits, distances, distanceRanges);
                if (bits.IsFaulted)
                {
                    Truncated(context, blockOffset);
                }

                if (distance >= LongDistance)
                {
                    copyLength++;
                }

                long start = position - distance - copyLength + 1;
                if (copyLength > end - position || start < 0)
                {
                    context.Fail(blockOffset, string.Create(
                        CultureInfo.InvariantCulture,
                        $"An LZCOMP copy of {copyLength} bytes at distance {distance} reaches outside the history or past the stated length of {length} bytes."));
                }

                // The distance is that of the last byte and at least 1, so that a copy never reads what it writes.
                int from = (int)start;
                int count = (int)copyLength;
                if (count <= CopyBlock)
                {
                    Vector128.LoadUnsafe(ref history, (nuint)from).StoreUnsafe(ref history, (nuint)position);
                }
                else
                {
                    window.AsSpan(from, count).CopyTo(window.AsSpan(position));
                }

                position += count;
            }
        }

        var output = new ReadOnlyMemory<byte>(window, PreloadLength, length);
        return runLength ? ExpandRuns(output.Span, context, blockOffset) : output;
    }

    /// <summary>Writes the preload of <c>InitializeModel</c>: the pairs (k, j) for k below 32 and j below 96, then each byte value four times.</summary>
    /// <param name="window">The history; at least <see cref="PreloadLength"/> bytes.</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void Preload(Span<byte> window)
    {
        int i = 0;
        for (int k = 0; k < 32; k++)
        {
            for (int j = 0; j < 96; j++)
            {
                window[i++] = (byte)k;
                window[i++] = (byte)j;
            }
        }

        for (int j = 0; j < 256; j++)
        {
            window[i++] = (byte)j;
            window[i++] = (byte)j;
            window[i++] = (byte)j;
            window[i++] = (byte)j;
        }
    }

    // DecodeLength: the copy symbol gives the number of distance chunks and the first 3-bit length chunk; further chunks come from the
    // length tree while the continue bit is set. Two bits of each chunk are length bits; the minimum length 2 is added at the end.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long DecodeLength(int symbol, ref BitInput bits, ChunkTree lengths, int remaining, out int distanceRanges)
    {
        int first = symbol - LiteralCount;
        distanceRanges = (first >> ChunkBits) + 1;
        int chunk = first & ((1 << ChunkBits) - 1);
        long value = 0;
        while (true)
        {
            value = (value << 2) | (uint)(chunk & ~ContinueBit);
            if ((chunk & ContinueBit) == 0 || bits.IsFaulted)
            {
                break;
            }

            if (value > remaining)
            {
                // Longer than anything that can follow; the caller rejects the copy.
                break;
            }

            chunk = lengths.Read(ref bits);
        }

        return value + MinLength;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long DecodeDistance(ref BitInput bits, ChunkTree distances, int ranges)
    {
        long value = 0;
        for (int i = 0; i < ranges; i++)
        {
            value = (value << ChunkBits) | (uint)distances.Read(ref bits);
        }

        return value + 1;
    }

    // RUNLENGTHCOMP_SaveBytes over the whole LZCOMP output: the size is computed and checked first, then the bytes are written.
    private static byte[] ExpandRuns(ReadOnlySpan<byte> packed, MtxContext context, long blockOffset)
    {
        long size = 0;
        bool complete = Expand(packed, default, ref size);
        context.Produce(size);
        byte[] output = new byte[size];
        size = 0;
        Expand(packed, output, ref size);
        if (!complete)
        {
            context.Repair(blockOffset, "MTX", "The run-length data of an LZCOMP block ends inside an escape sequence; the incomplete sequence is ignored.");
        }

        return output;
    }

    // Runs the run-length state machine; with an empty output it only counts. Returns false when the data ends inside a sequence.
    private static bool Expand(ReadOnlySpan<byte> packed, Span<byte> output, ref long size)
    {
        if (packed.IsEmpty)
        {
            return true;
        }

        bool write = !output.IsEmpty;
        byte escape = packed[0];
        int i = 1;
        while (i < packed.Length)
        {
            byte value = packed[i++];
            if (value != escape)
            {
                if (write)
                {
                    output[(int)size] = value;
                }

                size++;
                continue;
            }

            if (i >= packed.Length)
            {
                return false;
            }

            int count = packed[i++];
            if (count == 0)
            {
                if (write)
                {
                    output[(int)size] = escape;
                }

                size++;
                continue;
            }

            if (i >= packed.Length)
            {
                return false;
            }

            byte repeated = packed[i++];
            if (write)
            {
                output.Slice((int)size, count).Fill(repeated);
            }

            size += count;
        }

        return true;
    }

    private static void Truncated(MtxContext context, long blockOffset)
    {
        context.Fail(blockOffset, "An LZCOMP block of the MicroType Express data ends before its stated length was produced.");
    }

    /// <summary>Reads bits most significant first (<c>BITIO</c> of the sample code); reading past the end sets <see cref="IsFaulted"/> and returns zero bits.</summary>
    /// <remarks>Everything that changes it is inlined, so that the decoder keeps it in registers.</remarks>
    internal ref struct BitInput
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _index;

        // The bits that are there; negative after a read past the end, and then for good.
        private int _count;

        // The next bits from the highest one down. Those below the count are bits of the data that are not counted yet, or 0 at its end.
        private ulong _buffer;

        public BitInput(ReadOnlySpan<byte> data)
        {
            _data = data;
            _index = 0;
            _count = 0;
            _buffer = 0;
        }

        /// <summary>Gets a value indicating whether a read went past the end of the data.</summary>
        public readonly bool IsFaulted => _count < 0;

        /// <summary>Reads one bit.</summary>
        /// <returns><see langword="true"/> for a set bit; <see langword="false"/> for a clear bit or past the end.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool ReadBit()
        {
            return ReadBits(1) != 0;
        }

        /// <summary>Reads a value of up to 32 bits, most significant bit first.</summary>
        /// <param name="count">The number of bits, at least 1.</param>
        /// <returns>The value.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint ReadBits(int count)
        {
            uint value = (uint)(Peek(count) >> (64 - count));
            Skip(count);
            return value;
        }

        /// <summary>Gets the next bits, the first one highest, with zero bits past the end of the data.</summary>
        /// <param name="count">The number of bits that are needed, up to 56.</param>
        /// <returns>The bits; there can be more of them.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ulong Peek(int count)
        {
            if (_count < count)
            {
                int rest = _data.Length - _index;
                if (rest >= sizeof(ulong))
                {
                    // The bytes that do not fit completely are read again the next time, over the same bits.
                    _buffer |= BinaryPrimitives.ReadUInt64BigEndian(_data[_index..]) >> _count;
                    _index += (63 - _count) >> 3;
                    _count |= 56;
                }
                else if (_count >= 0)
                {
                    int bytes = Math.Min(rest, (63 - _count) >> 3);
                    _buffer |= ReadTail(_data[_index..]) >> _count;
                    _index += bytes;
                    _count += 8 * bytes;
                }
            }

            return _buffer;
        }

        /// <summary>Goes past bits that <see cref="Peek"/> returned.</summary>
        /// <param name="count">The number of bits, below 64.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Skip(int count)
        {
            _buffer <<= count;
            _count -= count;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ulong ReadTail(ReadOnlySpan<byte> rest)
        {
            ulong value = 0;
            for (int i = 0; i < rest.Length; i++)
            {
                value |= (ulong)rest[i] << (56 - (8 * i));
            }

            return value;
        }
    }

    /// <summary>The adaptive Huffman tree of a 3-bit chunk: the same tree as <see cref="SymbolTree"/> with 8 symbols, held in another way.</summary>
    /// <remarks>
    /// Its codes have 7 bits at most, so one look into a table gives the symbol. Of the weights only the leads are kept: how much heavier the node before a node is. A symbol raises the nodes on
    /// its path, which lowers their leads by 1 and raises those of the nodes behind them: one addition of vectors, the same for each symbol. A lead below 0 afterwards says that a node weighed as
    /// much as the one before it, so that the sample code swaps nodes. That is rare; then the addition is taken back, the path is raised step by step and the table is made again.
    /// </remarks>
    internal sealed class ChunkTree
    {
        private const int Range = 1 << ChunkBits;
        private const int TableBits = Range - 1;
        private const int LengthMask = 7;
        private const int Root = 1;
        private const int FirstChildOfRoot = 2;
        private const int NodeCount = 2 * Range;

        // A lead that no text uses up: that of a child of the root, which is before all others.
        private const int Endless = 1 << 30;

        private readonly int[] _leads = new int[NodeCount];

        // For each symbol what it adds to the leads.
        private readonly int[] _changes = new int[Range * NodeCount];

        // The symbol above the lowest three bits, the length of its code in them.
        private readonly byte[] _table = new byte[1 << TableBits];

        // Inner nodes have the first of their children, leaves the complement of their symbol.
        private readonly int[] _children = new int[NodeCount];
        private readonly int[] _parents = new int[Range];
        private readonly int[] _leaves = new int[Range];

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public ChunkTree()
        {
            for (int a = NodeCount - 1; a >= Root; a--)
            {
                SetChild(a, a < Range ? 2 * a : ~(a - Range));
            }

            // The leaves weigh 1 and the nodes above them 2 and 4, so the leads are 0 but for the first of each kind.
            (_leads[2], _leads[4], _leads[8]) = (Endless, 2, 1);
            for (int i = 0; i < 2 * Range; i++)
            {
                Raise(i % Range);
            }

            FillTables(FirstChildOfRoot, 1, 0);
            FillTables(FirstChildOfRoot + 1, 1, 1);
        }

        /// <summary>Reads one symbol.</summary>
        /// <param name="bits">The bit input.</param>
        /// <returns>The symbol.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Read(ref BitInput bits)
        {
            // The index has 7 bits as the table has, and the entries have the 8 symbols, for each of which there are the changes of all leads.
            int entry = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_table), (int)(bits.Peek(TableBits) >> (64 - TableBits)));
            bits.Skip(entry & LengthMask);
            int symbol = entry >> ChunkBits;
            ref int leads = ref MemoryMarshal.GetArrayDataReference(_leads);
            ref int changes = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_changes), symbol * NodeCount);
            Vector256<int> first = Vector256.LoadUnsafe(ref leads) + Vector256.LoadUnsafe(ref changes);
            Vector256<int> second = Vector256.LoadUnsafe(ref leads, NodeCount / 2) + Vector256.LoadUnsafe(ref changes, NodeCount / 2);
            first.StoreUnsafe(ref leads);
            second.StoreUnsafe(ref leads, NodeCount / 2);
            Vector256<int> any = first | second;
            if (Vector128.LessThanAny(any.GetLower() | any.GetUpper(), Vector128<int>.Zero))
            {
                Move(symbol);
            }

            return symbol;
        }

        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
        private void Move(int symbol)
        {
            ReadOnlySpan<int> changes = _changes.AsSpan(symbol * NodeCount, NodeCount);
            for (int a = 0; a < NodeCount; a++)
            {
                _leads[a] -= changes[a];
            }

            Raise(symbol);
            FillTables(FirstChildOfRoot, 1, 0);
            FillTables(FirstChildOfRoot + 1, 1, 1);
        }

        // UpdateWeight of the sample code: a node changes places with the first of its weight and gets heavier.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void Raise(int symbol)
        {
            for (int a = _leaves[symbol]; a != Root; a = _parents[a >> 1])
            {
                int first = a;
                while (_leads[first] == 0)
                {
                    first--;
                }

                if (first != a)
                {
                    int child = _children[a];
                    SetChild(a, _children[first]);
                    SetChild(first, child);
                    a = first;
                }

                _leads[a]--;
                if (a + 1 < NodeCount)
                {
                    _leads[a + 1]++;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void FillTables(int a, int length, int code)
        {
            int child = _children[a];
            if (child >= 0)
            {
                FillTables(child, length + 1, 2 * code);
                FillTables(child + 1, length + 1, (2 * code) + 1);
                return;
            }

            int symbol = ~child;
            int free = TableBits - length;
            _table.AsSpan(code << free, 1 << free).Fill((byte)((symbol << ChunkBits) | length));
            Span<int> changes = _changes.AsSpan(symbol * NodeCount, NodeCount);
            changes.Clear();
            for (; a != Root; a = _parents[a >> 1])
            {
                changes[a]--;
                if (a + 1 < NodeCount)
                {
                    changes[a + 1]++;
                }
            }
        }

        private void SetChild(int a, int child)
        {
            _children[a] = child;
            if (child < 0)
            {
                _leaves[~child] = a;
            }
            else
            {
                _parents[child >> 1] = a;
            }
        }
    }

    /// <summary>
    /// The adaptive Huffman tree of the sample code (<c>AHUFF</c>): nodes in an array with the root at 1, every node at most as heavy
    /// as the one before it, and after each symbol the weights on its path are raised, swapping a node with the first node of equal
    /// weight to keep that order.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The nodes 2k and 2k + 1 always have the same parent: they start so, and a swap exchanges what two nodes hold, not their places. So
    /// a node holds only the first of its children, and a pair of nodes has one parent. The children of the root are always 2 and 3.
    /// </para>
    /// <para>
    /// The sample code reads bit by bit and then raises the weights from the leaf up. That makes each step wait for the one before, up and down. But the nodes near
    /// the root are heavy and seldom change places, so the first bits of a code (<see cref="TableBits"/>) are looked up: a table has the node or symbol that they lead to
    /// and the nodes on the way there, whose weights are raised independently of each other. Without a swap the order does not matter: a node is lighter than each node
    /// above it, so the check of a node never sees a weight that the same symbol raised. When a node weighs as much as the one before it, the way is raised again step by step.
    /// </para>
    /// <para>
    /// A larger table would be filled again too often, since nodes change places more often the deeper they are. Below the table each step looks for the first node of the same weight and
    /// changes places with it, mostly with itself: whether they differ cannot be predicted, and a wrong guess costs more than the exchange. The two nodes weigh the same, so only their
    /// children change, and the next step needs nothing but the parent.
    /// </para>
    /// <para>
    /// The arrays are read and written by reference, without the check of each index. The indices do not come from the data: they are the first bits of the code, which the table has an
    /// entry for, and what the tree itself keeps in its nodes, parents and ways, each of which is made for the size of the arrays.
    /// </para>
    /// <para>
    /// What runs for each symbol is optimized at the first call: a process that decodes one font would be done with it before the runtime replaces the first, slow code.
    /// </para>
    /// </remarks>
    internal sealed class SymbolTree
    {
        // A path of n nodes needs a weight of the n-th Fibonacci number, and the 47th is above 2^31: no code has more bits.
        private const int MaxCodeBits = 47;

        /// <summary>The number of bits that are looked up at once.</summary>
        private const int TableBits = 6;
        private const int LengthBits = 3;
        private const int LengthMask = (1 << LengthBits) - 1;

        // The way without nodes, behind those of the table.
        private const int NoWay = 1 << (TableBits + LengthBits);

        private const int Root = 1;
        private const int FirstChild = 2;

        // Above every weight: a block has at most 2^24 symbols.
        private const int MaxWeight = int.MaxValue;

        private readonly int[] _weights;

        // The first child of an inner node, which is even, or the complement of the symbol of a leaf.
        private readonly int[] _children;
        private readonly int[] _parents;

        // The table. A way is the first of the entries that it leads to and, in the lowest three bits, its length; its nodes are in the list from the way without these bits on.
        // An entry has the child or the symbol of the node at the end of its way in the upper 16 bits and the way in the lower ones.
        private readonly int[] _entries = new int[1 << TableBits];
        private readonly ushort[] _wayNodes = new ushort[NoWay + (1 << LengthBits)];

        // For each node in the table the way to it, for the others 0.
        private readonly ushort[] _wayOf;

        // A node that is in no tree, after one that is heavier than it ever gets. It fills the ways, so that all of them have the same length.
        private readonly ushort _nothing;

        /// <summary>Initializes the tree for the symbols 0 to <paramref name="range"/> - 1 as <c>MTX_AHUFF_Create</c> does.</summary>
        /// <param name="range">The number of symbols, at least 2 and below 512.</param>
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public SymbolTree(int range)
        {
            int count = 2 * range;
            _weights = new int[count + 2];
            _children = new int[count];
            _parents = new int[range];
            _wayOf = new ushort[count];
            _nothing = (ushort)(count + 1);
            _weights[count] = MaxWeight;
            _wayNodes.AsSpan().Fill(_nothing);
            for (int i = 0; i < range; i++)
            {
                _weights[range + i] = 1;
                _children[range + i] = ~i;
            }

            // init_weight: every internal node weighs what its children weigh; children have higher indices than their parent.
            for (int i = range - 1; i >= Root; i--)
            {
                _weights[i] = _weights[2 * i] + _weights[(2 * i) + 1];
                _children[i] = 2 * i;
                _parents[i] = i;
            }

            // The weight of the root is the sum of all, which nothing needs: it only has to be above every other, which ends the searches.
            _weights[Root] = MaxWeight;
            FillTable(FirstChild, 1, 0);
            FillTable(FirstChild + 1, 1, 1);

            if (range > 256 && range < 512)
            {
                // The symbol tree of LZCOMP: favour the first two copy symbols, DUP2 (range - 3) and DUP4 (range - 2).
                Add(256, 1);
                Add(257, 1);
                Add(range - 3, 12);
                Add(range - 2, 6);
            }
            else
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < range; i++)
                    {
                        Add(i, 1);
                    }
                }
            }
        }

        /// <summary>Reads one symbol (<c>MTX_AHUFF_ReadSymbol</c>): a set bit goes right, a clear bit left, down to a leaf.</summary>
        /// <param name="bits">The bit input; when it runs out the result is meaningless and the caller checks <see cref="BitInput.IsFaulted"/>.</param>
        /// <returns>The symbol.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Read(ref BitInput bits)
        {
            long result = Read(bits.Peek(MaxCodeBits));
            bits.Skip((int)result);
            return (int)(result >> 32);
        }

        // Returns the symbol in the upper half and the length of its code in the lower one.
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
        private long Read(ulong buffer)
        {
            int entry = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_entries), (int)(buffer >> (64 - TableBits)));
            int way = entry & ushort.MaxValue;
            int length = way & LengthMask;
            int next = entry >> 16;
            if (next >= 0)
            {
                ref int children = ref MemoryMarshal.GetArrayDataReference(_children);
                int a;
                buffer <<= length;
                do
                {
                    a = next + (int)(buffer >> 63);
                    buffer <<= 1;
                    length++;
                    next = Unsafe.Add(ref children, a);
                }
                while (next >= 0);
                way = Raise(ref children, a);
            }

            RaiseWay(way);
            return ((long)~next << 32) | (uint)length;
        }

        // UpdateWeight from a leaf below the table up to the table. Returns the way that is left to raise.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int Raise(ref int children, int a)
        {
            ref int weights = ref MemoryMarshal.GetArrayDataReference(_weights);
            ref int parents = ref MemoryMarshal.GetArrayDataReference(_parents);
            ref ushort wayOf = ref MemoryMarshal.GetArrayDataReference(_wayOf);
            int way;
            do
            {
                int weight = Unsafe.Add(ref weights, a);
                int first = FindFirst(ref weights, a, weight);
                if (Unsafe.Add(ref wayOf, first) != 0)
                {
                    RaiseTable(a);
                    return NoWay;
                }

                // A leaf has no children: what is written for it goes to the place of the root, which has no parent.
                int child = Unsafe.Add(ref children, a);
                int other = Unsafe.Add(ref children, first);
                Unsafe.Add(ref children, a) = other;
                Unsafe.Add(ref children, first) = child;
                Unsafe.Add(ref parents, GetInner(other) >> 1) = a;
                Unsafe.Add(ref parents, GetInner(child) >> 1) = first;
                Unsafe.Add(ref weights, first) = weight + 1;
                a = Unsafe.Add(ref parents, first >> 1);
                way = Unsafe.Add(ref wayOf, a);
            }
            while (way == 0);
            return way;
        }

        // Raises the weights on a way of the table.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void RaiseWay(int way)
        {
            ref int weights = ref MemoryMarshal.GetArrayDataReference(_weights);
            ref ushort nodes = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_wayNodes), way & ~LengthMask);
            int swaps = RaiseNode(ref weights, nodes) | RaiseNode(ref weights, Unsafe.Add(ref nodes, 1)) | RaiseNode(ref weights, Unsafe.Add(ref nodes, 2))
                | RaiseNode(ref weights, Unsafe.Add(ref nodes, 3)) | RaiseNode(ref weights, Unsafe.Add(ref nodes, 4)) | RaiseNode(ref weights, Unsafe.Add(ref nodes, TableBits - 1));
            if (swaps != 0)
            {
                RedoWay(way);
            }
        }

        // Gets 1 when the node weighed as much as the one before it.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int RaiseNode(ref int weights, int a)
        {
            int weight = Unsafe.Add(ref weights, a);
            Unsafe.Add(ref weights, a) = weight + 1;
            return IsSame(weight, Unsafe.Add(ref weights, a - 1));
        }

        // Takes the weights of a way back, and raises them again with the swaps.
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
        private void RedoWay(int way)
        {
            ReadOnlySpan<ushort> nodes = _wayNodes.AsSpan(way & ~LengthMask, way & LengthMask);
            foreach (ushort a in nodes)
            {
                _weights[a]--;
            }

            RaiseTable(nodes[^1]);
        }

        // UpdateWeight: raises the weights from a node up to the children of the root, keeping the nodes in order of non-increasing weight, and the table with them.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void RaiseTable(int a)
        {
            while (a != Root)
            {
                int first = FindFirst(ref MemoryMarshal.GetArrayDataReference(_weights), a, _weights[a]);
                if (first != a)
                {
                    int way = _wayOf[a];
                    int firstWay = _wayOf[first];
                    ClearTable(a, way);
                    ClearTable(first, firstWay);

                    // SwapNodes: two nodes exchange what they hold but keep their parents.
                    (_children[a], _children[first]) = (_children[first], _children[a]);
                    _parents[GetInner(_children[a]) >> 1] = a;
                    _parents[GetInner(_children[first]) >> 1] = first;
                    FillTable(a, way);
                    FillTable(first, firstWay);
                }

                _weights[first]++;
                a = _parents[first >> 1];
            }
        }

        private void Add(int symbol, int times)
        {
            for (int i = 0; i < times; i++)
            {
                RaiseTable(_children.IndexOf(~symbol));
            }
        }

        // Gets 1 for the same weight and else 0, without a branch that could not be predicted. No weight is negative.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int IsSame(int weight, int other)
        {
            return ((weight ^ other) - 1) >>> 31;
        }

        // Gets the first child of a node, or 0 for a leaf.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetInner(int child)
        {
            return child & ~(child >> 31);
        }

        // Finds the first node of the weight of a node. The nodes of one weight follow each other, so those among the four before are counted without a branch.
        // The root is heavier than all others, which ends the search.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int FindFirst(ref int weights, int a, int weight)
        {
            while (a > 4)
            {
                int same = IsSame(weight, Unsafe.Add(ref weights, a - 1)) + IsSame(weight, Unsafe.Add(ref weights, a - 2))
                    + (IsSame(weight, Unsafe.Add(ref weights, a - 3)) + IsSame(weight, Unsafe.Add(ref weights, a - 4)));
                a -= same;
                if (same < 4)
                {
                    return a;
                }
            }

            while (Unsafe.Add(ref weights, a - 1) == weight)
            {
                a--;
            }

            return a;
        }

        // Takes the nodes below a node out of the table. The way of a node that is not in the table is 0.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void ClearTable(int a, int way)
        {
            int length = way & LengthMask;
            int next = _children[a];
            if (next >= 0 && length is > 0 and < TableBits)
            {
                ClearTable(next, way + 1);
                ClearTable(next + 1, way + 1);
                _wayOf[next] = 0;
                _wayOf[next + 1] = 0;
            }
        }

        // Fills the part of the table that belongs to a node in it.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void FillTable(int a, int way)
        {
            int length = way & LengthMask;
            if (length > 0)
            {
                FillTable(a, length, way >> (LengthBits + TableBits - length));
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void FillTable(int a, int length, int code)
        {
            int free = TableBits - length;
            int entry = code << free;
            int first = entry << LengthBits;
            int way = first | length;
            _wayNodes[first + length - 1] = (ushort)a;
            _wayNodes.AsSpan(first + length, free).Fill(_nothing);
            _wayOf[a] = (ushort)way;
            int next = _children[a];
            if (next < 0 || free == 0)
            {
                _entries.AsSpan(entry, 1 << free).Fill((next << 16) | way);
                return;
            }

            // The way to the second child has its own place in the list.
            _wayNodes.AsSpan(first, length).CopyTo(_wayNodes.AsSpan(first + (1 << (free - 1 + LengthBits))));
            FillTable(next, length + 1, 2 * code);
            FillTable(next + 1, length + 1, (2 * code) + 1);
        }
    }
}
