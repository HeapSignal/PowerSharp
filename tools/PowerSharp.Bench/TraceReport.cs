// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace PowerSharp.Bench;

/// <summary>One method of a <see cref="TraceReport"/>.</summary>
/// <param name="Name">The type without its namespace, and the method.</param>
/// <param name="Inclusive">The samples in which the method or something that it called ran.</param>
/// <param name="Exclusive">The samples in which the method itself was on top of the stack.</param>
public sealed record HotMethod(string Name, int Inclusive, int Exclusive);

/// <summary>
/// The hot paths of a trace that <see cref="TraceCapture"/> wrote, as numbers that a job can publish (T25.16.03): a runner has no viewer, and the file alone says nothing. Only samples count
/// that have a method of the library on their stack, so the harness, the waiting threads and the runtime are left out.
/// </summary>
/// <remarks>
/// The runtime takes a sample only where a thread can stop, so the time of a loop without calls is counted for the next call after it. The inclusive numbers of the callers do not have this fault.
/// The format is version 4 of the "nettrace" files of the .NET runtime, which the repository of PerfView describes.
/// </remarks>
public sealed class TraceReport
{
    private const string Sampler = "Microsoft-DotNETCore-SampleProfiler";
    private const string Rundown = "Microsoft-Windows-DotNETRuntimeRundown";

    // MethodDCEndVerbose: the address, the size and the name of a method that was compiled.
    private const int MethodEnd = 144;

    // `Program.<Main>$` has no namespace.
    private static readonly string[] s_harness = ["Program", "PowerSharp.Bench.", "PowerSharp.Benchmarks.", "PowerSharp.CorpusGen."];

    private TraceReport(int samples, IReadOnlyList<HotMethod> methods)
    {
        (Samples, Methods) = (samples, methods);
    }

    /// <summary>Gets the number of samples in code of the library or below it.</summary>
    public int Samples { get; }

    /// <summary>Gets the methods, those with the most inclusive samples first.</summary>
    public IReadOnlyList<HotMethod> Methods { get; }

