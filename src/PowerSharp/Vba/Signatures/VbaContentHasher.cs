// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba.Compression;
using PowerSharp.Vba.Dir;
using PowerSharp.Vba.Modules;

namespace PowerSharp.Vba.Signatures;

/// <summary>The digest that a signature of a project holds, and what it was computed over.</summary>
/// <param name="digest">The digest.</param>
/// <param name="covered">The streams and storages of the project whose content went into the digest.</param>
/// <param name="uncovered">The streams and storages with code or forms that the scheme leaves out.</param>
internal sealed class VbaContentDigest(byte[] digest, IReadOnlyList<string> covered, IReadOnlyList<string> uncovered)
{
    public byte[] Digest { get; } = digest;

    public IReadOnlyList<string> Covered { get; } = covered;

    public IReadOnlyList<string> Uncovered { get; } = uncovered;
}

/// <summary>
/// Computes the content hash of a stored VBA project for each signature scheme (T33.07.02, FR-VBA-123): the Content Hash of [MS-OVBA] 2.4.2.3 for the legacy scheme, the
/// Agile Content Hash of 2.4.2.4, which adds the forms, and the V3 Content Hash of 2.4.2.7, which adds the references, the module attributes and the <c>PROJECT</c> stream.
/// </summary>
/// <remarks>
/// <para>
/// The hash is over the bytes as they are stored, never over the decoded model, so that no difference is lost in decoding. Everything is fed to the hash as it is read: a
/// project is never in memory as a whole.
/// </para>
/// <para>
/// No scheme covers the compiled code (<c>_VBA_PROJECT</c> and the performance caches in front of the sources), and the legacy scheme does not cover the forms. They are named
/// in <see cref="VbaContentDigest.Uncovered"/>.
/// </para>
/// <para>
/// <b>Measured.</b> All three hashes are those of two projects that PowerPoint 16.0 signed: one with a standard module, and one with a class, a form, a control library and text that is
/// not ASCII. The V3 hash differs from a plain reading of the text in four points. A value of the <c>PROJECT</c> stream is hashed without its quotation marks (2.4.2.6). The library
/// identifier of a registered reference is hashed as UTF-16, with the size of its stored form in front; those of a control and of an original library as they are stored (2.4.2.5). The
/// control that follows an original library is hashed like one that stands alone. And a source that ends with a line end has no empty line after it.
/// </para>
/// </remarks>
internal static class VbaContentHasher
{
    private const int FormBlockBytes = 1023;
    private const byte LineFeed = 0x0A;
    private const byte CarriageReturn = 0x0D;

    // [MS-OVBA] 2.4.2.5, DefaultAttributes: the attribute lines that the V3 scheme leaves out because every document module has them.
    private static readonly byte[][] s_defaultAttributes =
    [
        [.. "Attribute VB_Base = \"0{00020820-0000-0000-C000-000000000046}\""u8],
        [.. "Attribute VB_GlobalNameSpace = False"u8],
        [.. "Attribute VB_Creatable = False"u8],
        [.. "Attribute VB_PredeclaredId = True"u8],
        [.. "Attribute VB_Exposed = True"u8],
        [.. "Attribute VB_TemplateDerived = False"u8],
        [.. "Attribute VB_Customizable = True"u8],
    ];

