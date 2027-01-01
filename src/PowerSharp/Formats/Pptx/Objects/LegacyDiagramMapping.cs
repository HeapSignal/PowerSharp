// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Objects;
using PowerSharp.Objects.Vml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Objects;

/// <summary>
/// Maps compatibility graphic frames (<c>com:legacyDrawing@spid</c>) whose VML shape is a diagram to <see cref="LegacyDiagramShape"/> (spec 15 section 5.4, SR-MED-050). A diagram is a <c>v:group</c>
/// with <c>editas</c> other than <c>canvas</c>, or with an <c>o:diagram</c> element. The element is written back with the bytes of the file; anything else stays an <see cref="UnknownGraphicShape"/>.
/// The frame names no relationship, so a copy of a diagram, and one from a package inside a record, has its drawing with it (<see cref="LegacyDiagramDrawing"/>), and another page that it is written to gets a part with that.
/// </summary>
internal sealed class LegacyDiagramMapping
{
    private const string Compatibility = GraphicDataUriTable.LegacyDiagramUri;

    /// <summary>The namespace of <c>com:legacyDrawing</c>, which the mapping reads.</summary>
    internal static readonly string[] Namespaces = [Compatibility];

    private const string ElementName = "legacyDrawing";

    private readonly ObjectReadBindings? _bindings;
    private readonly KeptGraphicData<object> _kept;
    private readonly Dictionary<LegacyDiagramShape, (string ShapeId, PartName Part)> _sources = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<LegacyDiagramShape, LegacyDiagramMapping> _origins = new(ReferenceEqualityComparer.Instance);
    private readonly List<LegacyDiagramDrawing> _written = [];
    private PartName? _partName;
    private IBlipWriteHost? _page;
    private ClonedParts? _parts;
    private Func<Shape, bool>? _isWhereItWasRead;

    /// <summary>Initializes the mapping of one part.</summary>
    /// <param name="nonVisual">The reader of the non-visual properties of the part.</param>
    /// <param name="transforms">The transforms of the part.</param>
    /// <param name="bindings">The parts of the package, or <see langword="null"/> to keep every diagram as it is in the file.</param>
    public LegacyDiagramMapping(NonVisualPropertiesReader? nonVisual, ShapeTransformTable? transforms, ObjectReadBindings? bindings)
    {
        _kept = new KeptGraphicData<object>(nonVisual, transforms);
        _bindings = bindings;
    }

