// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Formats.Ppt.Timing;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.RoundTrip;

/// <summary>The records of a text in the file.</summary>
/// <param name="textBox">The records in the client text box, one behind the other, without those of links.</param>
/// <param name="linksAt">The place in <paramref name="textBox"/> where the first link was, or its length.</param>
/// <param name="tags">The <c>ProgBinaryTag</c> containers of the client data that extend the text, one behind the other; empty for none.</param>
internal sealed class PptTextRecords(byte[] textBox, int linksAt, byte[] tags)
{
    public byte[] TextBox { get; } = textBox;

    public int LinksAt { get; } = linksAt;

    public byte[] Tags { get; } = tags;

    /// <summary>Gets a value indicating whether the text names pictures of bullets by their places in the list of the document.</summary>
    internal bool HasPictures { get; init; }

    /// <summary>Gets the ranges of the links in the order of the file, with whether each is one for the pointer over the text.</summary>
    internal IReadOnlyList<(uint Begin, uint End, bool IsHover)> Links { get; init; } = [];
}

/// <summary>The entry of a link in the list of the external objects.</summary>
/// <param name="Id">The identifier.</param>
/// <param name="FriendlyName">The text that a person sees, which can be another one than the target.</param>
/// <param name="Target">The target.</param>
/// <param name="Location">The place in the target.</param>
internal sealed record PptLinkRecords(uint Id, string? FriendlyName, string? Target, string? Location)
{
    /// <summary>Gets the screen tip, or <see langword="null"/>.</summary>
    internal string? ScreenTip { get; init; }

    /// <summary>Gets the flags of the extension, or <see langword="null"/> when it has none.</summary>
    internal uint? Flags { get; init; }

    /// <summary>Gets the <c>hyperlinkType</c> of the action.</summary>
    internal PptLinkKind Kind { get; init; } = PptLinkKind.Nil;

    /// <summary>Gets the address of the entry in one piece.</summary>
    internal string Address => Join(Target, Location);

    /// <summary>Puts the two parts of an address together. Programs put the number sign into either of them, or into none.</summary>
    /// <param name="target">The address, or <see langword="null"/>.</param>
    /// <param name="location">The place in it, or <see langword="null"/>.</param>
    /// <returns>The address.</returns>
    internal static string Join(string? target, string? location)
    {
        return string.IsNullOrEmpty(location) ? target ?? string.Empty : target + "#" + location;
    }
}

/// <summary>The animation of a page.</summary>
/// <param name="records">The hash, the tree and the builds of PowerPoint 2002, one behind the other; empty for a page that has none.</param>
/// <param name="shapes">The identifiers of the shapes with an animation of PowerPoint 97, and its atom, or <see langword="null"/> for a medium without one.</param>
/// <param name="hasXml">Whether the page has its timing as XML too.</param>
internal sealed class PptTimingRecords(byte[] records, IReadOnlyList<AnimatedShape> shapes, bool hasXml)
{
    public byte[] Records { get; } = records;

    public IReadOnlyList<AnimatedShape> Shapes { get; } = shapes;

    public bool HasXml { get; } = hasXml;
}

/// <summary>What a binary shape says about itself, without its text and its data.</summary>
/// <param name="shapeType">The shape type.</param>
/// <param name="flags">The flags.</param>
/// <param name="properties">One property table with the properties of all tables of the shape, except those that name other records or another shape; empty for none.</param>
/// <param name="anchor">The anchor with its header, or <see langword="null"/>.</param>
/// <param name="hasOwnId">Whether a record says which identifier the shape has in DrawingML.</param>
internal sealed class PptShapeRecords(ushort shapeType, OfficeArtShapeFlags flags, byte[] properties, byte[]? anchor, bool hasOwnId)
{
    public ushort ShapeType { get; } = shapeType;

    public OfficeArtShapeFlags Flags { get; } = flags;

    public byte[] Properties { get; } = properties;

    public byte[]? Anchor { get; } = anchor;

    public bool HasOwnId { get; } = hasOwnId;

    /// <summary>Gets the places in <see cref="Properties"/> of the indexes of pictures, and the pictures.</summary>
    internal IReadOnlyList<(int Offset, uint Index, ImageReference Picture)> Pictures { get; init; } = [];

    /// <summary>Gets a value indicating whether the shape has a text box. One that stands as a picture for a shape with text has none.</summary>
    internal bool HasTextBox { get; init; }

    /// <summary>Gets the placeholder atom of the shape, or <see langword="null"/>.</summary>
    internal PptPlaceholderAtom? Placeholder { get; init; }

    /// <summary>Gets a value indicating whether the shape has client data, which can be empty.</summary>
    internal bool HasClientData { get; init; }

    /// <summary>Gets a value indicating whether the shape shows an object or a control of the file.</summary>
    internal bool HasObject { get; init; }

    /// <summary>Gets a value indicating whether the softness of the shadow stood in the primary property table.</summary>
    internal bool HasSoftnessInPrimary { get; init; }

    /// <summary>Gets the group that stands for one shape of the model, or <see langword="null"/>.</summary>
    internal PptGroupRecords? Group { get; init; }
}

/// <summary>A group of shapes that stands for one shape, which PowerPoint writes when the format has no form for a shape: a shape and pictures of its effects.</summary>
/// <param name="Bytes">The <c>OfficeArtSpgrContainer</c> with its header.</param>
/// <param name="ShapeIds">The places of the identifiers of its shapes, that of the group first.</param>
/// <param name="Pictures">The places of the indexes of pictures, and the pictures.</param>
internal sealed record PptGroupRecords(byte[] Bytes, IReadOnlyList<int> ShapeIds, IReadOnlyList<(int Offset, uint Index, ImageReference Picture)> Pictures)
{
    /// <summary>Gets the entries of the list of external objects that its shapes link to.</summary>
    internal IReadOnlyList<uint> Links { get; init; } = [];
}