    /// <summary>Computes the content hash of a project.</summary>
    /// <param name="storage">The opened project.</param>
    /// <param name="scheme">The scheme of the signature.</param>
    /// <param name="algorithm">The hash algorithm that the signature names.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The digest.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">A stream of the project cannot be read.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A stream is larger than the limits of a project allow.</exception>
    internal static VbaContentDigest Compute(VbaProjectStorage storage, VbaSignatureScheme scheme, HashAlgorithmName algorithm, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(scope);
        using var sink = new Sink(algorithm);
        var covered = new List<string> { Path(VbaProjectStorage.DirStreamName) };
        var uncovered = new List<string>();
        if (storage.VbaProjectStream is { } compiled)
        {
            uncovered.Add(Path(compiled.Name));
        }

        // Several records can name one stream or one storage, so the size of the file does not bound what is hashed.
        var budget = new VbaContentBudget(scope);
        Encoding encoding;
        using (var dir = DirStreamReader.Open(storage.DirStream, scope))
        {
            _ = dir.ReadProjectInformation();
            encoding = dir.Encoding;
            DirModulesSection section = ModuleReader.ReadRecords(dir, scope);
            var modules = new ModuleSources(storage, section, covered, budget, scope);
            if (scheme == VbaSignatureScheme.V3)
            {
                AppendV3Content(dir.Data.Span, modules, encoding, sink);
            }
            else
            {
                AppendContent(dir.Data.Span, modules, sink);
            }
        }

        var project = ProjectLines.Read(storage.ProjectStream, encoding, scope);
        switch (scheme)
        {
            case VbaSignatureScheme.V3:
                AppendProject(storage, project, sink, covered, budget, scope);
                break;
            case VbaSignatureScheme.Agile:
                foreach (string designer in project.Designers)
                {
                    AppendDesigner(storage, designer, sink, covered, budget, scope);
                }

                break;
            default:
                foreach (string designer in project.Designers)
                {
                    if (storage.File.Root.GetStorage(designer) is { } form)
                    {
                        uncovered.Add(form.Name);
                    }
                }

                break;
        }

        return new VbaContentDigest(sink.Finish(), covered, uncovered);
    }

    // 2.4.2.1, Content Normalized Data.
    private static void AppendContent(ReadOnlySpan<byte> dir, ModuleSources modules, Sink sink)
    {
        // The records may stand in another order than the hash wants only in a damaged stream: they are looked up, as the name and the constants come first.
        foreach (ushort id in (ReadOnlySpan<ushort>)[DirRecordIds.Name, DirRecordIds.Constants])
        {
            for (var records = new RecordWalker(dir); records.MoveNext();)
            {
                if (records.Id == id)
                {
                    sink.Append(records.Data);
                    break;
                }
            }
        }

        for (var records = new RecordWalker(dir); records.MoveNext() && records.Id != DirRecordIds.Modules;)
        {
            if (records.Id == DirRecordIds.ReferenceRegistered)
            {
                sink.Append([0x7B]);
            }
            else if (records.Id == DirRecordIds.ReferenceProject)
            {
                // The fields of the record up to the first zero byte, which is as a rule in the size that they start with.
                int end = records.Data.IndexOf((byte)0);
                sink.Append(end < 0 ? records.Data : records.Data[..end]);
            }
        }

        while (modules.TryRead(out VbaDecompressedBuffer? source))
        {
            using (source)
            {
                for (var lines = new LineWalker(source is null ? [] : source.Span); lines.MoveNext();)
                {
                    if (!StartsWithIgnoreCase(lines.Current, "attribute"u8))
                    {
                        lines.AppendTo(sink);
                    }
                }
            }
        }
    }

