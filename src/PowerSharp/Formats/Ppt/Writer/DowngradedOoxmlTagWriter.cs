// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Adds the private tag <c>___PowerSharp_OOXML</c> to the slides, notes pages, masters and layouts that lose something in the binary format, from which this library can restore what was lost (FR-PPT-370,
/// <see cref="PptSaveOptions.PreserveDowngradedOoxml"/>). PowerPoint ignores the tag.
/// </summary>
/// <remarks>
/// <para>
/// <b>Data.</b> The data of the tag is the SHA-256 of the slide (32 bytes, <see cref="ComputeHash"/>) and behind it a ZIP, which is a package in the sense of ISO/IEC 29500-2 with one
/// part for each element. When a program changes the slide, the hash does not match any more, and the binary content counts.
/// </para>
/// <para>
/// <b>Elements.</b> A relationship of the package of the type <see cref="ShapeRelationship"/> leads to each shape with a loss, in the order of the shape tree. The part has the element
/// that the shape has in the shape tree of a PPTX slide, with its <c>mc:AlternateContent</c> if there is one, and its <c>p:cNvPr</c> has the ID of the shape. A shape in a group that is
/// there itself is not repeated. The ID of the relationship says where the shape was (<see cref="DowngradedShapePlace"/>). A relationship of the type <see cref="SlideRelationship"/> leads to a <c>p:sld</c> with the transition and the timing of a slide that loses one of
/// them or a comment; its relationships lead to the comments and their authors too. A relationship of the type <see cref="ControlRelationship"/> leads to a control that is a picture in the
/// binary format, or nothing: the part has the element that it has in <c>p:controls</c>, and the ID of the relationship names the shape of the picture and the place among the controls.
/// </para>
/// <para>
/// <b>Notes.</b> A notes page with a loss has a tag of its own in its <c>NotesContainer</c>, with the hash of that container. Its package has shapes only, because a notes page has no controls,
/// transition, timing or comments.
/// </para>
/// <para>
/// <b>Masters.</b> A master or layout with a loss has a tag in its <c>MainMasterContainer</c> or <c>SlideContainer</c>. Its package has shapes only, and no placeholders.
/// </para>
/// <para>
/// <b>Flags.</b> A relationship of the type <see cref="PageRelationship"/> leads to a page element, <c>p:sld</c> or <c>p:notes</c>, that says only what the records have no place for
/// (<see cref="PageFlags"/>): <c>showMasterPhAnim</c>, and <c>shadeToTitle</c> on <c>p:cSld/p:bg/p:bgPr</c>.
/// </para>
/// <para>
/// <b>Related parts.</b> The parts that an element leads to, such as pictures and charts, are in the package with the names and relationships that they have in a PPTX file. Other pages are
/// not: a relationship to a slide has the target <c>/ppt/slides/slide</c><i>n</i><c>.xml</c>, where <i>n</i> is the position of the slide in the presentation, from 1.
/// </para>
/// </remarks>
internal sealed class DowngradedOoxmlTagWriter : IDisposable
{
    /// <summary>The name of the tag.</summary>
    internal const string TagName = "___PowerSharp_OOXML";

    /// <summary>The type of the relationships of the package to its shapes.</summary>
    internal const string ShapeRelationship = "https://heapsignal.github.io/PowerSharp/ns/2026/relationships/downgradedShape";

    /// <summary>The type of the relationships of the package to its controls.</summary>
    internal const string ControlRelationship = "https://heapsignal.github.io/PowerSharp/ns/2026/relationships/downgradedControl";

    /// <summary>The type of the relationship of the package to the properties of the slide.</summary>
    internal const string SlideRelationship = "https://heapsignal.github.io/PowerSharp/ns/2026/relationships/downgradedSlide";

    /// <summary>The type of the relationship of the package to the flags of the page.</summary>
    internal const string PageRelationship = "https://heapsignal.github.io/PowerSharp/ns/2026/relationships/downgradedPage";