/// <summary>
/// Knows how the binary file that was read says what the presentation still says, so that a save says it in the same way (FR-PPT-290, TR-PPT-002): the records of the texts, the text styles
/// of the masters, the fonts with their indexes, and the types, properties and identifiers of the shapes.
/// </summary>
/// <remarks>
/// <para>
/// The text of a slide states what differs from the styles of its master, and the same text can be stated in more than one way: PowerPoint repeats some values that the master has, gives
/// the levels that a text does not use their margins in the ruler, and says for each run whether its language is known. The model has the text and not the way it was stated. So the records
/// are kept for as long as nothing that they depend on has changed.
/// </para>
/// <para>
/// So it is with a shape: PowerPoint states neither what the format has by default nor what a placeholder has from its master, and a preset can stand for more than one shape type of the format.
/// </para>
/// <para>
/// It listens to the change feed, as <see cref="ShapePackageStates"/> does. An edit in a shape or cell counts for its text, one of a slide or notes page itself for all texts of the page, and
/// one of anything else, such as a master or the default text style, for all records. An edit that is undone still counts. A copy of a shape has no records.
/// </para>
/// <para>It belongs to one presentation and one thread, like the presentation.</para>
/// </remarks>
internal sealed class PptSourceRecords
{
    private readonly Dictionary<ModelNode, PptTextRecords> _texts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SlideBase, byte[]> _styles = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Shape, PptShapeRecords> _shapes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SlideBase, PptShapeRecords> _backgrounds = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Shape, uint> _shapeIds = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SlideBase, uint> _backgroundIds = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SlideBase, uint> _drawings = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SlideLayout> _titleMasters = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Slide, (SlideLayout? Layout, SlideAtom Atom)> _slides = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Slide, (byte Effect, byte Direction)> _transitions = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SlideLayout> _layoutRecords = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SlideBase, byte[]> _pages = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SlideBase, PptTimingRecords> _timings = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, uint> _objects = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Hyperlink, PptLinkRecords> _links = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(string Name, BlobId Data), uint> _sounds = [];
    private const int LinkKindOffset = 12;

    private readonly Dictionary<uint, byte[]> _linkEntries = [];
    private readonly Dictionary<uint, byte[]> _linkExtensions = [];
    private readonly Dictionary<LinkedOle, byte[]> _linkStorages = new(ReferenceEqualityComparer.Instance);
    private readonly List<(ReadOnlyMemory<byte> Own, byte[] Source)> _settings = [];
    private readonly SortedDictionary<uint, byte[]> _unusedLinks = [];
    private readonly Dictionary<uint, (uint Sound, int Milliseconds)> _lengths = [];
    private readonly HashSet<ModelNode> _changedTables = [];
    private readonly Dictionary<SlideBase, bool> _otherData = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<int, byte[]> _documentSettings = [];
    private readonly Dictionary<SlideBase, byte[]> _pageSettings = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SlideBase, byte[]> _showInfos = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SlideBase> _shownPages = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Shape> _shownItems = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SlideBase> _touched = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<ModelNode> _changed = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets a value indicating whether the masters and the defaults are those of the file, so that its fonts, styles and texts count.</summary>
    internal bool IsCurrent { get; private set; } = true;

    /// <summary>Gets or sets a value indicating whether the masters of the file have no records of PowerPoint 2007 and later.</summary>
    internal bool IsOldFile { get; set; }

    /// <summary>Gets or sets a value indicating whether the document has the flags of PowerPoint 2007 and later.</summary>
    internal bool HasDocumentFlags { get; set; }

    /// <summary>Gets the fonts of the file.</summary>
    internal FontTable? Fonts { get; init; }

    /// <summary>Gets the records of the environment that say what text is like by default, one behind the other, or <see langword="null"/>.</summary>
    internal byte[]? Defaults { get; private set; }

    /// <summary>Gets a value indicating whether the environment has line breaking rules.</summary>
    internal bool HasKinsoku { get; private set; }

    /// <summary>Gets the highest identifier of an external object that the file gave.</summary>
    internal uint LastObjectId { get; private set; }

    /// <summary>Gets the highest identifier of a sound that the file gave.</summary>
    internal uint LastSoundId { get; private set; }

    /// <summary>Gets a value indicating whether nothing at all has changed, so that the list of pictures counts.</summary>
    internal bool IsUntouched { get; private set; } = true;

    /// <summary>Gets the number of entries in the list of pictures.</summary>
    internal int PictureCount { get; private set; }

    /// <summary>Gets the pictures that the pages use, with their indexes from 1 and the identifiers that their entries have.</summary>
    internal IReadOnlyList<(uint Index, Guid Id, ImageReference Picture)> Pictures { get; private set; } = [];

    /// <summary>Gets the pictures of bullets, in the order of the file, with the identifiers that they have; none when the pages do not use all of them.</summary>
    internal IReadOnlyList<(Guid Id, ImageReference Picture)> Bullets { get; private set; } = [];

    /// <summary>Gets the patterns that the pages use, with their indexes from 1.</summary>
    internal IReadOnlyList<(uint Index, ulong Mask)> Patterns { get; private set; } = [];

    /// <summary>Notes the records of the environment that say what text is like by default.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="environment">The environment.</param>
    internal void AddDefaults(RecordReader reader, in RecordEntry environment)
    {
        ArgumentNullException.ThrowIfNull(reader);
        Defaults = Copy(reader, environment, static type => type is RecordType.TextCharFormatExceptionAtom or RecordType.TextParagraphFormatExceptionAtom
            or RecordType.DefaultRulerAtom or RecordType.TextSpecialInfoDefaultAtom or RecordType.TextMasterStyleAtom);
        HasKinsoku = Copy(reader, environment, static type => type == RecordType.Kinsoku).Length > 0;
    }