    /// <summary>Reads a trace.</summary>
    /// <exception cref="InvalidDataException">The bytes are no trace of this version.</exception>
    public static TraceReport Read(byte[] trace)
    {
        ArgumentNullException.ThrowIfNull(trace);
        try
        {
            return Summarize(new Reader(trace).Read());
        }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            throw new InvalidDataException("The trace ends in the middle of a block.", exception);
        }
    }

    /// <summary>The methods as a table, with the shares of all samples.</summary>
    /// <param name="title">The ID of the benchmark.</param>
    /// <param name="count">The most methods in each table.</param>
    public string ToMarkdown(string title, int count = 40)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"### {title}\n\n{Samples} CPU samples in code of the library.\n");
        Table("With what they call", static method => method.Inclusive);
        Table("By themselves", static method => method.Exclusive);
        return text.ToString();

        void Table(string heading, Func<HotMethod, int> samples)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n| {heading} | Share |\n|---|---:|\n");
            foreach (HotMethod method in Methods.Where(method => samples(method) > 0).OrderByDescending(samples).ThenBy(static method => method.Name, StringComparer.Ordinal).Take(count))
            {
                text.Append(CultureInfo.InvariantCulture, $"| `{method.Name}` | {100.0 * samples(method) / Samples:0.0}% |\n");
            }
        }
    }

    private static TraceReport Summarize(Reader trace)
    {
        CompiledMethod[] methods = [.. trace.Methods.OrderBy(static method => method.Start)];
        ulong[] starts = [.. methods.Select(static method => method.Start)];
        Dictionary<string, (int Inclusive, int Exclusive)> counts = new(StringComparer.Ordinal);
        int samples = 0;
        foreach (int stack in trace.Samples)
        {
            CompiledMethod[] frames = [.. trace.Stacks.GetValueOrDefault(stack, []).Select(Find).OfType<CompiledMethod>()];
            if (!Array.Exists(frames, static frame => IsLibrary(frame.Type)))
            {
                continue;
            }

            samples++;
            foreach (string name in frames.Where(static frame => !IsHarness(frame.Type)).Select(static frame => frame.Name).Distinct(StringComparer.Ordinal))
            {
                CollectionsMarshal.GetValueRefOrAddDefault(counts, name, out _).Inclusive++;
            }

            if (!IsHarness(frames[0].Type))
            {
                CollectionsMarshal.GetValueRefOrAddDefault(counts, frames[0].Name, out _).Exclusive++;
            }
        }

        IEnumerable<HotMethod> hot = counts.Select(static pair => new HotMethod(pair.Key, pair.Value.Inclusive, pair.Value.Exclusive));
        return new TraceReport(samples, [.. hot.OrderByDescending(static method => method.Inclusive).ThenBy(static method => method.Name, StringComparer.Ordinal)]);

        CompiledMethod? Find(ulong address)
        {
            int index = Array.BinarySearch(starts, address);
            index = index < 0 ? ~index - 1 : index;
            return index >= 0 && address - methods[index].Start < methods[index].Size ? methods[index] : null;
        }
    }

    private static bool IsLibrary(string type)
    {
        return type.StartsWith("PowerSharp.", StringComparison.Ordinal) && !IsHarness(type);
    }

    private static bool IsHarness(string type)
    {
        return Array.Exists(s_harness, prefix => type.StartsWith(prefix, StringComparison.Ordinal));
    }

    private sealed record CompiledMethod(ulong Start, uint Size, string Type, string Method)
    {
        // The type without its namespace; the arguments of a generic one, in brackets, have namespaces of their own.
        public string Name { get; } = Type[(Type.Split('[')[0].LastIndexOf('.') + 1)..] + "." + Method;
    }

    // The objects of the file: a tag, the type with its name, the content and an end tag. A block has its length before it and begins at a multiple of four.
    private sealed class Reader(byte[] trace)
    {
        private const byte BeginObject = 5;
        private const byte EndObject = 6;

        private readonly Dictionary<int, (string Provider, int Event)> _events = [];
        private int _position;

        public List<int> Samples { get; } = [];

        public List<CompiledMethod> Methods { get; } = [];

        public Dictionary<int, ulong[]> Stacks { get; } = [];

        public Reader Read()
        {
            Expect(trace.AsSpan().StartsWith("Nettrace"u8));
            _position = 8;
            Expect(Text() == "!FastSerialization.1");
            while (trace[_position] == BeginObject)
            {
                // The type is an object of its own: two tags, the version, the oldest reader, the name and its end.
                Expect(trace[_position + 1] == BeginObject);
                _position += 3;
                int version = Number();
                _position += 4;
                string type = Text();
                Expect(trace[_position++] == EndObject);
                if (type == "Trace")
                {
                    Expect(version == 4);
                    _position += 48;
                }
                else
                {
                    int length = Number();
                    _position = (_position + 3) & ~3;
                    Block(type, trace.AsSpan(_position, length));
                    _position += length;
                }

                Expect(trace[_position++] == EndObject);
            }

            return this;
        }

        private static void Expect(bool isTrue)
        {
            if (!isTrue)
            {
                throw new InvalidDataException("The file is no trace of version 4 of the format.");
            }
        }

        private int Number()
        {
            int value = BinaryPrimitives.ReadInt32LittleEndian(trace.AsSpan(_position));
            _position += 4;
            return value;
        }

        private string Text()
        {
            int length = Number();
            string text = Encoding.UTF8.GetString(trace, _position, length);
            _position += length;
            return text;
        }

        private void Block(string type, ReadOnlySpan<byte> block)
        {
            switch (type)
            {
                case "StackBlock":
                    ReadStacks(block);
                    break;
                case "MetadataBlock" or "EventBlock":
                    ReadEvents(block, type == "MetadataBlock");
                    break;
                default:
                    // The sequence points.
                    break;
            }
        }

        private void ReadStacks(ReadOnlySpan<byte> block)
        {
            int first = BinaryPrimitives.ReadInt32LittleEndian(block);
            int count = BinaryPrimitives.ReadInt32LittleEndian(block[4..]);
            block = block[8..];
            for (int i = 0; i < count; i++)
            {
                int length = BinaryPrimitives.ReadInt32LittleEndian(block);
                Stacks[first + i] = [.. MemoryMarshal.Cast<byte, ulong>(block.Slice(4, length))];
                block = block[(4 + length)..];
            }
        }

        // The header of an event has only what differs from the event before it.
        private void ReadEvents(ReadOnlySpan<byte> block, bool isMetadata)
        {
            int position = BinaryPrimitives.ReadInt16LittleEndian(block);
            Expect((block[2] & 1) != 0);
            (int metadata, int stack, int size) = (0, 0, 0);
            while (position < block.Length)
            {
                byte flags = block[position++];
                if ((flags & 1) != 0)
                {
                    metadata = (int)Variable(block, ref position);
                }

                if ((flags & 2) != 0)
                {
                    // The sequence number, the thread that captured the event and its processor.
                    Skip(block, ref position, 3);
                }

                if ((flags & 4) != 0)
                {
                    Skip(block, ref position, 1);
                }

                if ((flags & 8) != 0)
                {
                    stack = (int)Variable(block, ref position);
                }

                Skip(block, ref position, 1);
                position += ((flags & 16) != 0 ? 16 : 0) + ((flags & 32) != 0 ? 16 : 0);
                if ((flags & 128) != 0)
                {
                    size = (int)Variable(block, ref position);
                }

                ReadEvent(metadata & int.MaxValue, stack, block.Slice(position, size), isMetadata);
                position += size;
            }
        }

        private void ReadEvent(int metadata, int stack, ReadOnlySpan<byte> payload, bool isMetadata)
        {
            if (isMetadata)
            {
                string provider = Wide(payload[4..], out int length);
                _events[BinaryPrimitives.ReadInt32LittleEndian(payload)] = (provider, BinaryPrimitives.ReadInt32LittleEndian(payload[(4 + length)..]));
                return;
            }

            (string source, int id) = _events.GetValueOrDefault(metadata, ("", 0));
            if (source == Sampler)
            {
                Samples.Add(stack);
            }
            else if (source == Rundown && id == MethodEnd)
            {
                // The IDs of the method and of its module, 8 bytes each; the address, the size, the token and the flags; the type and the method.
                string type = Wide(payload[36..], out int length);
                string method = Wide(payload[(36 + length)..], out _);
                Methods.Add(new CompiledMethod(BinaryPrimitives.ReadUInt64LittleEndian(payload[16..]), BinaryPrimitives.ReadUInt32LittleEndian(payload[24..]), type, method));
            }
        }

        private static void Skip(ReadOnlySpan<byte> block, ref int position, int count)
        {
            for (int i = 0; i < count; i++)
            {
                _ = Variable(block, ref position);
            }
        }

        // Seven bits in each byte, the lowest first.
        private static ulong Variable(ReadOnlySpan<byte> block, ref int position)
        {
            ulong value = 0;
            for (int shift = 0; ; shift += 7)
            {
                byte next = block[position++];
                value |= (ulong)(next & 0x7F) << shift;
                if (next < 0x80)
                {
                    return value;
                }
            }
        }

        // UTF-16 with a zero at its end, which counts for the length in bytes.
        private static string Wide(ReadOnlySpan<byte> payload, out int length)
        {
            ReadOnlySpan<char> text = MemoryMarshal.Cast<byte, char>(payload);
            text = text[..text.IndexOf('\0')];
            length = (text.Length + 1) * 2;
            return text.ToString();
        }
    }
}