    /// <summary>The attribute of a page that leaves out the animations of the placeholders of its master.</summary>
    internal const string MasterAnimationsAttribute = "showMasterPhAnim";

    /// <summary>The attribute of a background that is shaded to the title.</summary>
    internal const string ShadeToTitleAttribute = "shadeToTitle";

    private const string ElementContentType = "application/xml";
    private const string OfficeDocument = "/officeDocument";
    private const string NotesSlide = "/notesSlide";
    private const int HeaderLength = 8;
    private const int ContainerVersion = 0xF;
    private const ushort SchemeInstance = 1;
    private const ushort NameInstance = 3;
    private static readonly XNamespace s_presentation = PptxNames.PresentationMl;
    private static readonly XNamespace s_relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace s_compatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private static readonly XName s_legacyDrawing = XName.Get("legacyDrawing", TransitionalOnlyContent.DrawingMlCompatibilityNamespace);
    private static readonly XmlReaderSettings s_reader = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false };

    private readonly PptWriteContext _context;
    private OperationScope? _scope;
    private MemoryStream? _file;
    private OpcPackage? _package;
    private OpcPart? _main;
    private ILookup<object, PresentationImage>? _images;
    private Dictionary<Slide, PartName> _slides = [];

    /// <summary>Initializes the writer of one save.</summary>
    /// <param name="context">The save.</param>
    internal DowngradedOoxmlTagWriter(PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        ((IDisposable?)_package)?.Dispose();
        _file?.Dispose();
        _scope?.Dispose();
    }

    /// <summary>Computes the hash of a slide or notes page: the SHA-256 of its records without the private tag.</summary>
    /// <param name="slide">The <c>SlideContainer</c> or <c>NotesContainer</c> with its header.</param>
    /// <returns>
    /// The hash of the records in the container, one behind the other, where the records in a <c>ProgTags</c> container stand for the container; or <see langword="null"/> when the bytes
    /// are no such records.
    /// </returns>
    internal static byte[]? ComputeHash(ReadOnlySpan<byte> slide)
    {
        if (ReadRecords(slide) is not { } records)
        {
            return null;
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (Record record in records.Where(static record => record is { IsPrivate: false, IsTags: false }))
        {
            hash.AppendData(slide.Slice(record.Start, record.Length));
        }

        return hash.GetHashAndReset();
    }

    /// <summary>Adds the tag to a page with downgraded elements.</summary>
    /// <param name="page">The page.</param>
    /// <param name="container">The <c>SlideContainer</c> or <c>NotesContainer</c> that was written for it.</param>
    /// <returns>The container with the tag, or as it is for a page that loses nothing and for the masters of notes and handouts.</returns>
    internal byte[] AddTag(PptPageEntry page, byte[] container)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(container);
        if (page.Page is not (Slide or NotesPage or SlideMaster or SlideLayout))
        {
            return container;
        }

        List<Shape> shapes = [];
        AddDowngraded(page.Page.Shapes.Shapes, shapes);
        if (page.Page is SlideMaster or SlideLayout)
        {
            // The package is for what a master shows. Its placeholders give other pages their format, and everything that is animated stays with its records.
            _ = shapes.RemoveAll(static shape => shape.Placeholder is not null);
            return shapes.Count == 0 ? container : Insert(container, CreatePackage(page.Page, shapes, [], false));
        }

        var slide = page.Page as Slide;
        bool isSlideDowngraded = slide is not null && (_context.Losses.IsDowngraded(slide) || LosesAnimatedShape(slide));
        ActiveXControl[] controls = [.. slide?.ControlsOrNull?.Where(_context.Losses.IsDowngraded) ?? []];
        return shapes.Count == 0 && controls.Length == 0 && !isSlideDowngraded && !PageFlags.HidesMasterAnimations(page.Page) && !PageFlags.IsShadedToTitle(page.Page) ? container : Insert(container, CreatePackage(page.Page, shapes, controls, isSlideDowngraded));
    }

    private void AddDowngraded(ShapeList shapes, List<Shape> downgraded)
    {
        foreach (Shape shape in shapes)
        {
            if (_context.Losses.IsDowngraded(shape) || IsReduced(shape) || UsesDowngradedImage(shape))
            {
                downgraded.Add(shape);
            }
            else if (shape is ShapeGroup group)
            {
                AddDowngraded(group.Shapes, downgraded);
            }
        }
    }

    // What the binary format leaves out without a loss that a person sees, so that no report names it: a date that the file has as text, which PowerPoint replaces by the one of today, the
    // rotation of a table, which PowerPoint does not show, a sound or movie without the action that plays it, which each one has in the file, the fill of a group, which its shapes have in the
    // file, and a line that is no connector, which has the same shape type as one.
    private static bool IsReduced(Shape shape)
    {
        return IsReducedPlaceholder(shape) || shape switch
        {
            ShapeGroup { FormatOrNull.Fill: not (null or GroupFill) } group => ShapeList.ListSubtrees([group]).Any(static item => item is VectorShape { FormatOrNull.Fill: GroupFill }),
            VectorShape { Geometry: PresetGeometry { Preset: PresetShape.Line } } => true,
            MediaShape media => media.ClickAction is null,
            Table table => table.DeclaredTransform is { } transform && (transform.Rotation is { } angle && angle != Angle.Zero || transform.FlipHorizontal == true || transform.FlipVertical == true),
            ITextBodyOwner { TextBody: { } body } => body.Paragraphs.Any(static paragraph => paragraph.Items.OfType<TextField>().Any(static field => field.Type.Kind == FieldKind.DateTime)),
            _ => false,
        };
    }

    // The records of a slide do not say which placeholder of the layout a shape fills. The reader takes the type of the one that it finds, and drops a frame that differs from the one of the
    // layout by no more than the units of the format. Dates, footers and slide numbers have a type of their own in the file.
    private static bool IsReducedPlaceholder(Shape shape)
    {
        if (shape.Placeholder is not { } own || shape.Tree?.Parent is not Slide)
        {
            return false;
        }

        if (PlaceholderChain.FindLayoutPlaceholder(shape) is not { Placeholder: { } filled } source)
        {
            return own.Type is not (PlaceholderRole.DateTime or PlaceholderRole.Footer or PlaceholderRole.SlideNumber);
        }

        return filled.Type != own.Type
            || (shape.DeclaredTransform is { } declared && source.GetEffectiveFrame().Value is var inherited && LayoutSynthesis.IsNear(declared, inherited)
                && (declared.Offset != inherited.Offset || declared.Extent != inherited.Extent));
    }

    // A shape that nothing stands for in the file takes its animation with it.
    private bool LosesAnimatedShape(Slide slide)
    {
        return PageAnimationMapper.TimingOf(slide) is { HasRoot: true } && slide.Shapes.Descendants().Any(shape => !_context.FileShapeIds.ContainsKey(shape));
    }

    // The losses of an image are recorded for the image, which several shapes can show, and not before the first page that shows it is written: so the losses are asked for at every page.
    private bool UsesDowngradedImage(Shape shape)
    {
        _images ??= _context.Presentation.Images
            .SelectMany(static image => image.Usages.Select(usage => (Image: image, usage.Node)))
            .ToLookup(static use => (object)use.Node, static use => use.Image, ReferenceEqualityComparer.Instance);
        return _images[shape].Any(_context.Losses.IsDowngraded);
    }

    // ---- the records --------------------------------------------------------------------------------------------------------------------------------------------------------

    // The records of a slide, those in its tags included.
    private readonly struct Record(ushort type, int instance, int start, int length, bool isInTags, bool isTags, bool isPrivate)
    {
        public ushort Type { get; } = type;

        public int Instance { get; } = instance;

        public int Start { get; } = start;

        public int Length { get; } = length;

        public bool IsInTags { get; } = isInTags;

        public bool IsTags { get; } = isTags;

        public bool IsPrivate { get; } = isPrivate;
    }

    private static List<Record>? ReadRecords(ReadOnlySpan<byte> slide)
    {
        var records = new List<Record>();
        return slide.Length >= HeaderLength && ReadRecords(slide, HeaderLength, slide.Length, isInTags: false, records) ? records : null;
    }

    private static bool ReadRecords(ReadOnlySpan<byte> data, int start, int end, bool isInTags, List<Record> records)
    {
        while (start < end)
        {
            if (end - start < HeaderLength)
            {
                return false;
            }

            ushort head = BinaryPrimitives.ReadUInt16LittleEndian(data[start..]);
            ushort type = BinaryPrimitives.ReadUInt16LittleEndian(data[(start + 2)..]);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(data[(start + 4)..]);
            if (length > (uint)(end - start - HeaderLength))
            {
                return false;
            }

            int total = HeaderLength + (int)length;
            bool isContainer = (head & 0xF) == ContainerVersion;
            bool isTags = !isInTags && isContainer && type == (ushort)RecordType.ProgTags;
            records.Add(new Record(type, head >> 4, start, total, isInTags, isTags, isContainer && type == (ushort)RecordType.ProgBinaryTag && IsPrivate(data.Slice(start + HeaderLength, (int)length))));
            if (isTags && !ReadRecords(data, start + HeaderLength, start + total, isInTags: true, records))
            {
                return false;
            }

            start += total;
        }

        return true;
    }

    // The name is the first record of a tag.
    private static bool IsPrivate(ReadOnlySpan<byte> tag)
    {
        ReadOnlySpan<byte> name = Encoding.Unicode.GetBytes(TagName);
        return tag.Length >= HeaderLength + name.Length
            && BinaryPrimitives.ReadUInt16LittleEndian(tag[2..]) == (ushort)RecordType.CString
            && BinaryPrimitives.ReadUInt32LittleEndian(tag[4..]) == (uint)name.Length
            && tag.Slice(HeaderLength, name.Length).SequenceEqual(name);
    }

    // The tag goes behind the other tags of the slide. Without any, the container of the tags is behind the color scheme and the name, as [MS-PPT] orders a slide and a notes page. A tag that was read with
    // the slide is about its former content.
    private byte[] Insert(byte[] slide, ReadOnlyMemory<byte> package)
    {
        List<Record> records = ReadRecords(slide) ?? throw new InvalidOperationException("The slide was written with a record that reaches over its end.");
        byte[] data = [.. ComputeHash(slide)!, .. package.Span];
        Record[] top = [.. records.Where(static record => !record.IsInTags)];
        bool hasTags = top.Any(static record => record.IsTags);
        int behind = Array.FindLastIndex(top, static record => record is { Type: (ushort)RecordType.ColorSchemeAtom, Instance: SchemeInstance } or { Type: (ushort)RecordType.CString, Instance: NameInstance });
        using var content = new MemoryStream(slide.Length + data.Length + 128);
        var writer = new RecordWriter(content, _context.Scope.Diagnostics, PptStreamSet.PowerPointDocumentName);
        writer.BeginContainer(BinaryPrimitives.ReadUInt16LittleEndian(slide.AsSpan(sizeof(ushort))));
        bool isWritten = false;
        for (int i = 0; i < top.Length; i++)
        {
            if (top[i].IsTags && !isWritten)
            {
                WriteTags(records.Where(static record => record.IsInTags));
            }
            else if (top[i] is { IsPrivate: false, IsTags: false })
            {
                writer.WriteRecord(slide.AsSpan(top[i].Start, top[i].Length));
            }

            if (!hasTags && i == Math.Max(behind, 0))
            {
                WriteTags([]);
            }
        }

        writer.EndContainer();
        return content.ToArray();

        void WriteTags(IEnumerable<Record> others)
        {
            isWritten = true;
            writer.BeginContainer((ushort)RecordType.ProgTags);
            foreach (Record record in others.Where(static record => !record.IsPrivate))
            {
                writer.WriteRecord(slide.AsSpan(record.Start, record.Length));
            }

            ProgTagWriter.WriteBinary(writer, TagName, data);
            writer.EndContainer();
        }
    }

    // ---- the package --------------------------------------------------------------------------------------------------------------------------------------------------------

    private ReadOnlyMemory<byte> CreatePackage(SlideBase model, List<Shape> shapes, ActiveXControl[] controls, bool isSlideDowngraded)
    {
        OpcPackage source = OpenPptx();
        OpcPart page = FindPart(source, model);
        XElement root;
        using (Stream input = page.OpenRead())
        using (var reader = XmlReader.Create(input, s_reader))
        {
            root = XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        }

        using var package = OpcPackage.Create();
        var copied = new HashSet<PartName>();
        int number = 0;
        foreach ((Shape shape, XElement element) in FindElements(root, model, shapes))
        {
            AddElement(ShapeRelationship, element, NamesVmlShape(element) ? page.Relationships.Where(IsVmlDrawing) : [], null, DowngradedShapePlace.Of(shape).ToString());
        }

        // The PPTX file has the controls in the order of the slide.
        XElement[] written = [.. root.Elements(s_presentation + "cSld").Elements(s_presentation + PptxNames.Controls).Elements()];
        foreach (ActiveXControl control in controls)
        {
            ActiveXControlList all = ((Slide)model).Controls;
            int index = all.IndexOf(control);
            if (written.Length == all.Count)
            {
                AddElement(ControlRelationship, Detach(written[index], root), [], null, new DowngradedControlPlace(_context.FileControlIds.GetValueOrDefault(control), index).ToString());
            }
        }

        if (isSlideDowngraded)
        {
            var properties = new XElement(root.Name, root.Attributes(), root.Elements().Where(static element => element.Name != s_presentation + "cSld" && !IsExtension(element)));
            AddElement(SlideRelationship, properties, page.Relationships.Where(IsComments), _main!.Relationships.Where(IsCommentAuthors));
        }

        bool hidesAnimations = PageFlags.HidesMasterAnimations(model);
        bool isShaded = PageFlags.IsShadedToTitle(model);
        if (hidesAnimations || isShaded)
        {
            var flags = new XElement(
                root.Name,
                hidesAnimations ? new XAttribute(MasterAnimationsAttribute, "0") : null,
                isShaded ? new XElement(s_presentation + "cSld", new XElement(s_presentation + "bg", new XElement(s_presentation + "bgPr", new XAttribute(ShadeToTitleAttribute, "1")))) : null);
            AddElement(PageRelationship, flags, [], null);
        }

        using var content = new MemoryStream();
        using (OperationScope nested = _context.Scope.BeginNested())
        {
            package.Save(content, new PackageWriteOptions(), null, nested);
        }

        return content.ToArray();

        void AddElement(string type, XElement element, IEnumerable<Relationship> implicitOnes, IEnumerable<Relationship>? ofMain, string? id = null)
        {
            number++;
            OpcPart part = package.AddPart(PartName.Parse(string.Create(CultureInfo.InvariantCulture, $"/ppt/elements/element{number}.xml")), ElementContentType);
            using (Stream output = part.OpenWrite())
            using (var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false), CloseOutput = false, CheckCharacters = false }))
            {
                element.Save(writer);
            }

            HashSet<string> used = [.. element.DescendantsAndSelf().Attributes().Where(static attribute => attribute.Name.Namespace == s_relationships).Select(static attribute => attribute.Value)];
            foreach (Relationship relationship in page.Relationships.Where(relationship => used.Contains(relationship.Id)).Concat(implicitOnes))
            {
                Relate(part.Relationships, relationship, relationship.Id);
            }

            // The names of the relationships of another part mean nothing here.
            foreach (Relationship relationship in ofMain ?? [])
            {
                Relate(part.Relationships, relationship, part.Relationships.NextId());
            }

            _ = package.Relationships.AddInternal(type, part.Name, id);
        }

        void Relate(RelationshipList relationships, Relationship relationship, string id)
        {
            if (relationships.GetById(id) is not null)
            {
                return;
            }

            if (relationship.ResolvedTarget is not { } target)
            {
                _ = relationships.Add(relationship.Type, relationship.Target, relationship.TargetMode, id);
                return;
            }

            int position = PositionOf(target);
            if (position > 0)
            {
                _ = relationships.AddInternal(relationship.Type, PartName.Parse(string.Create(CultureInfo.InvariantCulture, $"/ppt/slides/slide{position}.xml")), id);
                return;
            }

            if (IsPage(relationship))
            {
                return;
            }

            _ = relationships.Add(relationship.Type, target.Value + (relationship.Target.IndexOf('#', StringComparison.Ordinal) is >= 0 and var at ? relationship.Target[at..] : string.Empty), TargetMode.Internal, id);
            if (!copied.Add(target) || source.GetPart(target) is not { } part)
            {
                return;
            }

            OpcPart copy = package.AddPart(target, part.ContentType);
            using (Stream input = part.OpenRead())
            using (Stream output = copy.OpenWrite())
            {
                input.CopyTo(output);
            }

            foreach (Relationship next in part.Relationships)
            {
                Relate(copy.Relationships, next, next.Id);
            }
        }
    }

    private OpcPart FindPart(OpcPackage source, SlideBase page)
    {
        switch (page)
        {
            case SlideMaster master:
                return ListParts(source, _main!, "sldMasterIdLst")[_context.Presentation.Masters.IndexOf(master)];
            case SlideLayout { Master: { } owner } layout:
                return ListParts(source, FindPart(source, owner), "sldLayoutIdLst")[owner.Layouts.IndexOf(layout)];
            default:
                OpcPart slide = source.GetPart(_slides[page as Slide ?? ((NotesPage)page).Slide!])!;
                return page is Slide
                    ? slide
                    : source.GetPart(slide.Relationships.First(static relationship => relationship.Type.EndsWith(NotesSlide, StringComparison.Ordinal)).ResolvedTarget!.Value)!;
        }
    }

    // The pages that a part lists, in their order.
    private static OpcPart[] ListParts(OpcPackage source, OpcPart owner, string list)
    {
        using Stream input = owner.OpenRead();
        using var reader = XmlReader.Create(input, s_reader);
        return [.. XElement.Load(reader).Elements(s_presentation + list).Elements()
            .Select(element => source.GetPart(owner.Relationships.GetById(element.Attribute(s_relationships + "id")!.Value)!.ResolvedTarget!.Value)!)];
    }

    private int PositionOf(PartName part)
    {
        foreach ((Slide slide, PartName name) in _slides)
        {
            if (name == part)
            {
                return slide.Index + 1;
            }
        }

        return 0;
    }

    // Finds the elements by the IDs of the shapes. A file can have an ID twice; then the shapes and the elements with the ID have the same order.
    private static List<(Shape Shape, XElement Element)> FindElements(XElement root, SlideBase page, List<Shape> shapes)
    {
        var wanted = new HashSet<Shape>(shapes, ReferenceEqualityComparer.Instance);
        ILookup<string, XElement> elements = root.Descendants()
            .Where(static element => element.Name.LocalName == "cNvPr" && element.Parent?.Parent is not null && !element.Ancestors(s_compatibility + "Fallback").Any())
            .ToLookup(static element => element.Attribute("id")?.Value ?? string.Empty, static element => element.Parent!.Parent!, StringComparer.Ordinal);
        var seen = new Dictionary<uint, int>();
        var found = new List<(Shape Shape, XElement Element)>(shapes.Count);
        foreach (Shape shape in page.Shapes.Descendants())
        {
            int before = seen.GetValueOrDefault(shape.Id);
            seen[shape.Id] = before + 1;
            if (wanted.Contains(shape) && elements[shape.Id.ToString(CultureInfo.InvariantCulture)].ElementAtOrDefault(before) is { } element)
            {
                found.Add((shape, Detach(element.Parent is { } choice && choice.Name == s_compatibility + "Choice" ? choice.Parent! : element, root)));
            }
        }

        return found;
    }

    // Prefixes can be in values, so the element gets all declarations that it had, and the list of those that a reader may ignore.
    private static XElement Detach(XElement element, XElement root)
    {
        var copy = new XElement(element);
        var names = new HashSet<XName>(copy.Attributes().Select(static attribute => attribute.Name));
        copy.Add(element.Ancestors().SelectMany(static ancestor => ancestor.Attributes()).Where(attribute => attribute.IsNamespaceDeclaration && names.Add(attribute.Name)));
        if (root.Attribute(s_compatibility + "Ignorable") is { } ignorable && names.Add(ignorable.Name))
        {
            copy.Add(ignorable);
        }

        return copy;
    }

    private static bool IsExtension(XElement element)
    {
        return element.Name == s_presentation + "extLst" || element.Name == s_presentation + "clrMapOvr";
    }

    // A diagram of Office 2003 names a shape of the VML drawing of the page, and no relationship.
    private static bool NamesVmlShape(XElement element)
    {
        return element.Descendants(s_legacyDrawing).Any();
    }

    private static bool IsVmlDrawing(Relationship relationship)
    {
        return relationship.Type == TransitionalOnlyContent.VmlDrawingRelationshipType;
    }

    private static bool IsComments(Relationship relationship)
    {
        return relationship.Type.EndsWith("/comments", StringComparison.Ordinal);
    }

    private static bool IsCommentAuthors(Relationship relationship)
    {
        return relationship.Type.EndsWith("/commentAuthors", StringComparison.Ordinal) || relationship.Type.EndsWith("/authors", StringComparison.Ordinal);
    }

    private static bool IsPage(Relationship relationship)
    {
        string kind = relationship.Type[(relationship.Type.LastIndexOf('/') + 1)..];
        return kind is "slide" or "slideLayout" or "slideMaster" or "notesSlide" or "notesMaster" or "handoutMaster";
    }

    // The presentation as a PPTX file, which is made once, when the first slide needs it.
    private OpcPackage OpenPptx()
    {
        if (_package is not null)
        {
            return _package;
        }

        _file = new MemoryStream();
        PptxPresentationSaver.SaveCopy(
            _context.Presentation,
            _file,
            new SaveOptions
            {
                Limits = _context.Scope.Limits,
                Layout = _context.Services,
                Diagnostics = new DiagnosticsOptions { Sink = DiagnosticsSinks.Null },
                Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Transitional },
            },
            _context.Scope.Cancellation);
        _file.Position = 0;
        _scope = new OperationScope(_context.Scope.Limits, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: _context.Scope.Cancellation);
        _package = OpcPackage.Open(_file, new PackageReadOptions(), _scope);
        _main = _package.GetPart(_package.Relationships.First(static relationship => relationship.Type.EndsWith(OfficeDocument, StringComparison.Ordinal)).ResolvedTarget!.Value)!;
        PartName[] names = [.. ListParts(_package, _main, "sldIdLst").Select(static part => part.Name)];
        _slides = new Dictionary<Slide, PartName>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < names.Length; i++)
        {
            _slides.Add(_context.Presentation.Slides[i], names[i]);
        }

        return _package;
    }
}
