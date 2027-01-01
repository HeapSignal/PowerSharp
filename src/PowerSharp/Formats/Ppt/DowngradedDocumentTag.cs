// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// Writes and reads the private tag <c>___PowerSharp_OOXML</c> of the presentation, which has what the binary format has nothing for: the sections and the placeholders that are text boxes (FR-PPT-370,
/// <see cref="PptSaveOptions.PreserveDowngradedOoxml"/>). <see cref="DowngradedOoxmlTagWriter"/> describes the one of a slide.
/// </summary>
/// <remarks>
/// The data is the SHA-256 of the identifiers in the slide list (32 bits each, little-endian) and behind it a package. A relationship of the type <see cref="SectionsRelationship"/> leads to
/// the <c>p:ext</c> with the <c>p14:sectionLst</c> of the presentation, where the slides have their identifiers in the binary file. When a program adds, removes or moves a slide, the hash does
/// not match any more, and the presentation has no sections. A relationship of the type <see cref="TextBoxesRelationship"/> leads to a list of the placeholders with <c>p:cNvSpPr/@txBox</c>, which
/// PowerPoint writes when it converts an OpenDocument file: a placeholder of the binary format is a rectangle and says nothing about it (none of 929 placeholders of the corpus is of the type of a text box).
/// </remarks>
internal static class DowngradedDocumentTag
{
    /// <summary>The type of the relationship of the package to the sections.</summary>
    internal const string SectionsRelationship = "https://heapsignal.github.io/PowerSharp/ns/2026/relationships/downgradedSections";

    /// <summary>The type of the relationship of the package to the placeholders that are text boxes.</summary>
    internal const string TextBoxesRelationship = "https://heapsignal.github.io/PowerSharp/ns/2026/relationships/downgradedTextBoxes";

    private const string TextBoxesPath = "/ppt/elements/textBoxes.xml";
    private const string PartPath = "/ppt/elements/sections.xml";
    private const string ContentType = "application/xml";
    private static readonly XNamespace s_presentation = PptxNames.PresentationMl;
    private static readonly XNamespace s_office2010 = "http://schemas.microsoft.com/office/powerpoint/2010/main";

    /// <summary>Makes the data of the tag.</summary>
    /// <param name="context">The save.</param>
    /// <returns>The data; empty when the presentation loses nothing or the options do not ask for the tag.</returns>
    internal static byte[] Create(PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Options.PreserveDowngradedOoxml)
        {
            return [];
        }

        SectionList? sections = context.Presentation.SectionsOrNull is { Count: > 0 } known ? known : null;
        XElement? textBoxes = ListTextBoxes(context.Presentation);
        if (sections is null && textBoxes is null)
        {
            return [];
        }

        PptPageEntry[] slides = [.. context.Plan.Pages.Where(static page => page.Role == PptPageRole.Slide)];
        using var package = OpcPackage.Create();
        if (sections is not null)
        {
            AddPart(package, PartPath, SectionsRelationship, ListSections(sections, slides));
        }

        if (textBoxes is not null)
        {
            AddPart(package, TextBoxesPath, TextBoxesRelationship, textBoxes);
        }

        using var content = new MemoryStream();
        content.Write(ComputeHash([.. slides.Select(static page => page.RecordId)]));
        using (OperationScope nested = context.Scope.BeginNested())
        {
            package.Save(content, new PackageWriteOptions(), null, nested);
        }

