// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Conformance.Ppt;

/// <summary>A difference between the records of two files.</summary>
/// <param name="Path">Where, as the types from the root, for example <c>SlideContainer(256)/DrawingContainer/…</c>.</param>
/// <param name="Kind"><c>missing</c>, <c>added</c> or <c>changed</c>.</param>
/// <param name="Type">The name of the record type.</param>
/// <param name="Detail">The sizes, or the first byte that differs.</param>
public sealed record RecordDifference(string Path, string Kind, string Type, string Detail)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        return Kind + " " + Path + ": " + Detail;
    }
}

/// <summary>
/// Compares two binary presentations record by record (T22.26.02, TR-PPT-002), without the reader of the library. Only what the file means is compared: the objects of the newest version, each at the place that
/// refers to it. That makes the normalizations of TR-PPT-002 disappear: one user edit instead of a chain, another order and other numbers of the persist objects, and counts, offsets and hashes that follow from
/// the rest.
/// </summary>
/// <remarks>
/// Three kinds of data can state the same thing in several ways, and are compared by what they say: property tables (<see cref="PropertyTable"/>), packages in a record (<see cref="PackageContent"/>) and
/// the storages of embedded objects (<see cref="StorageContent"/>).
/// </remarks>
internal sealed class RecordTreeComparer
{
    private const int HeaderSize = 8;
    private const int DocumentAtom = 0x03E9;
    private const int SlidePersistAtom = 0x03F3;
    private const int DocumentInformation = 0x07D0;
    private const int VbaInfo = 0x03FF;
    private const int VbaInfoAtom = 0x0400;
    private const int ExternalOleObjectAtom = 0x0FC3;
    private const int ExternalOleControl = 0x0FFB;
    private const int ExternalOleObjectStg = 0x1011;
    private const int BlipStore = 0xF001;
    private const int DrawingGroup = 0xF006;
    private const int BlipStoreEntry = 0xF007;
    private const int GroupContainer = 0xF003;
    private const int ShapeContainer = 0xF004;
    private const int ShapeAtom = 0xF00A;
    private const int Drawing = 0xF008;
    private const int Text = 0x0FBA;
    private const int Sound = 0x07E6;
    private const int SoundDataBlob = 0x07E7;
    private const int SoundIdentifier = 2;
    private const int ObjectReference = 0x0BC1;
    private const int MediaAtom = 0x1004;
    private const int EmbeddedWave = 0x100F;
    private const int EmbeddedWaveAtom = 0x1013;
    private const int InteractiveInfo = 0x0FF2;
    private const int ClientTextbox = 0xF00D;
    private const int TextHeader = 0x0F9F;
    private const int TagData = 0x138B;
    private const int CommentAtom = 0x2EE1;
    private const int BlipEntity = 0x07F9;
    private const int Solver = 0xF005;
    private const int ConnectorRule = 0xF012;
    private const int InteractiveInfoAtom = 0x0FF3;
    private const int TextInteractiveInfoAtom = 0x0FDF;
    private const int ExternalHyperlink = 0x0FD7;
    private const int ExternalHyperlinkAtom = 0x0FD3;
    private const byte HasOtherData = 4;

    private static readonly Lazy<Dictionary<int, string>> s_names = new(ReadNames);

    private readonly List<RecordDifference> _differences = [];

    private RecordTreeComparer()
    {
    }

    /// <summary>Finds the containers where the flag of a group and the place of the shape do not agree. PowerPoint wants to repair a file that has one.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The paths of the shapes that have the flag without being the first of a group, and of those that are the first without the flag.</returns>
    public static IReadOnlyList<string> FindWrongGroups(byte[] file)
    {
        var wrong = new List<string>();
        Visit(Tree.Read(file), string.Empty);
        return wrong;

        void Visit(Node node, string path)
        {
            for (int i = 0; i < node.Children.Count; i++)
            {
                Node child = node.Children[i];
                string place = string.Create(CultureInfo.InvariantCulture, $"{path}/{Name(child.Type)}[{i}]");
                if (child.Type == ShapeContainer && child.Children.Find(static record => record.Type == ShapeAtom) is { Data.Length: 8 } header
                    && (header.Data[4] & 1) != 0 != (node.Type == GroupContainer && i == 0))
                {
                    wrong.Add(place);
                }

                Visit(child, place);
            }
        }
    }