    /// <summary>Notes the text styles of a master or of the content master of a layout.</summary>
    /// <param name="page">The page.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="container">The container of the page.</param>
    internal void AddStyles(SlideBase page, RecordReader reader, in RecordEntry container)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(reader);
        if (Copy(reader, container, static type => type == RecordType.TextMasterStyleAtom) is { Length: > 0 } styles)
        {
            _styles[page] = styles;
        }

        if (Copy(reader, container, static type => type is RecordType.SlideAtom or RecordType.NotesAtom or RecordType.ColorSchemeAtom or RecordType.CString or RecordType.SlideShowSlideInfoAtom) is { Length: > 0 } others)
        {
            _pages[page] = others;
        }
    }

    /// <summary>Notes what the lists of the file have: the last identifiers, the links and the lengths of the sounds.</summary>
    /// <param name="reader">The reader of the document.</param>
    /// <param name="objects">The external objects.</param>
    /// <param name="sounds">The sounds.</param>
    internal void SetLists(RecordReader reader, ExternalObjectIndex objects, SoundCollection sounds)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(sounds);
        LastObjectId = objects.ExObjIdSeed;
        foreach (ExternalObjectEntry entry in objects.Entries)
        {
            LastObjectId = Math.Max(LastObjectId, entry.ExObjId);
            if (entry.Record.IsClamped)
            {
                continue;
            }

            if (entry.Kind == ExternalObjectKind.Hyperlink)
            {
                _unusedLinks[entry.ExObjId] = _linkEntries[entry.ExObjId] = reader.Tail(entry.Record.Offset).Slice(0, RecordHeader.Size + (int)entry.Record.BodyLength).ToArray();
            }
            else if (entry.Record.Header.Type == (ushort)RecordType.ExternalWavAudioEmbedded
                && DocumentReports.TryFindAtom(reader, entry.Record, (ushort)RecordType.ExternalWavAudioEmbeddedAtom, 2 * sizeof(uint), out _, out ReadOnlySequence<byte> body))
            {
                _lengths[entry.ExObjId] = (DocumentReports.ReadUInt32(body, 0), (int)DocumentReports.ReadUInt32(body, sizeof(uint)));
            }
        }

        LastSoundId = sounds.SoundIdSeed;
        foreach (SoundEntry entry in sounds.Entries)
        {
            LastSoundId = Math.Max(LastSoundId, entry.SoundId);
        }
    }

    /// <summary>Gets the entries of links that nothing in the file names, which PowerPoint leaves behind, by their identifiers.</summary>
    internal IReadOnlyDictionary<uint, byte[]> UnusedLinks => _unusedLinks;

    /// <summary>Finds an entry of a link in the list of external objects.</summary>
    /// <param name="id">The identifier.</param>
    /// <returns>The record with its header, or <see langword="null"/>.</returns>
    internal byte[]? FindLinkEntry(uint id)
    {
        return _linkEntries.GetValueOrDefault(id);
    }

    /// <summary>Notes what the tag of the document says about a link: its screen tip and its flags.</summary>
    /// <param name="id">The identifier of the entry of the link.</param>
    /// <param name="record">The record with its header.</param>
    internal void AddLinkExtension(uint id, byte[] record)
    {
        _linkExtensions[id] = record;
    }

    /// <summary>Finds what the tag of the document says about a link.</summary>
    /// <param name="id">The identifier of the entry of the link.</param>
    /// <returns>The record with its header, or <see langword="null"/>.</returns>
    internal byte[]? FindLinkExtension(uint id)
    {
        return _linkExtensions.GetValueOrDefault(id);
    }

    /// <summary>Gets what the tag of the document says about the links that nothing in the file names, by their identifiers.</summary>
    /// <returns>The records with their headers.</returns>
    internal IEnumerable<(uint Id, byte[] Record)> GetUnusedLinkExtensions()
    {
        return _unusedLinks.Keys.Where(_linkExtensions.ContainsKey).Select(id => (id, _linkExtensions[id]));
    }

    /// <summary>Notes the storage of a linked object.</summary>
    /// <param name="link">The link that was read from it.</param>
    /// <param name="storage">The compound file.</param>
    internal void AddLinkStorage(LinkedOle link, byte[] storage)
    {
        _linkStorages[link] = storage;
    }

    /// <summary>Finds the storage of a linked object.</summary>
    /// <param name="link">The link, the same object as the one that was read.</param>
    /// <returns>The compound file, or <see langword="null"/>.</returns>
    internal byte[]? FindLinkStorage(LinkedOle link)
    {
        return _linkStorages.GetValueOrDefault(link);
    }

    /// <summary>Notes a record with settings of the document.</summary>
    /// <param name="own">What the settings that were read write.</param>
    /// <param name="source">The record of the file with its header.</param>
    internal void AddSetting(ReadOnlyMemory<byte> own, byte[] source)
    {
        _settings.Add((own, source));
    }

    /// <summary>Finds the record of the file for settings that are as they were.</summary>
    /// <param name="own">What the settings write now.</param>
    /// <returns>The record with its header, or <see langword="null"/>.</returns>
    internal ReadOnlyMemory<byte>? FindSetting(ReadOnlySpan<byte> own)
    {
        foreach ((ReadOnlyMemory<byte> written, byte[] source) in _settings)
        {
            if (own.SequenceEqual(written.Span))
            {
                return source;
            }
        }

        return null;
    }

    /// <summary>Finds the length that an embedded sound had in the file.</summary>
    /// <param name="owner">The frame of the sound.</param>
    /// <param name="sound">The identifier of the sound now.</param>
    /// <returns>The length in milliseconds, or <see langword="null"/> when the frame has another sound.</returns>
    internal int? FindLength(object owner, uint sound)
    {
        return _lengths.TryGetValue(FindObject(owner), out (uint Sound, int Milliseconds) known) && known.Sound == sound ? known.Milliseconds : null;
    }

    /// <summary>Notes the identifier of an object.</summary>
    /// <param name="owner">The frame or the control.</param>
    /// <param name="id">The identifier.</param>
    internal void AddObject(object owner, uint id)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _objects[owner] = id;
    }

    /// <summary>Notes the entry of the list of external objects that a link has.</summary>
    /// <param name="link">The link.</param>
    /// <param name="records">What the entry says.</param>
    internal void AddLink(Hyperlink link, PptLinkRecords records)
    {
        ArgumentNullException.ThrowIfNull(link);
        _links[link] = records;
        _ = _unusedLinks.Remove(records.Id);
    }

    /// <summary>Notes the identifier of a sound.</summary>
    /// <param name="name">The name.</param>
    /// <param name="data">The content.</param>
    /// <param name="id">The identifier.</param>
    internal void AddSound(string name, BlobId data, uint id)
    {
        ArgumentNullException.ThrowIfNull(name);
        _ = _sounds.TryAdd((name, data), id);
    }

    /// <summary>Notes the animation of a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="records">The records.</param>
    internal void AddTiming(SlideBase page, PptTimingRecords records)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(records);
        _timings[page] = records;
    }

    /// <summary>Notes the first identifier of the drawing of a page, that of the group around its shapes.</summary>
    /// <param name="page">The page.</param>
    /// <param name="shapeId">The identifier.</param>
    internal void AddDrawing(SlideBase page, uint shapeId)
    {
        ArgumentNullException.ThrowIfNull(page);
        _ = _drawings.TryAdd(page, shapeId);
    }

    /// <summary>Notes the identifier of a shape in the file, which is not always the one that the shape has in the model, and what the binary shape says.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="source">The binary shape.</param>
    /// <param name="hasOwnId">Whether a record says which identifier the shape has in DrawingML.</param>
    /// <param name="group">The container of the group that the source is the first shape of, when it stands for one shape, or <see langword="null"/>.</param>
    /// <param name="pictures">Gives the pictures of the file.</param>
    /// <param name="placeholder">The placeholder atom, or <see langword="null"/>.</param>
    internal void AddShape(Shape shape, RecordReader reader, OfficeArtShape source, bool hasOwnId, RecordEntry? group, BlipStoreReader pictures, PptPlaceholderAtom? placeholder)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(source);
        if (source.ShapeId != 0)
        {
            _shapeIds[shape] = source.ShapeId;
        }

        byte[]? anchor = null;
        if ((source.ClientAnchor ?? source.ChildAnchor) is { IsClamped: false } record)
        {
            anchor = reader.Tail(record.Offset).Slice(0, RecordHeader.Size + (int)record.BodyLength).ToArray();
        }

        // The shape keeps its DrawingML itself, and the number of the text is an address in the memory of the program that wrote the file.
        byte[] properties = source.Properties.Encode(static id => id is not (PropertyIds.MetroBlob or PropertyIds.TextId or PropertyIds.NextTextShape));
        var blips = new List<(int, uint, ImageReference)>();
        if (!ReadPictures(properties, pictures, blips))
        {
            return;
        }

        _shapes[shape] = new PptShapeRecords(source.ShapeType, source.Flags, properties, anchor, hasOwnId)
        {
            Pictures = blips,
            HasTextBox = source.ClientTextbox is not null,
            HasClientData = source.ClientData is not null,
            Placeholder = placeholder,
            HasObject = source.Properties.Has(PropertyIds.PictureId),
            HasSoftnessInPrimary = source.Properties.HasSoftnessInPrimary,
            Group = group is { IsClamped: false } container ? ReadGroup(reader, container, pictures) : null,
        };
    }

    /// <summary>Notes the pictures of the store that the pages use, by their indexes.</summary>
    /// <param name="pictures">The store.</param>
    /// <param name="bullets">The pictures of bullets, in the order of the file.</param>
    internal void SetPictures(BlipStoreReader pictures, IReadOnlyList<(Guid Id, ImageReference Picture)> bullets)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        PictureCount = pictures.Count;
        Bullets = bullets;
        Pictures = [.. pictures.Images.Where(static item => item.Value is not null).Select(item => (item.Key, pictures.GetId(item.Key), item.Value.GetValueOrDefault()))];
        Patterns = [.. pictures.Patterns.Where(static item => item.Value is not null).Select(static item => (item.Key, item.Value!.Value))];
    }

    /// <summary>Notes what the background shape of a page says, with its DrawingML.</summary>
    /// <param name="page">The page.</param>
    /// <param name="source">The binary shape.</param>
    /// <param name="pictures">Gives the pictures of the file.</param>
    internal void AddBackground(SlideBase page, OfficeArtShape source, BlipStoreReader pictures)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(source);
        if (source.ShapeId != 0)
        {
            _ = _backgroundIds.TryAdd(page, source.ShapeId);
        }

        byte[] properties = source.Properties.Encode(static id => id != PropertyIds.TextId);
        var blips = new List<(int, uint, ImageReference)>();
        if (ReadPictures(properties, pictures, blips))
        {
            _ = _backgrounds.TryAdd(page, new PptShapeRecords(source.ShapeType, source.Flags, properties, null, false) { Pictures = blips });
        }
    }

    /// <summary>Notes the records of a text, unless they name something by a number that a save gives anew.</summary>
    /// <param name="owner">The shape or the cell.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="textBox">The client text box, which has the text itself and not a reference to the outline.</param>
    /// <param name="clientData">The client data, or <see langword="null"/>.</param>
    /// <param name="extensions">What the tags say about the text, or <see langword="null"/>.</param>
    internal void AddText(ModelNode owner, RecordReader reader, in RecordEntry textBox, RecordEntry? clientData, TextExtensions? extensions)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(reader);
        bool hasPictures = false;
        foreach (StyleTextProp9 style in extensions?.Style9 ?? [])
        {
            hasPictures |= style.Paragraph.BlipRef is not (null or ushort.MaxValue);
        }

        // A link names an entry of the list of the external objects, so the writer makes its records.
        var buffer = new ArrayBufferWriter<byte>();
        int? linksAt = null;
        var links = new List<(uint, uint, bool)>();
        foreach (RecordEntry child in reader.Children(textBox))
        {
            if (child.IsClamped || child.Header.Type == (ushort)RecordType.OutlineTextRefAtom)
            {
                return;
            }

            if ((RecordType)child.Header.Type is RecordType.InteractiveInfo or RecordType.TextInteractiveInfoAtom)
            {
                linksAt ??= buffer.WrittenCount;
                if (child.Header.Type == (ushort)RecordType.TextInteractiveInfoAtom && child.BodyLength >= 2 * sizeof(uint))
                {
                    ReadOnlySequence<byte> range = reader.Tail(child.BodyOffset);
                    links.Add((DocumentReports.ReadUInt32(range, 0), DocumentReports.ReadUInt32(range, sizeof(uint)), child.Header.Instance != 0));
                }

                continue;
            }

            Append(buffer, reader, child);
        }

        int length = buffer.WrittenCount;
        if (length == 0)
        {
            return;
        }

        _texts[owner] = new PptTextRecords(buffer.WrittenSpan.ToArray(), linksAt ?? length, clientData is { } data ? ReadTags(reader, data) : []) { HasPictures = hasPictures, Links = links };
    }

    /// <summary>Notes that the file has a layout only as a record of its master, and not as a master of its own.</summary>
    /// <param name="layout">The layout.</param>
    internal void AddLayoutRecord(SlideLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        _ = _layoutRecords.Add(layout);
    }

    /// <summary>Gets whether a record of its master still says all about a layout: such a layout has the date, footer and slide number of the master and no other shapes than its placeholders.</summary>
    /// <param name="layout">The layout.</param>
    /// <returns><see langword="true"/> for a layout that needs no master of its own in the file.</returns>
    internal bool IsLayoutRecord(SlideLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return IsCurrent && _layoutRecords.Contains(layout);
    }

    /// <summary>Notes a layout that is a title master of the file.</summary>
    /// <param name="layout">The layout.</param>
    internal void AddTitleMaster(SlideLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        _ = _titleMasters.Add(layout);
    }

    /// <summary>Tells whether a layout is a title master of the file.</summary>
    /// <param name="layout">The layout.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal bool IsTitleMaster(SlideLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return _titleMasters.Contains(layout);
    }

    /// <summary>Notes what the list of the document says about a page: whether it has data that is no text of the outline. The programs do not agree on what that is.</summary>
    /// <param name="page">The page.</param>
    /// <param name="hasOtherData">The flag <c>fNonOutlineData</c>.</param>
    internal void AddOtherData(SlideBase page, bool hasOtherData)
    {
        ArgumentNullException.ThrowIfNull(page);
        _otherData[page] = hasOtherData;
    }

    /// <summary>Finds what the list of the document said about a page on which nothing has changed.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The flag, or <see langword="null"/>.</returns>
    internal bool? FindOtherData(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return IsCurrent && !_touched.Contains(page) && _otherData.TryGetValue(page, out bool hasOtherData) ? hasOtherData : null;
    }

    /// <summary>Notes the settings of the headers and footers of the document.</summary>
    /// <param name="reader">The reader of the document.</param>
    /// <param name="document">The document container.</param>
    internal void AddDocumentSettings(RecordReader reader, in RecordEntry document)
    {
        ArgumentNullException.ThrowIfNull(reader);
        foreach (RecordEntry child in reader.Children(document))
        {
            if (child is { IsClamped: false, Header.Type: (ushort)RecordType.HeadersFooters })
            {
                _ = _documentSettings.TryAdd(child.Header.Instance, RecordOf(reader, child));
            }
        }
    }

    /// <summary>Notes the settings of the headers and footers of a slide or a notes page, and of a slide the settings of its show.</summary>
    /// <param name="page">The page.</param>
    /// <param name="reader">The reader of the container.</param>
    /// <param name="container">The container.</param>
    internal void AddSettings(SlideBase page, RecordReader reader, in RecordEntry container)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(reader);
        _ = _shownPages.Add(page);
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.IsClamped)
            {
                continue;
            }

            if (child.Header is { Type: (ushort)RecordType.HeadersFooters, Instance: 0 })
            {
                _ = _pageSettings.TryAdd(page, RecordOf(reader, child));
            }
            else if (page is Slide && child is { Header.Type: (ushort)RecordType.SlideShowSlideInfoAtom, BodyLength: 16 })
            {
                _showInfos[page] = RecordOf(reader, child);
            }
        }
    }

    /// <summary>Notes a shape that the load made because the settings of the headers and footers show it, and that the drawing of the page does not have.</summary>
    /// <param name="shape">The shape.</param>
    internal void AddShownItem(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        _ = _shownItems.Add(shape);
    }

    /// <summary>Tells whether the settings of the headers and footers still say which items a page shows: nothing on it has changed.</summary>
    /// <param name="page">A slide or a notes page.</param>
    /// <returns><see langword="false"/> for a page that says it itself.</returns>
    internal bool HasSettings(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return IsCurrent && !_touched.Contains(page) && _shownPages.Contains(page);
    }

    /// <summary>Tells whether a shape is there only because the settings of the headers and footers show it.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> for a shape that the drawing in the file did not have.</returns>
    internal bool IsShownItem(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return _shownItems.Contains(shape);
    }

    /// <summary>Finds the settings of the headers and footers.</summary>
    /// <param name="page">A page that <see cref="HasSettings"/>.</param>
    /// <returns>The container with its header, or nothing for a page that has those of the document.</returns>
    internal ReadOnlySpan<byte> FindSettings(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return IsCurrent ? _pageSettings.GetValueOrDefault(page) : null;
    }

    /// <summary>Finds the settings of the headers and footers that count for all slides or all notes pages.</summary>
    /// <param name="instance"><see cref="HeadersFooters.SlidesInstance"/> or <see cref="HeadersFooters.NotesInstance"/>.</param>
    /// <returns>The container with its header, or nothing.</returns>
    internal ReadOnlySpan<byte> FindDocumentSettings(int instance)
    {
        return IsCurrent ? _documentSettings.GetValueOrDefault(instance) : null;
    }

    /// <summary>Finds the settings of the show of a slide on which nothing has changed.</summary>
    /// <param name="page">The slide.</param>
    /// <returns>The <c>SlideShowSlideInfoAtom</c> with its header, or nothing.</returns>
    internal ReadOnlySpan<byte> FindShowInfo(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return IsCurrent && !_touched.Contains(page) ? _showInfos.GetValueOrDefault(page) : null;
    }

    /// <summary>Notes the layout and the <c>SlideAtom</c> of a slide.</summary>
    /// <param name="slide">The slide, with its layout.</param>
    /// <param name="atom">The atom.</param>
    internal void AddSlide(Slide slide, SlideAtom atom)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(atom);
        _slides[slide] = (slide.Layout, atom);
    }

    /// <summary>Gets the <c>SlideAtom</c> that a slide had.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The atom, or <see langword="null"/> for a slide that is not of the file.</returns>
    internal SlideAtom? FindSlideAtom(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        return _slides.GetValueOrDefault(slide).Atom;
    }

    /// <summary>Notes the effect of the transition of a slide and its direction, which can be one that the effect does not have.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="effect">The <c>effectType</c>.</param>
    /// <param name="direction">The <c>effectDirection</c>.</param>
    internal void AddTransition(Slide slide, byte effect, byte direction)
    {
        ArgumentNullException.ThrowIfNull(slide);
        _transitions[slide] = (effect, direction);
    }

    /// <summary>Finds the direction that the file gave the transition of a page, when that says the same as another one.</summary>
    /// <param name="page">The page.</param>
    /// <param name="effect">The effect that a save writes.</param>
    /// <param name="direction">The direction that it writes.</param>
    /// <returns>The direction of the file, or <paramref name="direction"/>.</returns>
    internal byte FindDirection(SlideBase page, byte effect, byte direction)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page is Slide slide && _transitions.TryGetValue(slide, out (byte Effect, byte Direction) known) && known.Effect == effect
            && TransitionMap.TryCreate(effect, known.Direction, out XElement? before) && TransitionMap.TryCreate(effect, direction, out XElement? now)
            && XNode.DeepEquals(before, now) ? known.Direction : direction;
    }

    /// <summary>
    /// Tells whether the masters can be written as PowerPoint 97 to 2003 did: the file had no records of later versions for them, no master, layout or theme has changed,
    /// and every slide has the layout that its <c>SlideAtom</c> gave it. The load then makes the same theme and the same layouts again.
    /// </summary>
    /// <param name="slides">The slides that are written.</param>
    /// <returns><see langword="true"/> when they can.</returns>
    internal bool HasOldMasters(IEnumerable<Slide> slides)
    {
        ArgumentNullException.ThrowIfNull(slides);
        return IsCurrent && IsOldFile && slides.All(slide => _slides.TryGetValue(slide, out (SlideLayout? Layout, SlideAtom Atom) source) && ReferenceEquals(source.Layout, slide.Layout));
    }

    /// <summary>Starts to listen, when the load has made its last change.</summary>
    /// <param name="presentation">The presentation.</param>
    internal void Watch(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        presentation.VersionStamp.Mutated += OnMutated;
    }

    /// <summary>Finds the records of a text that still says the same.</summary>
    /// <param name="owner">The shape or the cell.</param>
    /// <returns>The records, or <see langword="null"/>.</returns>
    internal PptTextRecords? FindText(ModelNode owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return IsCurrent && _texts.TryGetValue(owner, out PptTextRecords? records) && !HasChanged(owner) && (!records.HasPictures || (IsUntouched && Bullets.Count > 0)) ? records : null;
    }

    /// <summary>Finds the group that stands for one shape or for a table, if neither the shape nor a cell of the table has changed.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The group, or <see langword="null"/>.</returns>
    internal PptGroupRecords? FindGroup(Shape shape)
    {
        return FindShape(shape) is { Group: { } group } && !_changedTables.Contains(shape) ? group : null;
    }

    /// <summary>
    /// Tells whether what the file had for a shape still stands for it, such as the picture that PowerPoint writes for SmartArt and for a text with an equation. It is then written again, and not
    /// another form that this library would give the shape.
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> for a shape on which nothing has changed, and nothing in it.</returns>
    internal bool StandsFor(Shape shape)
    {
        return FindShape(shape) is { HasObject: false } records
            && (FindGroup(shape) is not null
                || ((records.Flags & OfficeArtShapeFlags.Group) == 0 && (records.Flags & OfficeArtShapeFlags.Child) != 0 == shape.Parent is ShapeGroup));
    }

    /// <summary>Finds what the binary form of a shape says that is still the same.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The records, or <see langword="null"/>.</returns>
    internal PptShapeRecords? FindShape(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return IsCurrent && _shapes.TryGetValue(shape, out PptShapeRecords? records) && !HasChanged(shape) ? records : null;
    }

    /// <summary>Finds what the background shape of a page says that still has the same background.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The records, or <see langword="null"/>.</returns>
    internal PptShapeRecords? FindBackground(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return IsCurrent && _backgrounds.TryGetValue(page, out PptShapeRecords? records) && !HasChanged(page) ? records : null;
    }

    /// <summary>Finds the text styles of a page.</summary>
    /// <param name="page">The master or layout.</param>
    /// <returns>The <c>TextMasterStyleAtom</c> records one behind the other, or <see langword="null"/>.</returns>
    internal byte[]? FindStyles(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return IsCurrent ? _styles.GetValueOrDefault(page) : null;
    }

    /// <summary>Finds a record that a master, or the content master of a layout, had itself.</summary>
    /// <param name="page">The page.</param>
    /// <param name="type"><c>SlideAtom</c>, <c>NotesAtom</c>, <c>ColorSchemeAtom</c>, <c>CString</c> or <c>SlideShowSlideInfoAtom</c>.</param>
    /// <param name="instance">The instance.</param>
    /// <param name="number">Which of several records with the type and the instance, from 0.</param>
    /// <returns>The record with its header, or nothing.</returns>
    internal ReadOnlySpan<byte> FindRecord(SlideBase page, RecordType type, int instance, int number = 0)
    {
        ArgumentNullException.ThrowIfNull(page);
        ReadOnlySpan<byte> records = IsCurrent ? _pages.GetValueOrDefault(page) : null;
        while (records.Length >= RecordHeader.Size)
        {
            int length = RecordHeader.Size + BinaryPrimitives.ReadInt32LittleEndian(records[sizeof(uint)..]);
            if (BinaryPrimitives.ReadUInt16LittleEndian(records[sizeof(ushort)..]) == (ushort)type && BinaryPrimitives.ReadUInt16LittleEndian(records) >> 4 == instance && number-- == 0)
            {
                return records[..length];
            }

            records = records[length..];
        }

        return default;
    }

    /// <summary>Finds the animation of a page on which nothing has changed, not even a text, because an animation can name a part of it.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The records, or <see langword="null"/>.</returns>
    internal PptTimingRecords? FindTiming(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return IsCurrent && !_touched.Contains(page) ? _timings.GetValueOrDefault(page) : null;
    }

    /// <summary>Finds the identifier that a frame, a control or a link had in the list of external objects.</summary>
    /// <param name="owner">The object.</param>
    /// <returns>The identifier, or 0.</returns>
    internal uint FindObject(object owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return owner is Hyperlink link ? _links.GetValueOrDefault(link)?.Id ?? 0 : _objects.GetValueOrDefault(owner);
    }

    /// <summary>Finds the entry of the list of external objects that a link had.</summary>
    /// <param name="link">The link, the same object as the one that was read.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    internal PptLinkRecords? FindLink(Hyperlink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return _links.GetValueOrDefault(link);
    }

    /// <summary>Finds the identifier that a sound had in the file.</summary>
    /// <param name="name">The name.</param>
    /// <param name="data">The content.</param>
    /// <returns>The identifier, or 0.</returns>
    internal uint FindSound(string name, ReadOnlySpan<byte> data)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _sounds.Count == 0 ? 0 : _sounds.GetValueOrDefault((name, BlobId.Compute(data)));
    }

    /// <summary>Finds the first identifier of the drawing that a page had in the file.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The identifier, or 0.</returns>
    internal uint FindDrawing(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _drawings.GetValueOrDefault(page);
    }

    /// <summary>Finds the identifier that a shape had in the file.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The identifier, or 0.</returns>
    internal uint FindShapeId(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return _shapeIds.GetValueOrDefault(shape);
    }

    /// <summary>Finds the identifier that the background shape of a page had in the file.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The identifier, or 0.</returns>
    internal uint FindBackgroundId(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _backgroundIds.GetValueOrDefault(page);
    }

    private static byte[] Copy(RecordReader reader, in RecordEntry container, Func<RecordType, bool> selects)
    {
        var buffer = new ArrayBufferWriter<byte>();
        foreach (RecordEntry child in reader.Children(container))
        {
            if (!child.IsClamped && selects((RecordType)child.Header.Type))
            {
                Append(buffer, reader, child);
            }
        }

        return buffer.WrittenSpan.ToArray();
    }

    // A link, an object, a sound or a text of the outline in the group would name something by a number that a save can give anew.
    private static PptGroupRecords? ReadGroup(RecordReader reader, in RecordEntry group, BlipStoreReader pictures)
    {
        long start = group.Offset;
        byte[] bytes = reader.Tail(start).Slice(0, RecordHeader.Size + (int)group.BodyLength).ToArray();
        var shapes = new List<int>();
        var blips = new List<(int, uint, ImageReference)>();
        var links = new List<uint>();
        bool isFirst = true;
        return Read(group) ? new PptGroupRecords(bytes, shapes, blips) { Links = links } : null;

        bool Read(in RecordEntry container)
        {
            foreach (RecordEntry record in reader.Children(container))
            {
                int at = (int)(record.Offset - start);
                var type = (RecordType)record.Header.Type;
                if (record.IsClamped || type is RecordType.ExternalObjectRefAtom or RecordType.OutlineTextRefAtom or RecordType.AnimationInfo)
                {
                    return false;
                }

                if (type == RecordType.InteractiveInfoAtom)
                {
                    // The identifiers of a sound and of a link; that of a sound can change, and so can a slide.
                    if (record.BodyLength < LinkKindOffset + 1 || BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + RecordHeader.Size)) != 0
                        || (PptLinkKind)bytes[at + RecordHeader.Size + LinkKindOffset] is not (PptLinkKind.Url or PptLinkKind.File))
                    {
                        return false;
                    }

                    links.Add(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + RecordHeader.Size + sizeof(uint))));
                }
                else if (type == RecordType.OfficeArtFSP && record.BodyLength >= sizeof(uint))
                {
                    shapes.Add(at + RecordHeader.Size);
                }
                else if (type is RecordType.OfficeArtFOPT or RecordType.OfficeArtTertiaryFOPT && !ReadPictures(bytes.AsSpan(at), pictures, blips, at))
                {
                    return false;
                }

                // The client data of the group itself is written anew.
                bool isOwn = isFirst && type == RecordType.OfficeArtClientData;
                isFirst &= !isOwn;
                if (record.Header.IsContainer && !isOwn && !Read(record))
                {
                    return false;
                }
            }

            return true;
        }
    }

    // Notes the pictures that a property table names by their indexes, and tells whether the file has all of them.
    private static bool ReadPictures(ReadOnlySpan<byte> table, BlipStoreReader pictures, List<(int, uint, ImageReference)> blips, int start = 0)
    {
        const ushort IsPicture = 0x4000;
        const ushort IsComplex = 0x8000;
        int count = table.Length < RecordHeader.Size ? 0 : BinaryPrimitives.ReadUInt16LittleEndian(table) >> 4;
        for (int i = 0, at = RecordHeader.Size; i < count && at + OfficeArtProperties.EntrySize <= table.Length; i++, at += OfficeArtProperties.EntrySize)
        {
            ushort id = BinaryPrimitives.ReadUInt16LittleEndian(table[at..]);
            uint index = BinaryPrimitives.ReadUInt32LittleEndian(table[(at + sizeof(ushort))..]);
            if ((id & (IsPicture | IsComplex)) == IsPicture && index != 0)
            {
                if (index > pictures.Count || pictures.GetImage(index) is not { } picture)
                {
                    return false;
                }

                blips.Add((start + at + sizeof(ushort), index, picture));
            }
        }

        return true;
    }

    // The tags of a text have only records of its own in the files of PowerPoint.
    private static byte[] ReadTags(RecordReader reader, in RecordEntry clientData)
    {
        var buffer = new ArrayBufferWriter<byte>();
        foreach (RecordEntry tags in reader.Children(clientData))
        {
            if (tags.Header.Type != (ushort)RecordType.ProgTags)
            {
                continue;
            }

            foreach (RecordEntry tag in reader.Children(tags))
            {
                if (tag.Header.Type == (ushort)RecordType.ProgBinaryTag && !tag.IsClamped && TextExtensionMapper.IsExtension(reader, tag))
                {
                    Append(buffer, reader, tag);
                }
            }
        }

        return buffer.WrittenSpan.ToArray();
    }

    private static byte[] RecordOf(RecordReader reader, in RecordEntry record)
    {
        return reader.Tail(record.Offset).Slice(0, RecordHeader.Size + (int)record.BodyLength).ToArray();
    }

    private static void Append(ArrayBufferWriter<byte> buffer, RecordReader reader, in RecordEntry record)
    {
        int length = RecordHeader.Size + (int)record.BodyLength;
        reader.Tail(record.Offset).Slice(0, length).CopyTo(buffer.GetSpan(length));
        buffer.Advance(length);
    }

    private bool HasChanged(ModelNode owner)
    {
        for (ModelNode? node = owner; node is not null && _changed.Count > 0; node = node.Parent)
        {
            if (_changed.Contains(node))
            {
                return true;
            }
        }

        return false;
    }

    // An observer must not throw.
    private void OnMutated(ChangeKind kind, object scope, ModelNode? node, ModelNode? previous, IReadOnlyList<ModelNode>? removed)
    {
        IsUntouched = false;
        if (!IsCurrent)
        {
            return;
        }

        switch (kind)
        {
            case ChangeKind.Remove when node is not null:
                _ = _changed.Add(node);
                break;
            case ChangeKind.Replace when previous is not null:
                _ = _changed.Add(previous);
                break;
            case ChangeKind.Clear when removed is not null:
                _changed.UnionWith(removed);
                break;
        }

        for (var inside = scope as ModelNode; inside is not null; inside = inside.Parent)
        {
            if (inside is SlideBase touched)
            {
                _ = _touched.Add(touched);
                break;
            }
        }

        ModelNode? page = FindScope(scope as ModelNode);
        if (page is Slide or NotesPage)
        {
            // A shape that comes, goes or moves says nothing about the texts of the others.
            if (kind == ChangeKind.Property || node is not Shape)
            {
                _ = _changed.Add(page);
            }
        }
        else if (page is Shape or TableCell)
        {
            if (IsOnMaster(page))
            {
                Forget();
            }
            else
            {
                _ = _changed.Add(page);
                if (page is TableCell { Parent: { } row })
                {
                    AddTable(row);
                }

                // A shape of the drawing of a diagram, or of its picture, belongs to the diagram.
                for (ModelNode? owner = page.Parent; owner is not null and not SlideBase; owner = owner.Parent)
                {
                    if (owner is Shape and not ShapeGroup)
                    {
                        _ = _changed.Add(owner);
                    }
                }
            }
        }
        else if (page is not null || kind == ChangeKind.Property || node is not Slide)
        {
            Forget();
        }
    }

    private void AddTable(ModelNode node)
    {
        for (ModelNode? table = node; table is not null; table = table.Parent)
        {
            if (table is Table)
            {
                _ = _changedTables.Add(table);
                return;
            }
        }
    }

    private void Forget()
    {
        IsCurrent = false;
        _texts.Clear();
        _styles.Clear();
        _shapes.Clear();
        _backgrounds.Clear();
        _layoutRecords.Clear();
        _unusedLinks.Clear();
        _linkEntries.Clear();
        _pages.Clear();
        _timings.Clear();
        _touched.Clear();
        _otherData.Clear();
        _documentSettings.Clear();
        _pageSettings.Clear();
        _showInfos.Clear();
        _shownPages.Clear();
        _shownItems.Clear();
        _changed.Clear();
        _changedTables.Clear();
        Defaults = null;
    }

    // The innermost of the shapes, cells and pages around a node.
    private static ModelNode? FindScope(ModelNode? node)
    {
        for (; node is not null; node = node.Parent)
        {
            if (node is Shape or TableCell or SlideBase)
            {
                return node;
            }
        }

        return null;
    }

    private static bool IsOnMaster(ModelNode node)
    {
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (current is SlideBase page)
            {
                return page is not (Slide or NotesPage);
            }
        }

        return false;
    }
}