    /// <summary>Registers the reader.</summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    public void Register(ShapeTreeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        if (_bindings is not null)
        {
            _ = seams.GraphicData.Register(GraphicDataKind.LegacyDiagram, Read);
        }
    }

    /// <summary>Registers the writer.</summary>
    /// <param name="seams">The seams of the shape-tree write.</param>
    /// <param name="page">What creates the relationships of the part.</param>
    /// <param name="parts">The parts of the save, which get the drawings that diagrams bring along, or <see langword="null"/> for a write without parts.</param>
    /// <param name="isWhereItWasRead">Tells whether a shape is written to the page that it was read from, which has the drawing.</param>
    public void RegisterWriter(ShapeTreeWriteSeams seams, IBlipWriteHost page, ClonedParts? parts, Func<Shape, bool> isWhereItWasRead)
    {
        ArgumentNullException.ThrowIfNull(seams);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(isWhereItWasRead);
        _page = page;
        _isWhereItWasRead = isWhereItWasRead;
        _parts = parts;
        ShapeChildWriter? data = seams.GraphicData;
        seams.GraphicData = data is null ? Write : (services, shape) => data(services, shape) || Write(services, shape);
    }

    /// <summary>Completes the frames of a page after its part was read.</summary>
    public void CompleteFrames()
    {
        _kept.CompleteFrames();
    }

    /// <summary>Plans what was kept for the diagrams of a tree.</summary>
    /// <param name="emitter">The emitter of the part.</param>
    /// <param name="tree">The shape tree.</param>
    public void Plan(PreservedXmlEmitter emitter, ShapeTree tree)
    {
        _kept.Plan(emitter, tree);
    }

    /// <summary>Copies what was kept for a diagram.</summary>
    /// <param name="from">The frame that was read.</param>
    /// <param name="to">The same frame, or its clone.</param>
    /// <param name="target">The mapping that gets the entry.</param>
    public void CopyPreservation(Shape from, Shape to, LegacyDiagramMapping target)
    {
        ArgumentNullException.ThrowIfNull(target);
        _kept.Copy(from, to, target._kept);
        if (from is not LegacyDiagramShape read || to is not LegacyDiagramShape copy || !_sources.TryGetValue(read, out (string ShapeId, PartName Part) source))
        {
            return;
        }

        if (ReferenceEquals(from, to))
        {
            target._origins[copy] = this;
        }
        else if (ReferenceEquals(target, this))
        {
            _sources[copy] = source;
        }
        else
        {
            // The presentation that an import comes from can be closed before the save.
            copy.Drawing = TakeAlong(read);
        }
    }

    private GraphicShape? Read(ShapeReadServices services, PptxPartReader reader, UnknownGraphicShape staging, string uri)
    {
        _partName = reader.PartName is { } name ? PartName.Parse(name) : null;
        return _kept.Read(services, reader, staging, uri, ReadFrame);
    }

    private (GraphicShape Frame, object State)? ReadFrame(PptxReadContext context, PptxPartReader reader)
    {
        if (_partName is not { } partName || _bindings!.GetPart(partName) is not { } page || reader.IsEmptyElement)
        {
            return null;
        }

        string? shapeId = null;
        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            if (shapeId is null && reader.NamespaceURI == Compatibility && reader.LocalName == ElementName)
            {
                shapeId = reader.GetAttribute("spid");
            }

            _ = reader.ReadRawElement(out _);
        }

        if (string.IsNullOrEmpty(shapeId))
        {
            return null;
        }

        foreach ((PartName name, byte[] content) in OleVmlForm.ReadDrawings(page, _bindings.GetPart))
        {
            if (VmlElement.Find(context.Scope, name.Value, content, shapeId) is { } found && Recognize(found.Shape) is { } kind)
            {
                var frame = new LegacyDiagramShape(found.Shape, found.ShapeTypes, kind);
                _sources[frame] = (shapeId, name);

                // Media of its own says that the package is gone after the load.
                if (_bindings.GetMedia is not null)
                {
                    frame.Drawing = TakeAlong(frame);
                }

                return (frame, frame);
            }
        }

        return null;
    }

    private static LegacyDiagramKind? Recognize(VmlElement shape)
    {
        if (shape is not { Name: "group", IsOffice: false } || string.Equals(shape.Get("editas"), "canvas", StringComparison.Ordinal))
        {
            return null;
        }

        return shape.Get("editas") switch
        {
            "orgchart" => LegacyDiagramKind.OrganizationChart,
            "cycle" => LegacyDiagramKind.Cycle,
            "radial" => LegacyDiagramKind.Radial,
            "stacked" => LegacyDiagramKind.Pyramid,
            "venn" => LegacyDiagramKind.Venn,
            "bullseye" => LegacyDiagramKind.Target,
            _ => shape.Children.Any(static child => child is { Name: "diagram", IsOffice: true }) ? LegacyDiagramKind.Unknown : null,
        };
    }

    // Gives a diagram that these readers hold its drawing, for a page that does not have it.
    private LegacyDiagramDrawing? TakeAlong(LegacyDiagramShape frame)
    {
        if (!_sources.TryGetValue(frame, out (string ShapeId, PartName Part) source) || _bindings?.GetPart(source.Part) is not { } drawing)
        {
            return null;
        }

        ImmutableArray<LegacyDiagramPart>.Builder related = ImmutableArray.CreateBuilder<LegacyDiagramPart>();
        foreach (Relationship relationship in drawing.Relationships)
        {
            if (relationship.ResolvedTarget is not { } target)
            {
                related.Add(new LegacyDiagramPart(relationship.Id, relationship.Type, relationship.Target, null, []));
            }
            else if (_bindings.GetPart(target) is { } part)
            {
                related.Add(new LegacyDiagramPart(relationship.Id, relationship.Type, target.Value, part.ContentType, ReadAll(part)));
            }
        }

        return new LegacyDiagramDrawing(source.ShapeId, ReadAll(drawing), related.ToImmutable());
    }

    private static byte[] ReadAll(OpcPart part)
    {
        using Stream input = part.OpenRead();
        using var bytes = new MemoryStream();
        input.CopyTo(bytes);
        return bytes.ToArray();
    }

    private bool Write(ShapeWriteServices services, Shape shape)
    {
        if (shape is not LegacyDiagramShape frame)
        {
            return false;
        }

        // The diagrams of a page share one part, as they did where they were read.
        if (_parts is not null && !_isWhereItWasRead!(shape)
            && (frame.Drawing ?? _origins.GetValueOrDefault(frame)?.TakeAlong(frame)) is { } drawing
            && !_written.Exists(known => known.HasSamePart(drawing)))
        {
            AddPart(drawing, _parts);
            _written.Add(drawing);
        }

        if (_kept.TryGet(shape, out PreservedPayload? payload, out _))
        {
            return services.Emitter.WritePayload(services.Writer.Writer, payload);
        }

        if (frame.Drawing is not { ShapeId: var shapeId })
        {
            return false;
        }

        XmlWriter xml = services.Writer.Writer;
        xml.WriteStartElement("a", "graphicData", PptxNames.DrawingMl);
        xml.WriteAttributeString("uri", Compatibility);
        xml.WriteStartElement("com", ElementName, Compatibility);
        xml.WriteAttributeString("spid", shapeId);
        xml.WriteEndElement();
        xml.WriteEndElement();
        return true;
    }

    private void AddPart(LegacyDiagramDrawing drawing, ClonedParts parts)
    {
        PartName name = parts.AllocateNames([PartKind.VmlDrawing])[0];
        parts.Add(name, PartKind.VmlDrawing, (output, relationships) =>
        {
            output.Write(drawing.Content);
            foreach (LegacyDiagramPart part in drawing.Related)
            {
                if (part.ContentType is not { } contentType)
                {
                    _ = relationships.Add(part.Type, part.Target, TargetMode.External, part.Id);
                    continue;
                }

                string extension = Path.GetExtension(part.Target);
                bool isImage = part.Type.EndsWith("/image", StringComparison.Ordinal);
                PartName copy = parts.Add(
                    isImage ? PartKind.Image : PartKind.Unknown, contentType, extension.TrimStart('.'), part.Content, isImage ? null : part.Target[..^extension.Length]);
                _ = relationships.AddInternal(part.Type, copy, part.Id);
            }
        });
        _ = _page!.CarryRelationship(new Relationship(string.Empty, TransitionalOnlyContent.VmlDrawingRelationshipType, name.Value, TargetMode.Internal) { ResolvedTarget = name });
    }
}