    /// <summary>Compares two files.</summary>
    /// <param name="expected">The source.</param>
    /// <param name="actual">What was written.</param>
    /// <returns>The differences, in the order of the source.</returns>
    public static IReadOnlyList<RecordDifference> Compare(byte[] expected, byte[] actual)
    {
        var comparer = new RecordTreeComparer();
        Node source = Tree.Read(expected);
        RemoveSoundsWithoutData(source);
        RemoveCounts(source);
        RemoveEmptyActions(source);
        Node written = Tree.Read(actual);
        RemoveCounts(written);
        RemoveEmptyActions(written);
        comparer.Compare(source, written, string.Empty);
        return comparer._differences;
    }

    // PowerPoint asks to repair a file that lists a sound without its data, so a save leaves out the sound, the object that plays it and the reference of the shape, which is then the picture that it shows.
    private static void RemoveSoundsWithoutData(Node root)
    {
        var sounds = new HashSet<string>(StringComparer.Ordinal);
        var objects = new HashSet<int>();
        Remove(root, node =>
        {
            bool isSilent = node.Type == Sound && !node.Children.Exists(static record => record.Type == SoundDataBlob);
            return isSilent && node.Children.Find(static record => record is { Type: Text, Instance: SoundIdentifier }) is { } id && sounds.Add(Encoding.Unicode.GetString(id.Data));
        });
        if (sounds.Count == 0)
        {
            return;
        }

        Remove(root, node => node.Type == EmbeddedWave
            && node.Children.Find(static record => record.Type == EmbeddedWaveAtom) is { } wave && sounds.Contains(Number(wave).ToString(CultureInfo.InvariantCulture))
            && node.Children.Find(static record => record.Type == MediaAtom) is { } medium && objects.Add(Number(medium)));
        foreach (Node page in Descendants(root).Where(static node => node.Type == SlidePersistAtom).ToArray())
        {
            if (Remove(page, node => node.Type == ObjectReference && objects.Contains(Number(node))))
            {
                page.Data[4] |= HasOtherData;
            }
        }

        static int Number(Node node)
        {
            return BinaryPrimitives.ReadInt32LittleEndian(node.Data);
        }

        static bool Remove(Node node, Predicate<Node> isGone)
        {
            bool any = node.Children.RemoveAll(isGone) > 0;
            foreach (Node child in node.Children)
            {
                any |= Remove(child, isGone);
            }

            return any;
        }
    }

    // The table of the shape numbers is counted anew, so only its length counts. PowerPoint leaves numbers at its end for drawings that the file does not have: the layouts of a master, which are no slides.
    private static void RemoveCounts(Node root)
    {
        const int Head = 16;
        const int Cluster = 8;
        HashSet<int> drawings = [.. Descendants(root).Where(static node => node.Type == Drawing).Select(static node => node.Instance)];
        Replace(root);

        void Replace(Node node)
        {
            for (int i = 0; i < node.Children.Count; i++)
            {
                Node child = node.Children[i];
                if (child.Type != DrawingGroup)
                {
                    Replace(child);
                    continue;
                }

                int end = child.Data.Length;
                while (end >= Head + Cluster && !drawings.Contains(BinaryPrimitives.ReadInt32LittleEndian(child.Data.AsSpan(end - Cluster))))
                {
                    end -= Cluster;
                }

                node.Children[i] = child with { Data = new byte[end] };
            }
        }
    }