    // 2.4.2.5, V3 Content Normalized Data. The records of the stream are walked once; what the algorithm leaves out of a record is said where it is handled.
    private static void AppendV3Content(ReadOnlySpan<byte> dir, ModuleSources modules, Encoding encoding, Sink sink)
    {
        bool inModules = false;
        ReadOnlySpan<byte> name = default;
        ReadOnlySpan<byte> unicodeName = default;
        for (var records = new RecordWalker(dir); records.MoveNext();)
        {
            if (inModules)
            {
                switch (records.Id)
                {
                    case ModuleRecordIds.ProjectCookie:
                        sink.Append(records.Header);
                        break;
                    case ModuleRecordIds.Name:
                        name = records.Data;
                        unicodeName = default;
                        break;
                    case ModuleRecordIds.NameUnicode:
                        unicodeName = records.Data;
                        break;
                    case ProceduralModuleId or ModuleRecordIds.ReadOnly or ModuleRecordIds.Private:
                        sink.Append(records.Header);
                        break;
                    case ModuleRecordIds.Terminator:
                        AppendV3Module(modules, unicodeName.IsEmpty ? name : unicodeName, sink);
                        break;
                    case DirRecordIds.Terminator:
                        sink.Append(records.Header);
                        return;
                    default:
                        break;
                }

                continue;
            }

            switch (records.Id)
            {
                // The identifier and the size, not the value.
                case DirRecordIds.SysKind or DirRecordIds.CodePage or DirRecordIds.DocString or DirRecordIds.DocStringUnicode or DirRecordIds.HelpFile1 or DirRecordIds.HelpFile2
                    or DirRecordIds.HelpContext:
                    sink.Append(records.Header);
                    break;
                case DirRecordIds.Modules:
                    sink.Append(records.Header);
                    inModules = true;
                    break;

                // The whole record. The extended name of a control is one of these too.
                case DirRecordIds.Lcid or DirRecordIds.LcidInvoke or DirRecordIds.Name or DirRecordIds.LibFlags or DirRecordIds.Version or DirRecordIds.Constants
                    or DirRecordIds.ConstantsUnicode or DirRecordIds.ReferenceName or DirRecordIds.ReferenceNameUnicode or DirRecordIds.ReferenceOriginal:
                    sink.Append(records.Whole);
                    break;

                // The identifier and the data; the algorithm leaves out the size of the record.
                case DirRecordIds.ReferenceRegistered:
                    sink.Append(records.Header[..sizeof(ushort)]);
                    AppendLibrary(records.Data, encoding, sink);
                    break;
                case DirRecordIds.ReferenceProject or DirRecordIds.ReferenceControl or DirRecordIds.ReferenceControlExtended:
                    sink.Append(records.Header[..sizeof(ushort)]);
                    sink.Append(records.Data);
                    break;
                default:
                    break;
            }
        }
    }

    // SizeOfLibid, Libid and two reserved fields. Office hashes the identifier as UTF-16, the size in front of it as it is stored (measured).
    private static void AppendLibrary(ReadOnlySpan<byte> data, Encoding encoding, Sink sink)
    {
        if (data.Length < sizeof(uint) || BinaryPrimitives.ReadUInt32LittleEndian(data) is var size && size > (uint)(data.Length - sizeof(uint)))
        {
            sink.Append(data);
            return;
        }

        int end = sizeof(uint) + (int)size;
        sink.Append(data[..sizeof(uint)]);
        sink.Append(Encoding.Unicode.GetBytes(encoding.GetString(data[sizeof(uint)..end])));
        sink.Append(data[end..]);
    }

    // MODULETYPE of a procedural module; that of the other kinds is not hashed.
    private const ushort ProceduralModuleId = 0x0021;

    private static void AppendV3Module(ModuleSources modules, ReadOnlySpan<byte> name, Sink sink)
    {
        if (!modules.TryRead(out VbaDecompressedBuffer? source))
        {
            return;
        }

        using (source)
        {
            bool isNamed = false;
            for (var lines = new LineWalker(source is null ? [] : source.Span); lines.MoveNext();)
            {
                if (StartsWithIgnoreCase(lines.Current, "attribute"u8) && (StartsWithIgnoreCase(lines.Current, "Attribute VB_Name = "u8) || IsDefaultAttribute(lines.Current)))
                {
                    continue;
                }

                // Nothing after the last line end is no line here (measured).
                if (lines.IsLast && lines.Current.IsEmpty)
                {
                    break;
                }

                isNamed = true;
                lines.AppendTo(sink);
                sink.Append([LineFeed]);
            }

            if (isNamed)
            {
                sink.Append(name);
                sink.Append([LineFeed]);
            }
        }
    }

    private static bool IsDefaultAttribute(ReadOnlySpan<byte> line)
    {
        foreach (byte[] attribute in s_defaultAttributes)
        {
            if (line.SequenceEqual(attribute))
            {
                return true;
            }
        }

        return false;
    }

