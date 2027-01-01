// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Formats.Ppt.Timing;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Objects;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// Reads the private tag <c>___PowerSharp_OOXML</c> of a slide or notes page, which <see cref="DowngradedOoxmlTagWriter"/> describes, and puts the elements in it in the place of what the binary format made
/// of them (T22.23.02, FR-PPT-370).
/// </summary>
/// <remarks>
/// <para>
/// The tag counts while the page has the hash that is in front of the package. A page that a program has changed since is reported with PS2211 and read from its records alone, and so is one
/// whose package cannot be read (PS2212). <see cref="PptLoadOptions.UseRoundTripRecords"/> switches the tag off with the other records that newer programs keep beside the binary content.
/// </para>
/// <para>
/// A shape takes the place of the binary shape with its ID. One that the binary format has nothing for goes where the package says that it was. What leads to other slides and to custom shows
/// is taken from the binary shape where that has it, because it names them by their identifiers; the package has the positions of the slides at the time of the save. Tags and the place in the
/// layout come from the binary shape too.
/// </para>
/// </remarks>
internal sealed class DowngradedOoxmlTagReader
{
    private const int HashLength = 32;
    private const string PresentationMl = PptxNames.PresentationMl;
    private const string SlidePartPrefix = "/ppt/slides/slide";
    private const string PartSuffix = ".xml";
    private static readonly XNamespace s_presentation = PresentationMl;
    private static readonly XNamespace s_compatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private readonly PptLoadContext _context;
    private readonly RoundTripPayloads _payloads;
    private readonly long _offset;
    private readonly List<(Shape Shape, DowngradedShapePlace? Place)> _shapes = [];
    private readonly List<(ActiveXControl Control, DowngradedControlPlace? Place)> _controls = [];
    private readonly HashSet<Shape> _removed = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Shape, Shape> _replaced = new(ReferenceEqualityComparer.Instance);
    private RoundTripPackage? _package;
    private PartGraphNode? _slidePart;
    private bool _hasPage;
    private bool _hidesMasterAnimations;
    private bool _isShadedToTitle;

    private DowngradedOoxmlTagReader(PptLoadContext context, RoundTripPayloads payloads, long offset)
    {
        _context = context;
        _payloads = payloads;
        _offset = offset;
    }

    /// <summary>Opens the tag of a slide or notes page and reads its shapes, which are in no tree yet.</summary>
    /// <param name="context">The load.</param>
    /// <param name="reader">The reader of the page.</param>
    /// <param name="container">The <c>SlideContainer</c> or <c>NotesContainer</c>.</param>
    /// <returns>The tag, or <see langword="null"/> when the page has none that counts.</returns>
    /// <exception cref="ResourceLimitExceededException">The package exceeds a limit.</exception>
    internal static DowngradedOoxmlTagReader? Open(PptLoadContext context, RecordReader reader, in RecordEntry container)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        if (context.RoundTrip is not { } payloads || FindData(reader, container) is not { } data)
        {
            return null;
        }

        byte[] content = reader.Body(data).ToArray();
        byte[] page = reader.Tail(container.Offset).Slice(0, RecordHeader.Size + container.BodyLength).ToArray();
        if (content.Length <= HashLength || DowngradedOoxmlTagWriter.ComputeHash(page) is not { } hash || !hash.AsSpan().SequenceEqual(content.AsSpan(0, HashLength)))
        {
            DocumentReports.Report(context.Reporter, DiagnosticDescriptors.RoundTripRecordOrMetroBlobChecksum, data.Offset, DowngradedOoxmlTagWriter.TagName);
            return null;
        }