    // An action that does nothing, and a link to an entry without a name, an address and a place. LibreOffice writes the second for what it cannot express, such as a custom show.
    private static void RemoveEmptyActions(Node root)
    {
        HashSet<int> empty = [.. Descendants(root).Where(static node => node is { Type: ExternalHyperlink, Children: [{ Type: ExternalHyperlinkAtom, Data.Length: 4 }] }).Select(static node => BinaryPrimitives.ReadInt32LittleEndian(node.Children[0].Data))];
        foreach (Node node in Descendants(root).Append(root).ToArray())
        {
            for (int i = node.Children.Count - 1; i >= 0; i--)
            {
                if (node.Children[i] is { Type: InteractiveInfo, Children: [{ Type: InteractiveInfoAtom, Data: { Length: 16 } data }] } && IsNothing(data))
                {
                    node.Children.RemoveRange(i, i + 1 < node.Children.Count && node.Children[i + 1].Type == TextInteractiveInfoAtom ? 2 : 1);
                }
            }
        }

        bool IsNothing(byte[] data)
        {
            const int Link = 4;
            return !data.AsSpan(0, 4).ContainsAnyExcept((byte)0) && data[11] == 0 && (data[8] == 0 || (data[8] == Link && empty.Contains(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4)))));
        }
    }

    private static IEnumerable<Node> Descendants(Node node)
    {
        return node.Children.SelectMany(static child => Descendants(child).Prepend(child));
    }

    private void Compare(Node expected, Node actual, string path)
    {
        if (!expected.Data.AsSpan().SequenceEqual(actual.Data))
        {
            int at = expected.Data.AsSpan().CommonPrefixLength(actual.Data);
            string detail = PropertyTable.IsTable(expected.Type)
                ? PropertyTable.Describe(expected.Data, actual.Data)
                : string.Create(CultureInfo.InvariantCulture, $"{expected.Data.Length} and {actual.Data.Length} bytes, first at {at}: {Hex(expected.Data, at)} and {Hex(actual.Data, at)}");
            _differences.Add(new RecordDifference(path, "changed", Name(expected.Type), detail));
        }

        // The longest common order of the types; what is left over on a side is missing or added.
        List<Node> left = expected.Children;
        List<Node> right = actual.Children;
        int[,] length = new int[left.Count + 1, right.Count + 1];
        for (int i = left.Count - 1; i >= 0; i--)
        {
            for (int j = right.Count - 1; j >= 0; j--)
            {
                length[i, j] = left[i].Key == right[j].Key ? length[i + 1, j + 1] + 1 : Math.Max(length[i + 1, j], length[i, j + 1]);
            }
        }

        for (int i = 0, j = 0; i < left.Count || j < right.Count;)
        {
            if (i < left.Count && j < right.Count && left[i].Key == right[j].Key)
            {
                Compare(left[i], right[j], path + "/" + Label(left[i], i));
                i++;
                j++;
            }
            else if (j == right.Count || (i < left.Count && length[i + 1, j] >= length[i, j + 1]))
            {
                _differences.Add(new RecordDifference(path + "/" + Label(left[i], i), "missing", Name(left[i].Type), Size(left[i])));
                i++;
            }
            else
            {
                _differences.Add(new RecordDifference(path + "/" + Label(right[j], j), "added", Name(right[j].Type), Size(right[j])));
                j++;
            }
        }
    }

    private static string Size(Node node)
    {
        return node.Children.Count > 0 ? node.Children.Count.ToString(CultureInfo.InvariantCulture) + " records" : Hex(node.Data, 0);
    }

    private static string Hex(byte[] data, int at)
    {
        return Convert.ToHexString(data.AsSpan(at, Math.Min(16, data.Length - at)));
    }

    private static string Label(Node node, int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Name(node.Type)}[{index}]");
    }

    private static string Name(int type)
    {
        return s_names.Value.GetValueOrDefault(type) ?? "0x" + type.ToString("X4", CultureInfo.InvariantCulture);
    }

    // The table that the record types of the library are generated from: type, name, ...
    private static Dictionary<int, string> ReadNames()
    {
        using Stream stream = typeof(RecordTreeComparer).Assembly.GetManifestResourceStream("ppt-records.csv")!;
        using var reader = new StreamReader(stream);
        var names = new Dictionary<int, string>();
        while (reader.ReadLine() is { } line)
        {
            string[] cells = line.Split(',');
            if (cells[0].StartsWith("0x", StringComparison.Ordinal))
            {
                names[int.Parse(cells[0].AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)] = cells[1];
            }
        }

        return names;
    }

    internal sealed record Node(int Type, int Instance, byte[] Data, List<Node> Children)
    {
        // The instance says what a record is, for example which list or which text; in these it is a count.
        public (int Type, int Instance) Key => (Type, Type is DrawingGroup or Drawing or 0xF001 || PropertyTable.IsTable(Type) ? 0 : Instance);
    }

    private sealed class Tree(byte[] document, Dictionary<int, int> persisted)
    {
        private readonly HashSet<int> _open = [];

        public static Node Read(byte[] file)
        {
            using var scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(DiagnosticsSinks.Null));
            using var compound = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
            byte[] document = Stream(compound, "PowerPoint Document");
            byte[] user = Stream(compound, "Current User");
            var persisted = new Dictionary<int, int>();
            int id = 0;
            for (int edit = Int(user, 16), count = 0; edit != 0 && count < 1000; edit = Int(document, edit + 16), count++)
            {
                id = id == 0 ? Int(document, edit + 24) : id;
                int directory = Int(document, edit + 20);
                int end = directory + HeaderSize + Int(document, directory + 4);
                for (int at = directory + HeaderSize; at < end;)
                {
                    int entry = Int(document, at);
                    int number = (int)((uint)entry >> 20);
                    for (int i = 0; i < number; i++)
                    {
                        _ = persisted.TryAdd((entry & 0xFFFFF) + i, Int(document, at + 4 + (i * 4)));
                    }

                    at += 4 + (number * 4);
                }
            }

            var root = new Node(0, 0, [], []);
            new Tree(document, persisted).Follow(id, root);
            return root;
        }

        // Reads the record that a persist number stands for, as a child of the record that refers to it.
        private void Follow(int id, Node parent)
        {
            if (persisted.TryGetValue(id, out int at) && _open.Add(id))
            {
                Read(at, parent);
                _ = _open.Remove(id);
            }
        }

        private int Read(int at, Node parent)
        {
            int head = BinaryPrimitives.ReadUInt16LittleEndian(document.AsSpan(at));
            int type = BinaryPrimitives.ReadUInt16LittleEndian(document.AsSpan(at + 2));
            int start = at + HeaderSize;
            int end = start + Math.Clamp(Int(document, at + 4), 0, document.Length - start);
            bool isContainer = (head & 0xF) == 0xF;
            var node = new Node(type, head >> 4, isContainer ? [] : document[start..end], []);
            parent.Children.Add(node);
            if (isContainer)
            {
                for (int child = start; child + HeaderSize <= end;)
                {
                    child = Read(child, node);
                }

                if (type == ShapeContainer)
                {
                    PropertyTable.Normalize(node);
                }
                else if (type == BlipStore && node.Children.Count == 0)
                {
                    _ = parent.Children.Remove(node);
                }
                else if (type == InteractiveInfo && node is { Instance: 1, Children: [{ Type: InteractiveInfo, Data: var hover }] } && !hover.AsSpan().ContainsAnyExcept((byte)0))
                {
                    // LibreOffice writes this behind every action: no action for the pointer, in a record of the wrong type.
                    _ = parent.Children.Remove(node);
                }
                else if (type == Solver)
                {
                    // A rule with no shape at either end says nothing. PowerPoint writes one for each connector, and LibreOffice none.
                    _ = node.Children.RemoveAll(static rule => rule is { Type: ConnectorRule, Data.Length: 24 } && !rule.Data.AsSpan(4, 8).ContainsAnyExcept((byte)0));
                    node = node with { Instance = node.Children.Count };
                    parent.Children[^1] = node;
                    if (node.Children.Count == 0)
                    {
                        parent.Children.RemoveAt(parent.Children.Count - 1);
                    }
                }
                else if (type == ClientTextbox && node.Children is [{ Type: TextHeader }])
                {
                    // The header of a text that is not there. LibreOffice leaves it out.
                    node.Children.Clear();
                }
                else if (type == DocumentInformation)
                {
                    // A list without an order. LibreOffice has an entry for the macros also in a file without any.
                    _ = node.Children.RemoveAll(static child => child.Type == VbaInfo && child.Children is [{ Data: [0, 0, 0, 0, 0, 0, 0, 0, ..] }]);
                    List<Node> sorted = [.. node.Children.OrderBy(static child => child.Type).ThenBy(static child => child.Instance)];
                    node.Children.Clear();
                    node.Children.AddRange(sorted);
                }

                return end;
            }

            // Fields that are numbers of persist objects, and those that follow from other records.
            switch (type)
            {
                case SlidePersistAtom:
                    Reference(node, 0);
                    break;
                case DocumentAtom:
                    Reference(node, 24);
                    Reference(node, 28);
                    break;
                case VbaInfoAtom:
                    Reference(node, 0);
                    break;
                case ExternalOleObjectAtom or ExternalOleControl:
                    Reference(node, 16);
                    if (node is { Type: ExternalOleObjectAtom, Data.Length: 24 })
                    {
                        // [MS-PPT]: unused, which a reader ignores. LibreOffice leaves any number there.
                        node.Data.AsSpan(20, 4).Clear();
                    }

                    break;
                case Drawing:
                    node.Data.AsSpan().Clear();
                    break;
                case TagData when IsRecords(start, end):
                    // The records of a tag, each of a type of its own, in the order of the program.
                    for (int child = start; child < end;)
                    {
                        child = Read(child, node);
                    }

                    List<Node> ordered = [.. node.Children.OrderBy(static child => child.Type)];
                    node.Children.Clear();
                    node.Children.AddRange(ordered);
                    parent.Children[^1] = node with { Data = [] };
                    break;
                case CommentAtom when node.Data.Length >= 20:
                    // The day of the week follows from the date.
                    node.Data.AsSpan(8, 2).Clear();
                    break;
                case BlipEntity when node.Data.Length >= 2:
                    // [MS-PPT]: unused, which a reader ignores.
                    node.Data[1] = 0;
                    break;
                case ConnectorRule when node.Data.Length >= 4:
                    // The number of the rule, which nothing refers to.
                    node.Data.AsSpan(0, 4).Clear();
                    break;
                case BlipStoreEntry when node.Data.Length >= 36:
                    // The tag, which is a mark of the program itself, the size, the number of the users and the place in the Pictures stream; the hash of the picture stays.
                    node.Data.AsSpan(18, 14).Clear();
                    break;
                case ExternalOleObjectStg:
                    parent.Children[^1] = node with { Data = StorageContent.Read(node.Data, isCompressed: node.Instance == 1) };
                    break;
                default:
                    if (PackageContent.TryRead(node.Data, out byte[]? content))
                    {
                        parent.Children[^1] = node with { Data = content };
                    }

                    break;
            }

            return end;
        }

        private bool IsRecords(int at, int end)
        {
            while (at + HeaderSize <= end && Int(document, at + 4) is >= 0 and var length && length <= end - at - HeaderSize)
            {
                at += HeaderSize + length;
            }

            return at == end;
        }

        private void Reference(Node node, int at)
        {
            if (at + 4 <= node.Data.Length)
            {
                int id = Int(node.Data, at);
                node.Data.AsSpan(at, 4).Clear();
                if (id != 0)
                {
                    Follow(id, node);
                }
            }
        }

        private static byte[] Stream(CompoundFile file, string name)
        {
            using Stream stream = file.Root.GetStream(name)!.OpenRead();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }

        private static int Int(byte[] data, int at)
        {
            return BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at));
        }
    }
}