    // 2.4.2.6, Project Normalized Data.
    private static void AppendProject(VbaProjectStorage storage, ProjectLines project, Sink sink, List<string> covered, VbaContentBudget budget, OperationScope scope)
    {
        if (storage.ProjectStream is null)
        {
            return;
        }

        covered.Add(VbaProjectStorage.ProjectStreamName);
        foreach ((string key, string value) in project.Properties)
        {
            if (ProjectLines.IsDesigner(key))
            {
                AppendDesigner(storage, project.NameOf(value), sink, covered, budget, scope);
            }

            if (key.ToUpperInvariant() is "ID" or "DOCUMENT" or "CMG" or "DPB" or "GC")
            {
                continue;
            }

            sink.Append(Encoding.Latin1.GetBytes(key));
            bool isQuoted = value.Length >= 2 && value[0] == '"' && value[^1] == '"';
            sink.Append(Encoding.Latin1.GetBytes(isQuoted ? value[1..^1] : value));
        }

        if (project.HostExtender is { } lines)
        {
            sink.Append("Host Extender Info"u8);
            foreach (string line in lines)
            {
                sink.Append(Encoding.Latin1.GetBytes(line));
            }
        }
    }

    // 2.4.2.2, Forms Normalized Data: every stream of the storage of a form in blocks of 1,023 bytes, the last one filled with zeros.
    private static void AppendDesigner(VbaProjectStorage storage, string name, Sink sink, List<string> covered, VbaContentBudget budget, OperationScope scope)
    {
        if (storage.File.Root.GetStorage(name) is not { } designer)
        {
            return;
        }

        covered.Add(designer.Name);
        byte[] block = new byte[FormBlockBytes];
        var pending = new Stack<CfbEntry>();
        Push(designer);
        while (pending.Count > 0)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            CfbEntry entry = pending.Pop();
            if (entry is CfbStorage child)
            {
                Push(child);
                continue;
            }

            var stream = (CfbStreamEntry)entry;
            budget.Add(stream.Length, designer.Name);
            using Stream content = stream.OpenRead();
            for (int read; (read = content.ReadAtLeast(block, block.Length, throwOnEndOfStream: false)) > 0;)
            {
                block.AsSpan(read).Clear();
                sink.Append(block);
            }
        }