        var tag = new DowngradedOoxmlTagReader(context, payloads, data.Offset);
        return payloads.Read(data.Offset, DowngradedOoxmlTagWriter.TagName, () => tag.Read(content.AsMemory(HashLength)));
    }

    /// <summary>Puts the shapes of the tag in the place of the binary ones.</summary>
    /// <param name="page">The slide or notes page, whose drawing has been read.</param>
    internal void RestoreShapes(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        ShapeTree tree = page.Shapes;
        foreach ((Shape shape, DowngradedShapePlace? place) in _shapes)
        {
            uint id = place?.ShapeId ?? shape.Id;
            if (tree.FindById(id) is { ParentCollection: { } shapes } binary)
            {
                Replace(page, shapes, binary, shape);
            }
            else if (place is { } known)
            {
                ShapeList target = known.GroupId != 0 && tree.FindById(known.GroupId) is ShapeGroup group ? group.Shapes : tree.Shapes;
                Attach(tree, shape, id, [], () => target.Insert(Math.Min(known.Index, target.Count), shape));
            }
        }
    }

    /// <summary>Sets the flags of the page that its records have no place for (<see cref="PageFlags"/>).</summary>
    /// <param name="page">The slide or notes page, whose background has been read.</param>
    internal void RestoreFlags(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_hidesMasterAnimations)
        {
            if (page is Slide slide)
            {
                slide.ShowMasterPlaceholderAnimations = false;
            }
            else if (page is NotesPage notes)
            {
                notes.ShowMasterPlaceholderAnimations = false;
            }
        }

        if (_isShadedToTitle && page.BackgroundOrNull is { Properties: { } properties } background)
        {
            background.Properties = properties with { ShadeToTitle = true };
        }
    }

    /// <summary>Puts the controls of the tag in the place of the pictures that stand for them.</summary>
    /// <param name="slide">The slide, whose drawing has been read.</param>
    /// <param name="shapes">The shapes of the drawing by their identifiers.</param>
    internal void RestoreControls(Slide slide, IReadOnlyDictionary<uint, Shape>? shapes)
    {
        ArgumentNullException.ThrowIfNull(slide);
        foreach ((ActiveXControl control, DowngradedControlPlace? place) in _controls)
        {
            if (place is { ShapeId: not 0 } drawn && shapes?.GetValueOrDefault(drawn.ShapeId) is { ParentCollection: { } owner } picture && owner.Remove(picture))
            {
                _ = _removed.Add(picture);
            }

            slide.Controls.AttachAt(Math.Min(place?.Index ?? int.MaxValue, slide.Controls.Count), control);
        }
    }

    /// <summary>Reads the transition, the timing and the comments of the slide, when it lost one of them.</summary>
    /// <param name="slide">The slide, with the shapes of <see cref="RestoreShapes"/>.</param>
    /// <returns><see langword="true"/> when the slide has them now; otherwise its records say what it has.</returns>
    /// <exception cref="ResourceLimitExceededException">The package exceeds a limit.</exception>
    internal bool RestoreSlide(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (_slidePart is not { } part)
        {
            return false;
        }

        bool isRead = _payloads.Read(_offset, DowngradedOoxmlTagWriter.TagName, () =>
        {
            ReadAnimation(slide, part);
            ReadAuthors(part);
            ReadComments(slide, part);
            return this;
        }) is not null;
        if (!isRead)
        {
            Clear(slide);
        }

        return isRead;
    }

    /// <summary>Gives the shapes of the drawing by their identifiers, with the restored ones in the place of those that they replaced.</summary>
    /// <param name="shapes">The shapes as the drawing was read.</param>
    /// <returns>The shapes that are on the slide.</returns>
    internal IReadOnlyDictionary<uint, Shape>? Follow(IReadOnlyDictionary<uint, Shape>? shapes)
    {
        return shapes?.Where(pair => !_removed.Contains(pair.Value)).ToDictionary(static pair => pair.Key, pair => _replaced.GetValueOrDefault(pair.Value, pair.Value));
    }

    /// <summary>Gives the shapes with animation settings, with the restored ones in the place of those that they replaced.</summary>
    /// <param name="shapes">The shapes as the drawing was read.</param>
    /// <returns>The shapes that are on the slide.</returns>
    internal IReadOnlyList<AnimatedShape> Follow(IReadOnlyList<AnimatedShape> shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        return [.. shapes.Where(item => !_removed.Contains(item.Shape)).Select(item => _replaced.TryGetValue(item.Shape, out Shape? shape) ? item with { Shape = shape } : item)];
    }

    private static RecordEntry? FindData(RecordReader reader, in RecordEntry container)
    {
        foreach (RecordEntry tags in reader.Children(container))
        {
            if (tags.Header.Type != (ushort)RecordType.ProgTags || !tags.Header.IsContainer)
            {
                continue;
            }

            foreach (RecordEntry tag in reader.Children(tags))
            {
                if (tag.Header.Type != (ushort)RecordType.ProgBinaryTag || !tag.Header.IsContainer)
                {
                    continue;
                }

                bool isNamed = false;
                foreach (RecordEntry child in reader.Children(tag))
                {
                    if (child.Header.Type == (ushort)RecordType.CString)
                    {
                        isNamed = CStringAtom.Read(reader, child, out _) == DowngradedOoxmlTagWriter.TagName;
                    }
                    else if (isNamed && child.Header.Type == (ushort)RecordType.BinaryTagDataBlob)
                    {
                        return child;
                    }
                }
            }
        }

        return null;
    }

    // ---- the package --------------------------------------------------------------------------------------------------------------------------------------------------------

    private DowngradedOoxmlTagReader? Read(ReadOnlyMemory<byte> content)
    {
        _package = _payloads.Open(content, FindSlide);
        foreach (PartGraphEdge edge in _package.PackageEdges)
        {
            bool isSlide = edge.Relationship.Type == DowngradedOoxmlTagWriter.SlideRelationship;
            bool isControl = edge.Relationship.Type == DowngradedOoxmlTagWriter.ControlRelationship;
            bool isPage = edge.Relationship.Type == DowngradedOoxmlTagWriter.PageRelationship;
            if (!isSlide && !isControl && !isPage && edge.Relationship.Type != DowngradedOoxmlTagWriter.ShapeRelationship)
            {
                continue;
            }

            if (edge.Target is not { } part)
            {
                return null;
            }

            if (isSlide)
            {
                _slidePart = part;
            }
            else if (isPage)
            {
                if (_package.ReadXml(part) is not { } page)
                {
                    return null;
                }

                _hasPage = true;
                _hidesMasterAnimations = IsSet(page.Attribute(DowngradedOoxmlTagWriter.MasterAnimationsAttribute), "0", "false");
                _isShadedToTitle = IsSet(
                    page.Element(s_presentation + "cSld")?.Element(s_presentation + "bg")?.Element(s_presentation + "bgPr")?.Attribute(DowngradedOoxmlTagWriter.ShadeToTitleAttribute), "1", "true");
            }
            else if (isControl)
            {
                if (ReadControl(part) is not { } control)
                {
                    return null;
                }

                _controls.Add((control, DowngradedControlPlace.TryParse(edge.Relationship.Id)));
            }
            else
            {
                if (ReadShape(part) is not { } shape)
                {
                    return null;
                }

                _shapes.Add((shape, DowngradedShapePlace.TryParse(edge.Relationship.Id)));
            }
        }

        // The writer makes no empty package: the repair of a damaged one can leave nothing.
        return _shapes.Count > 0 || _controls.Count > 0 || _slidePart is not null || _hasPage ? this : null;
    }

    private static bool IsSet(XAttribute? attribute, string number, string word)
    {
        return attribute is not null && (attribute.Value == number || attribute.Value == word);
    }

    private Slide? FindSlide(PartName part)
    {
        SlideList slides = _context.Presentation.Slides;
        string name = part.Value;
        return name.StartsWith(SlidePartPrefix, StringComparison.Ordinal)
            && name.EndsWith(PartSuffix, StringComparison.Ordinal)
            && int.TryParse(name.AsSpan(SlidePartPrefix.Length, name.Length - SlidePartPrefix.Length - PartSuffix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            && number > 0
            && number <= slides.Count
                ? slides[number - 1]
                : null;
    }

    private Shape? ReadShape(PartGraphNode part)
    {
        if (_package!.ReadXml(part) is not { } element)
        {
            return null;
        }

        using MemoryStream page = WritePage(element, "sldLayout");
        Shape? shape = null;
        _package.ReadPart(part, (options, shapes) =>
        {
            var layout = new SlideLayout(_context.Presentation);
            using PptxPartReader reader = _payloads.Context.OpenStream(page, part.Name.Value);
            _ = CommonSlideDataMapper.Read(_payloads.Context, reader, layout, PageSchema.Layout, static _ => { }, options);
            shapes.Complete(layout);
            if (layout.Shapes.Shapes.Count > 0)
            {
                shape = layout.Shapes.Shapes[0];
                MetroBlobReader.ReadLateParts(layout.Shapes.Shapes);
                _ = layout.Shapes.Shapes.Remove(shape);
            }
        });
        return shape;
    }

    // Only slides have controls. What a control has in other parts is read here, while the package is open.
    private ActiveXControl? ReadControl(PartGraphNode part)
    {
        if (_package!.ReadXml(part) is not { } element)
        {
            return null;
        }

        using MemoryStream page = WritePage(element, "sld", PptxNames.Controls);
        ActiveXControl? control = null;
        _package.ReadPart(part, (options, shapes) =>
        {
            var slide = new Slide(_context.Presentation);
            using PptxPartReader reader = _payloads.Context.OpenStream(page, part.Name.Value);
            _ = CommonSlideDataMapper.Read(_payloads.Context, reader, slide, PageSchema.Slide, static _ => { }, options);
            shapes.Complete(slide);
            shapes.Controls.Read(_payloads.Context, slide, part.Name.Value);
            if (slide.Controls.Count > 0)
            {
                control = slide.Controls.DetachAt(0);
                _ = control.BinaryData;
            }
        });
        return control;
    }

    // The readers of shapes read pages, so the element goes into the shape tree of one. The namespaces and the list of those that a reader may ignore go to its root. The tags of a shape are in
    // the binary shape, and the parts that hold them in a PPTX file are not read here.
    private static MemoryStream WritePage(XElement element, string root, string? list = null)
    {
        XElement[] tags = [.. element.Descendants(s_presentation + "custDataLst")];
        foreach (XElement tag in tags)
        {
            tag.Remove();
        }

        XAttribute? ignorable = element.Attribute(s_compatibility + "Ignorable");
        var page = new XElement(
            s_presentation + root,
            element.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration),
            ignorable,
            new XElement(
                s_presentation + "cSld",
                new XElement(
                    s_presentation + "spTree",
                    new XElement(
                        s_presentation + "nvGrpSpPr",
                        new XElement(s_presentation + "cNvPr", new XAttribute("id", "1"), new XAttribute("name", string.Empty)),
                        new XElement(s_presentation + "cNvGrpSpPr"),
                        new XElement(s_presentation + "nvPr")),
                    new XElement(s_presentation + "grpSpPr"),
                    list is null ? element : null),
                list is null ? null : new XElement(s_presentation + list, element)));
        page.Descendants().Attributes(s_compatibility + "Ignorable").Remove();
        var output = new MemoryStream();
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings { CloseOutput = false, CheckCharacters = false }))
        {
            page.Save(writer);
        }

        output.Position = 0;
        return output;
    }

    // ---- shapes -------------------------------------------------------------------------------------------------------------------------------------------------------------

    private void Replace(SlideBase page, ShapeList shapes, Shape binary, Shape shape)
    {
        var before = new Dictionary<uint, Shape>();
        foreach (Shape item in ShapeList.ListSubtrees([binary]))
        {
            _ = before.TryAdd(item.Id, item);
        }

        shape.Placeholder = ChoosePlaceholder(page, shape, binary);
        Attach(page.Shapes, shape, binary.Id, before, () => _ = shapes.ReplaceAt(shapes.IndexOf(binary), shape));
        _replaced[binary] = shape;
        foreach (Shape item in ShapeList.ListSubtrees([shape]))
        {
            if (before.TryGetValue(item.Id, out Shape? old))
            {
                _replaced[old] = item;
                TakeOver(old, item);
            }
        }
    }

    // The identifiers of the shapes that go are taken in the tree already, so the shapes that come have them without asking. A connector that is glued to one stays so.
    private static void Attach(ShapeTree tree, Shape shape, uint id, Dictionary<uint, Shape> before, Action attach)
    {
        shape.SetIdFromFile(id);
        bool isDeferred = tree.IsIdAssignmentDeferred;
        tree.IsIdAssignmentDeferred = true;
        try
        {
            attach();
        }
        finally
        {
            tree.IsIdAssignmentDeferred = isDeferred;
        }

        foreach (Shape item in ShapeList.ListSubtrees([shape]))
        {
            if (before.ContainsKey(item.Id))
            {
                item.IssueId(item.Id, tree, null);
            }
            else if (!tree.TryAdoptReadId(item))
            {
                tree.AssignNewId(item);
            }
        }
    }

    // Without the layouts and the notes master of the presentation that was saved, those of the file can have other indexes.
    private Placeholder? ChoosePlaceholder(SlideBase page, Shape shape, Shape binary)
    {
        if (page is SlideMaster or SlideLayout)
        {
            return binary.Placeholder;
        }

        SlideBase? source = page is Slide slide ? slide.Layout : _context.Presentation.NotesMaster;
        return shape.Placeholder is { } own && source is not null
            && ((source is SlideLayout layout && _context.IsRoundTripLayout(layout))
                || source.Shapes.Descendants().Any(item => item.Placeholder is { } role && role.Type == own.Type && role.EffectiveIndex == own.EffectiveIndex))
                ? own
                : binary.Placeholder ?? shape.Placeholder;
    }

    private static void TakeOver(Shape binary, Shape shape)
    {
        if (binary.ClickAction is { TargetSlide: not null } or { TargetCustomShow: not null })
        {
            shape.ClickAction = binary.ClickAction;
        }

        if (binary.HoverAction is { TargetSlide: not null } or { TargetCustomShow: not null })
        {
            shape.HoverAction = binary.HoverAction;
        }

        if (binary.ExistingCustomData is { } data)
        {
            foreach (Tag tag in data.Tags)
            {
                _ = shape.AppData.Tags.AddLoaded(tag.Name, tag.Value, null);
            }
        }
    }

    // ---- the slide ----------------------------------------------------------------------------------------------------------------------------------------------------------

    // The readers of a page keep the markup of what they read, which leads to parts of the package. The slide gets copies, which are written from the model.
    private void ReadAnimation(Slide slide, PartGraphNode part)
    {
        _package!.ReadPart(part, (options, readers) =>
        {
            using Stream content = part.Part.OpenRead();
            using PptxPartReader reader = _payloads.Context.OpenStream(content, part.Name.Value);
            _ = CommonSlideDataMapper.Read(_payloads.Context, reader, slide, PageSchema.Slide, static _ => { }, options);
        });
        PageAnimationMapper.CopyTransition(slide, slide);
        if (_context.LegacyAnimation == LegacyAnimationMode.Ignore)
        {
            ClearTiming(slide);
        }
        else
        {
            PageAnimationMapper.CopyTiming(slide, slide);
        }
    }

    private void Clear(Slide slide)
    {
        var empty = new Slide(_context.Presentation);
        PageAnimationMapper.CopyTransition(empty, slide);
        PageAnimationMapper.CopyTiming(empty, slide);
        slide.CommentsOrNull?.DetachAll();
    }

    private void ClearTiming(Slide slide)
    {
        PageAnimationMapper.CopyTiming(new Slide(_context.Presentation), slide);
    }

    // Each slide with a loss has all authors. Those that the records of other slides named have no identifiers yet.
    private void ReadAuthors(PartGraphNode part)
    {
        CommenterList authors = _context.Presentation.Commenters;
        foreach (XElement list in ReadLists(part, static type => type.EndsWith("/commentAuthors", StringComparison.Ordinal) || type.EndsWith("/authors", StringComparison.Ordinal)))
        {
            bool isLegacy = list.Name.Namespace == s_presentation;
            foreach (XElement element in list.Elements().Where(static element => element.Name.LocalName is "cmAuthor" or "author"))
            {
                string? id = element.Attribute("id")?.Value;
                uint? legacyId = isLegacy && uint.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out uint number) ? number : null;
                Guid? modernId = !isLegacy && Guid.TryParse(id, out Guid guid) ? guid : null;
                if ((legacyId is null && modernId is null)
                    || (legacyId is { } legacy && authors.FindByLegacyId(legacy) is not null)
                    || (modernId is { } modern && authors.FindByModernId(modern) is not null))
                {
                    continue;
                }

                string name = element.Attribute("name")?.Value ?? string.Empty;
                string initials = element.Attribute("initials")?.Value ?? string.Empty;
                XElement presence = element.Descendants().FirstOrDefault(static child => child.Name.LocalName == "presenceInfo") ?? element;
                Commenter? author = authors.FindByIdentity(name, initials);
                if (author is null || !authors.TryTakeIds(author, legacyId, modernId))
                {
                    author = authors.AddLoaded(
                        name,
                        initials,
                        legacyId is { } free && !authors.IsLegacyIdUsed(free) ? legacyId : null,
                        modernId is { } unused && !authors.IsModernIdUsed(unused) ? modernId : null,
                        null,
                        null,
                        authors.Count);
                }

                author.UserId ??= presence.Attribute("userId")?.Value;
                author.ProviderId ??= presence.Attribute("providerId")?.Value;
                if (isLegacy && int.TryParse(element.Attribute("clrIdx")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int color))
                {
                    author.SetColorIndex(color);
                }
            }
        }
    }

    private void ReadComments(Slide slide, PartGraphNode part)
    {
        foreach (PartGraphEdge edge in part.Outgoing)
        {
            if (edge.Target is not { } comments || !edge.Relationship.Type.EndsWith("/comments", StringComparison.Ordinal) || _package!.ReadXml(comments) is not { } root)
            {
                continue;
            }

            using PptxPartReader reader = _payloads.Context.OpenPart(comments.Part);
            var recorder = new PreservedXmlRecorder(reader, new SourcePartNode(comments.Name), _payloads.Context.Scope);
            _ = root.Name.Namespace == s_presentation
                ? LegacyCommentsMapper.Read(_payloads.Context, reader, slide, recorder)
                : ModernCommentsMapper.Read(_payloads.Context, reader, slide, recorder);
            while (reader.Read())
            {
                // The recorder receives what follows the content that the mapper read.
            }

            recorder.Complete();
        }
    }

    private IEnumerable<XElement> ReadLists(PartGraphNode part, Func<string, bool> isWanted)
    {
        foreach (PartGraphEdge edge in part.Outgoing)
        {
            if (edge.Target is { } target && isWanted(edge.Relationship.Type) && _package!.ReadXml(target) is { } root)
            {
                yield return root;
            }
        }
    }
}