        return content.ToArray();
    }

    private static void AddPart(OpcPackage package, string path, string relationship, XElement content)
    {
        OpcPart part = package.AddPart(PartName.Parse(path), ContentType);
        using (Stream output = part.OpenWrite())
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false), CloseOutput = false, CheckCharacters = false }))
        {
            content.Save(writer);
        }

        _ = package.Relationships.AddInternal(relationship, part.Name, null);
    }

    private static XElement ListSections(SectionList sections, PptPageEntry[] slides)
    {
        var identifiers = new Dictionary<Slide, uint>(slides.Length, ReferenceEqualityComparer.Instance);
        foreach (PptPageEntry page in slides)
        {
            identifiers.Add((Slide)page.Page, page.RecordId);
        }

        var list = new XElement(s_office2010 + "sectionLst", new XAttribute(XNamespace.Xmlns + "p14", s_office2010.NamespaceName));
        foreach (Section section in sections)
        {
            list.Add(new XElement(
                s_office2010 + "section",
                new XAttribute("name", TagsMapper.EscapeUnrepresentable(section.Name)),
                new XAttribute("id", section.Id.ToString("B").ToUpperInvariant()),
                new XElement(
                    s_office2010 + "sldIdLst",
                    section.Slides.Where(identifiers.ContainsKey).Select(slide => new XElement(s_office2010 + "sldId", new XAttribute("id", identifiers[slide]))))));
        }

        return new XElement(s_presentation + "ext", new XAttribute(XNamespace.Xmlns + "p", s_presentation.NamespaceName), new XAttribute("uri", SectionListMapper.ExtensionUri), list);
    }

    // Pages are named by their place, which the hash of the slide list confirms.
    private static XElement? ListTextBoxes(Presentation presentation)
    {
        var list = new XElement("textBoxes");
        foreach ((string kind, string index, SlideBase page) in GetPages(presentation))
        {
            string shapes = string.Join(' ', page.Shapes.Descendants().OfType<VectorShape>().Where(static shape => shape is { IsTextBox: true, Placeholder: not null, HasId: true })
                .Select(static shape => shape.Id.ToString(CultureInfo.InvariantCulture)));
            if (shapes.Length > 0)
            {
                list.Add(new XElement(kind, new XAttribute("index", index), new XAttribute("shapes", shapes)));
            }
        }

        return list.HasElements ? list : null;
    }

    // A file without the round-trip records has other layouts, so the index of a layout says how many its master has.
    private static IEnumerable<(string Kind, string Index, SlideBase Page)> GetPages(Presentation presentation)
    {
        for (int i = 0; i < presentation.Masters.Count; i++)
        {
            SlideMaster master = presentation.Masters[i];
            yield return ("master", i.ToString(CultureInfo.InvariantCulture), master);
            for (int k = 0; k < master.Layouts.Count; k++)
            {
                yield return ("layout", string.Create(CultureInfo.InvariantCulture, $"{i}:{k}/{master.Layouts.Count}"), master.Layouts[k]);
            }
        }

        for (int i = 0; i < presentation.Slides.Count; i++)
        {
            yield return ("slide", i.ToString(CultureInfo.InvariantCulture), presentation.Slides[i]);
        }
    }

    /// <summary>Makes text boxes of the placeholders that the tag names. A tag that does not count is reported by <see cref="Apply"/>.</summary>
    /// <param name="payloads">Reads the package.</param>
    /// <param name="document">The reader of the document container.</param>
    /// <param name="info">The tags of the document.</param>
    /// <param name="slideIds">The identifiers in the slide list.</param>
    /// <param name="presentation">The presentation with its masters and slides, and their shapes.</param>
    /// <exception cref="ResourceLimitExceededException">The package exceeds a limit.</exception>
    internal static void ApplyTextBoxes(RoundTripPayloads payloads, RecordReader document, DocInfoList info, IReadOnlyList<uint> slideIds, Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(info);
        if (info.FindTag(DowngradedOoxmlTagWriter.TagName)?.Data is not { } data || GetPackage(document.Body(data).ToArray(), slideIds) is not { } content)
        {
            return;
        }

        _ = payloads.Read(data.Offset, DowngradedOoxmlTagWriter.TagName, () =>
        {
            RoundTripPackage package = payloads.Open(content);
            if (package.PackageEdges.FirstOrDefault(static edge => edge.Relationship.Type == TextBoxesRelationship) is not { } edge)
            {
                return presentation;
            }

            if (edge.Target is not { } part || package.ReadXml(part) is not { } list)
            {
                return null;
            }

            ILookup<(string LocalName, string?), string?> shapes = list.Elements().ToLookup(static element => (element.Name.LocalName, (string?)element.Attribute("index")), static element => (string?)element.Attribute("shapes"));
            foreach ((string kind, string index, SlideBase page) in GetPages(presentation))
            {
                foreach (string item in shapes[(kind, index)].SelectMany(static ids => (ids ?? string.Empty).Split(' ')))
                {
                    if (uint.TryParse(item, NumberStyles.None, CultureInfo.InvariantCulture, out uint id) && page.Shapes.FindById(id) is VectorShape { Placeholder: not null } shape)
                    {
                        shape.IsTextBox = true;
                    }
                }
            }

            return presentation;
        });
    }

    private static ReadOnlyMemory<byte>? GetPackage(byte[] content, IReadOnlyList<uint> slideIds)
    {
        byte[] hash = ComputeHash(slideIds);
        if (content.Length <= hash.Length || !hash.AsSpan().SequenceEqual(content.AsSpan(0, hash.Length)))
        {
            return null;
        }

        return content.AsMemory(hash.Length);
    }

    /// <summary>Gives the presentation the sections of the tag, when the file has one that counts.</summary>
    /// <param name="payloads">Reads the package.</param>
    /// <param name="document">The reader of the document container.</param>
    /// <param name="info">The tags of the document.</param>
    /// <param name="slideIds">The identifiers in the slide list.</param>
    /// <param name="slides">The slides by these identifiers.</param>
    /// <param name="presentation">The presentation with its slides.</param>
    /// <param name="reporter">The reporter of the load.</param>
    /// <exception cref="ResourceLimitExceededException">The package exceeds a limit.</exception>
    internal static void Apply(
        RoundTripPayloads payloads,
        RecordReader document,
        DocInfoList info,
        IReadOnlyList<uint> slideIds,
        IReadOnlyDictionary<uint, Slide> slides,
        Presentation presentation,
        DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(info);
        if (info.FindTag(DowngradedOoxmlTagWriter.TagName)?.Data is not { } data)
        {
            return;
        }

        if (GetPackage(document.Body(data).ToArray(), slideIds) is not { } content)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.RoundTripRecordOrMetroBlobChecksum, data.Offset, DowngradedOoxmlTagWriter.TagName);
            return;
        }

        _ = payloads.Read(data.Offset, DowngradedOoxmlTagWriter.TagName, () =>
        {
            RoundTripPackage package = payloads.Open(content);
            if (package.PackageEdges.FirstOrDefault(static edge => edge.Relationship.Type == SectionsRelationship)?.Target is not { } part)
            {
                return null;
            }

            using Stream stream = part.Part.OpenRead();
            using PptxPartReader reader = payloads.Context.OpenStream(stream, part.Name.Value);
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                return null;
            }

            SectionListMapper.ReadExtension(payloads.Context, reader, presentation);
            _ = SectionListMapper.Resolve(payloads.Context, presentation, slides, part.Name.Value);
            return presentation;
        });
    }

    private static byte[] ComputeHash(IReadOnlyList<uint> slideIds)
    {
        ArgumentNullException.ThrowIfNull(slideIds);
        byte[] bytes = new byte[slideIds.Count * sizeof(uint)];
        for (int i = 0; i < slideIds.Count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * sizeof(uint)), slideIds[i]);
        }

        return SHA256.HashData(bytes);
    }
}