        void Push(CfbStorage parent)
        {
            for (int i = parent.Entries.Count - 1; i >= 0; i--)
            {
                pending.Push(parent.Entries[i]);
            }
        }
    }

    private static bool StartsWithIgnoreCase(ReadOnlySpan<byte> line, ReadOnlySpan<byte> start)
    {
        return line.Length >= start.Length && Ascii.EqualsIgnoreCase(line[..start.Length], start);
    }

    private static string Path(string stream)
    {
        return VbaProjectStorage.VbaStorageName + "/" + stream;
    }

    private sealed class Sink(HashAlgorithmName algorithm) : IDisposable
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(algorithm);

        internal void Append(ReadOnlySpan<byte> data)
        {
            _hash.AppendData(data);
        }

        internal byte[] Finish()
        {
            return _hash.GetHashAndReset();
        }

        public void Dispose()
        {
            _hash.Dispose();
        }
    }

    // The records of the dir stream as they are stored. DirStreamReader has checked every size before this runs; a record that does not fit ends the walk all the same.
    private ref struct RecordWalker
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _next;

        internal RecordWalker(ReadOnlySpan<byte> data)
        {
            _data = data;
        }

        internal ushort Id { get; private set; }

        internal ReadOnlySpan<byte> Header => Whole[..DirRecord.HeaderLength];

        internal ReadOnlySpan<byte> Data => Whole[DirRecord.HeaderLength..];

        internal ReadOnlySpan<byte> Whole { get; private set; }

        internal bool MoveNext()
        {
            ReadOnlySpan<byte> rest = _data[_next..];
            if (rest.Length < DirRecord.HeaderLength)
            {
                return false;
            }

            Id = BinaryPrimitives.ReadUInt16LittleEndian(rest);

            // The size of PROJECTVERSION is 4, and two numbers of 6 bytes follow it.
            uint size = Id == DirRecordIds.Version ? 6 : BinaryPrimitives.ReadUInt32LittleEndian(rest[sizeof(ushort)..]);
            if (size > (uint)(rest.Length - DirRecord.HeaderLength))
            {
                return false;
            }

            Whole = rest[..(DirRecord.HeaderLength + (int)size)];
            _next += Whole.Length;
            return true;
        }
    }

    // The lines of a source by the rule of the pseudocode: a CR ends a line, an LF ends one unless it follows a CR, and the text after the last end is a line too.
    private ref struct LineWalker
    {
        private readonly ReadOnlySpan<byte> _text;
        private int _next;
        private bool _isDone;

        internal LineWalker(ReadOnlySpan<byte> text)
        {
            _text = text;
        }

        internal ReadOnlySpan<byte> Current { get; private set; }

        internal readonly bool IsLast => _isDone;

        internal bool MoveNext()
        {
            if (_isDone)
            {
                return false;
            }

            ReadOnlySpan<byte> rest = _text[_next..];
            int end = rest.IndexOfAny(CarriageReturn, LineFeed);
            if (end < 0)
            {
                Current = rest;
                _isDone = true;
                return true;
            }

            Current = rest[..end];
            _next += end + 1;
            if (rest[end] == CarriageReturn && end + 1 < rest.Length && rest[end + 1] == LineFeed)
            {
                _next++;
            }

            return true;
        }

        internal readonly void AppendTo(Sink sink)
        {
            sink.Append(Current);
        }
    }

    // The sources of the modules in the order of the dir stream.
    private sealed class ModuleSources
    {
        private readonly VbaProjectStorage _storage;
        private readonly DirModulesSection _section;
        private readonly List<string> _covered;
        private readonly VbaContentBudget _budget;
        private readonly OperationScope _scope;
        private int _next;

        internal ModuleSources(VbaProjectStorage storage, DirModulesSection section, List<string> covered, VbaContentBudget budget, OperationScope scope)
        {
            _storage = storage;
            _section = section;
            _covered = covered;
            _budget = budget;
            _scope = scope;
        }

        // A module without a stream has no source; the caller disposes the buffer.
        internal bool TryRead(out VbaDecompressedBuffer? source)
        {
            source = null;
            if (_next >= _section.Modules.Count)
            {
                return false;
            }

            DirModuleRecord record = _section.Modules[_next++];
            if (ModuleReader.FindStream(_storage, record) is { } stream)
            {
                string path = Path(stream.Name);
                source = ModuleReader.ReadSourceBytes(stream, record.TextOffset.GetValueOrDefault(), _scope, path);
                _covered.Add(path);
                _budget.Add(source?.Length ?? 0, path);
            }

            return true;
        }
    }

    // The PROJECT stream, one character for each byte.
    private sealed class ProjectLines
    {
        private readonly Encoding _encoding;

        private ProjectLines(Encoding encoding)
        {
            _encoding = encoding;
        }

        internal List<(string Key, string Value)> Properties { get; } = [];

        internal IEnumerable<string> Designers
        {
            get
            {
                foreach ((string key, string value) in Properties)
                {
                    if (IsDesigner(key))
                    {
                        yield return NameOf(value);
                    }
                }
            }
        }

        internal List<string>? HostExtender { get; private set; }

        internal static ProjectLines Read(CfbStreamEntry? stream, Encoding encoding, OperationScope scope)
        {
            var result = new ProjectLines(encoding);
            if (ProjectStreamReader.Read(stream, Encoding.Latin1, scope) is not { } data)
            {
                return result;
            }

            foreach (ProjectStreamLine line in data.Lines)
            {
                int equals = line.Text.IndexOf('=', StringComparison.Ordinal);
                if (equals < 0)
                {
                    continue;
                }

                result.Properties.Add((line.Text[..equals], line.Text[(equals + 1)..]));
            }

            result.HostExtender = data.HostExtenderInfo is { } section ? [.. section.Lines] : null;
            return result;
        }

        internal static bool IsDesigner(string key)
        {
            return string.Equals(key, "BaseClass", StringComparison.OrdinalIgnoreCase);
        }

        // The name of a storage, in the code page of the project.
        internal string NameOf(string value)
        {
            return _encoding.GetString(Encoding.Latin1.GetBytes(value));
        }
    }
}