/// <summary>Where a control of the private tag was, which is the ID of the relationship that leads to it: <c>control</c><i>ID</i><c>_</c><i>index</i>.</summary>
/// <param name="ShapeId">The identifier of the picture that stands for it in the drawing, or 0 when it has none.</param>
/// <param name="Index">Its place among the controls of the slide, from 0.</param>
internal readonly record struct DowngradedControlPlace(uint ShapeId, int Index)
{
    private const string Prefix = "control";

    /// <summary>Reads the ID of a relationship.</summary>
    /// <param name="id">The ID.</param>
    /// <returns>The place, or <see langword="null"/> when the ID says none.</returns>
    internal static DowngradedControlPlace? TryParse(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        string[] parts = id.StartsWith(Prefix, StringComparison.Ordinal) ? id[Prefix.Length..].Split('_') : [];
        return parts.Length == 2
            && uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint shape)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                ? new DowngradedControlPlace(shape, index)
                : null;
    }

    /// <summary>Gives the ID of the relationship.</summary>
    /// <returns>The ID.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Prefix}{ShapeId}_{Index}");
    }
}

/// <summary>Where a shape of the private tag was, which is the ID of the relationship that leads to it: <c>shape</c><i>ID</i><c>_</c><i>ID of the group, or 0</i><c>_</c><i>index</i>.</summary>
/// <param name="ShapeId">The ID of the shape.</param>
/// <param name="GroupId">The ID of the group that it is in, or 0 when it is in none.</param>
/// <param name="Index">Its place among the shapes there, from 0.</param>
internal readonly record struct DowngradedShapePlace(uint ShapeId, uint GroupId, int Index)
{
    private const string Prefix = "shape";

    /// <summary>Gets the place of a shape.</summary>
    /// <param name="shape">The shape, which is on a page.</param>
    /// <returns>The place.</returns>
    internal static DowngradedShapePlace Of(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return new DowngradedShapePlace(shape.Id, shape.ContainingGroup?.Id ?? 0, shape.ParentCollection!.IndexOf(shape));
    }

    /// <summary>Reads the ID of a relationship.</summary>
    /// <param name="id">The ID.</param>
    /// <returns>The place, or <see langword="null"/> when the ID says none.</returns>
    internal static DowngradedShapePlace? TryParse(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        string[] parts = id.StartsWith(Prefix, StringComparison.Ordinal) ? id[Prefix.Length..].Split('_') : [];
        return parts.Length == 3
            && uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint shape)
            && uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint group)
            && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                ? new DowngradedShapePlace(shape, group, index)
                : null;
    }

    /// <summary>Gives the ID of the relationship.</summary>
    /// <returns>The ID.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Prefix}{ShapeId}_{GroupId}_{Index}");
    }
}
