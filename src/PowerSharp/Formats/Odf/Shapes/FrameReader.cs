// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formats.Odf.Objects;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Odf.Shapes;

/// <summary>
/// Reads <c>draw:frame</c> (FR-ODP-124, FR-ODP-125): the first content that the model has decides what the frame is; a raster image next to an SVG image becomes
/// its fallback, an image next to an object its preview, and every other alternative is preserved. Controls and 3D scenes are placeholders (FR-ODP-126).
/// </summary>
internal sealed class FrameReader
{
    private readonly OdfPageContext _page;
    private readonly OdfDrawingReader _drawing;
    private readonly OdfShapeAttributes _attributes;
    private readonly DeclaredTransform? _transform;
    private readonly string? _xmlId;
    private readonly string? _drawId;

    // The position and the size one by one, for a frame that has no whole box.
    private readonly Length _x;
    private readonly Length _y;
    private readonly Length? _width;
    private readonly Length? _height;

    // Holds the attributes of the frame and what comes before the content (titles, and content that the model does not have) until the shape is known.
    private readonly VectorShape _loose = new();
    private Shape? _shape;

    // A chart that the model cannot say, which is an object unless the frame has a picture that the model can show: the shape to make, and what holds its element until that is known.
    private Func<Shape?>? _unread;
    private readonly VectorShape _unreadElement = new();
    private ImageReference? _raster;
    private ImageReference? _svg;
    private Uri? _link;

    // The elements of the frame as they are, as long as they can be written again.
    private readonly List<OdfStyleElement> _content = [];
    private (BlobId Package, string MediaType)? _document;
    private bool _isContentWhole = true;

    private FrameReader(XmlReader reader, OdfPageContext page, OdfDrawingReader drawing)
    {
        _page = page;
        _drawing = drawing;
        _attributes = ShapeCommonReader.Read(reader, page);
        _transform = ShapeCommonReader.Place(_attributes, page.Part, out bool keepTransform);
        _xmlId = OdfNamespaces.GetAttribute(reader, OdfNamespace.Xml, "id");
        _drawId = OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "id");
        if (_attributes.Box is null)
        {
            _ = ShapeCommonReader.TryReadCoordinate(reader, page.Part, "x", _attributes.Location, out _x);
            _ = ShapeCommonReader.TryReadCoordinate(reader, page.Part, "y", _attributes.Location, out _y);
            _width = ShapeCommonReader.TryReadCoordinate(reader, page.Part, "width", _attributes.Location, out Length width) ? width : null;
            _height = ShapeCommonReader.TryReadCoordinate(reader, page.Part, "height", _attributes.Location, out Length height) ? height : null;
        }

        ShapeCommonReader.Capture(reader, _loose, page, keepTransform);
    }

    /// <summary>Reads the frame.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="page">The page.</param>
    /// <param name="drawing">The reader of drawing elements.</param>
    /// <returns>The shape.</returns>
    public static OdfDrawingItem Read(XmlReader reader, OdfPageContext page, OdfDrawingReader drawing)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(drawing);
        var frame = new FrameReader(reader, page, drawing);
        OdfXmlWalk.ReadChildren(reader, frame.ReadChild);
        return frame.Complete();
    }

    /// <summary>Reads an element that the model has nothing for, as a shape that keeps its place and the whole element.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="page">The page.</param>
    /// <param name="descriptor">What to report.</param>
    /// <returns>The shape.</returns>
    public static OdfDrawingItem ReadPreserved(XmlReader reader, OdfPageContext page, DiagnosticDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        OdfShapeAttributes attributes = ShapeCommonReader.Read(reader, page);
        var shape = new VectorShape { DeclaredTransform = ShapeCommonReader.Place(attributes, page.Part, out _), Geometry = PresetGeometry.Create(PresetShape.Rectangle) };
        if (attributes.Name is { Length: > 0 } name)
        {
            shape.Name = name;
        }

        page.RegisterShape(reader, shape);
        page.Part.Document.Losses.Report(descriptor, attributes.Location, deduplicationKey: "odf.preserved:" + reader.LocalName);
        page.Part.Capture.CaptureElement(reader, shape, PreservedAnchor.PartLevel);
        return OdfDrawingReader.CreateItem(shape, attributes);
    }

    private void ReadChild(XmlReader child)
    {
        if (OdfNamespaces.Identify(child.NamespaceURI) == OdfNamespace.Draw)
        {
            switch (child.LocalName)
            {
                case "text-box" when _shape is null:
                    ReadTextBox(child);
                    return;
                case "image" when _shape is Table:
                    // The picture of a table that programs write for others shows what the table was: only a save of the same table needs it.
                    _content.Add(OdfStyleElement.Read(child, _page.Part.Scope));
                    return;
                case "image" when _shape is null or PictureShape or EmbeddedObjectShape or ChartShape && TryReadImage(child):
                    return;
                case "image" when (_shape is ChartShape or EmbeddedObjectShape || _document is not null ? _content.Count == 1 : _shape is null && _unread is not null && _content.Count == 0) && HasFile(child):
                    // LibreOffice writes the pictures of its objects as metafiles that only it can draw.
                    _content.Add(OdfStyleElement.Read(child, _page.Part.Scope));
                    return;
                case "object" or "object-ole" or "plugin" when _shape is null:
                    bool isFirst = _unread is null;
                    if (TryReadContent(child))
                    {
                        return;
                    }

                    if (isFirst && _unread is not null)
                    {
                        _page.Part.Capture.CaptureElement(child, _unreadElement, PreservedAnchor.PartLevel);
                        return;
                    }

                    break;
                case "applet" or "floating-frame":
                    _page.Part.Document.Losses.Report(
                        DiagnosticDescriptors.ControlAppletOrFloatingFramePreserved, _page.Part.Locate(child), deduplicationKey: "odf.preserved:" + child.LocalName);
                    Preserve(child);
                    return;
                default:
                    break;
            }
        }
        else if (_shape is null && OdfNamespaces.IsElement(child, OdfNamespace.Table, "table") && TryReadContent(child))
        {
            return;
        }

        _isContentWhole &= OdfNamespaces.Identify(child.NamespaceURI) != OdfNamespace.Draw || child.LocalName is not ("image" or "object" or "object-ole" or "plugin");
        if (_shape is not null)
        {
            _drawing.ReadChild(child, _shape, _page);
        }
        else if (!ShapeCommonReader.TryReadChild(child, _loose))
        {
            Preserve(child);
        }
    }

    private void Preserve(XmlReader child)
    {
        _page.Part.Capture.CaptureElement(child, _shape ?? _loose, PreservedAnchor.PartLevel);
    }

    private OdfDrawingItem Complete()
    {
        if (_shape is null && _raster is null && _svg is null && _link is null && _unread?.Invoke() is { } unread)
        {
            _ = Begin(unread);
            _content.InsertRange(0, _unreadElement.Preserved.Select(ReadElement));
        }

        Shape shape = _shape ?? Begin(new VectorShape { IsTextBox = _attributes.Placeholder is null || _attributes.IsTextBox });
        if (_unread is not null && shape is not EmbeddedObjectShape)
        {
            // The frame shows a picture instead of the object.
            _isContentWhole = false;
            foreach (PreservedPayload payload in _unreadElement.Preserved)
            {
                shape.Preserved.Add(payload);
            }
        }

        if (_raster is not null || _svg is not null || _link is not null)
        {
            var fill = new PictureFill(new Blip(_raster, _link, svgImage: _svg) { IsSvgAlone = _svg is not null && _raster is null }, mode: new StretchMode(null));
            if (shape is PictureShape picture)
            {
                picture.Fill = fill;
                if (picture is not MediaShape)
                {
                    PicturePropertiesMapper.Apply(picture, _attributes, _page);
                }
            }
            else if (shape is EmbeddedObjectShape ole)
            {
                ole.Preview = fill;
            }
            else if (shape is ChartShape chart)
            {
                ((IPreviewImageOwner)chart).PreviewImage = fill;
            }
        }
        else if (shape is MediaShape media)
        {
            media.Fill = new PictureFill(new Blip { Image = ShapeList.AddPlaceholderImage(_page.Part.Document.Presentation, media.MediaKind) }, mode: new StretchMode(null));
        }

        if (shape is MediaShape { Format: { } format })
        {
            // The style of the frame is that of a shape, but a player paints neither its fill nor its line (measured in LibreOffice 26.8).
            format.Fill = null;
            format.Line = null;
        }

        if (_isContentWhole && (shape is PictureShape or EmbeddedObjectShape or ChartShape or Table || _document is not null) && _page.Part.Document.Content is { } files && OdfSourceContent.From(_content, files) is { } content)
        {
            _page.Part.Document.SourceShapes.AddContent(shape, content with
            {
                Document = _document,
                Playback = _page.Part.Document.Playbacks is [.., var last] && ReferenceEquals(last.Frame, shape) ? last.Playback : null,
            });
        }

        _drawing.CompleteGluePoints(shape, _page);
        return OdfDrawingReader.CreateItem(shape, _attributes);
    }

    private OdfStyleElement ReadElement(PreservedPayload payload)
    {
        using XmlReader reader = OdfObjectReader.CreateReader(payload.Text!, _page.Part);
        _ = reader.MoveToContent();
        return OdfStyleElement.Read(reader, _page.Part.Scope);
    }

    private Shape Begin(Shape shape)
    {
        _shape = shape;
        shape.DeclaredTransform = _transform;
        shape.AltTextTitle = _loose.AltTextTitle;
        shape.AltText = _loose.AltText;
        foreach (PreservedPayload payload in _loose.Preserved)
        {
            shape.Preserved.Add(payload);
        }

        ShapeCommonReader.ApplyValues(shape, _attributes, _page);
        _page.RegisterShape(shape, _xmlId, _drawId, _attributes.Location);
        return shape;
    }

    private bool HasFile(XmlReader child)
    {
        return OdfNamespaces.GetAttribute(child, OdfNamespace.Xlink, "href")?.Trim() is { Length: > 0 } href && _page.Part.Document.Content?.TryGetFile(href, out _, out _) == true;
    }

    private bool TryReadContent(XmlReader child)
    {
        _page.ContentElement = null;
        _page.ContentDocument = null;
        _page.UnreadObject = null;
        if (_page.Part.Document.FrameContentReader?.Invoke(child, _page, _attributes) is not { } shape)
        {
            _unread ??= _page.UnreadObject;
            return false;
        }

        _ = Begin(shape);
        if (_page.ContentElement is { } element)
        {
            _content.Add(element);
            _document = _page.ContentDocument;
        }
        else if (shape is not Table)
        {
            _isContentWhole = false;
        }

        if (shape is Table { DeclaredTransform: null } table)
        {
            table.DeclaredTransform = PlaceGrowing(Sum(table.Columns.Select(static column => column.Width)), Sum(table.Rows.Select(static row => row.Height)));
        }

        return true;
    }

    private bool TryReadImage(XmlReader child)
    {
        string? href = OdfNamespaces.GetAttribute(child, OdfNamespace.Xlink, "href")?.Trim();
        if (string.IsNullOrEmpty(href))
        {
            return false;
        }

        ImageReference? image = _page.Part.Document.ImageLookup?.Invoke(href);
        if (image is { } found)
        {
            bool svg = found.ContentType is { } type && type.StartsWith("image/svg", StringComparison.OrdinalIgnoreCase);
            if (svg ? _svg is not null : _raster is not null || _link is not null)
            {
                return false;
            }

            if (svg)
            {
                _svg = found;
            }
            else
            {
                _raster = found;
            }
        }
        else if (OdfDocumentContent.GetExternalTarget(_page.Part.Document.Content, href) is { } link && _raster is null && _link is null)
        {
            // An image outside the document is a linked picture; nothing is fetched.
            _link = link;
        }
        else
        {
            if (_page.Part.Document.Images?.IsUndecoded(href) != true)
            {
                _page.Part.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, _page.Part.Locate(child), deduplicationKey: "odf.image:" + href);
            }

            return false;
        }

        Shape shape = _shape ?? Begin(new PictureShape());
        OdfStyleElement head = OdfSourceContent.Head(child);
        var paragraphs = new List<OdfStyleElement>();
        OdfXmlWalk.ReadChildren(child, content =>
        {
            // LibreOffice writes an empty paragraph into every image.
            if (OdfTextReader.IsTextContent(content) && content.IsEmptyElement)
            {
                paragraphs.Add(OdfStyleElement.Read(content, _page.Part.Scope));
            }
            else
            {
                _isContentWhole = false;
                _page.Part.Capture.CaptureElement(content, shape, PreservedAnchor.PartLevel);
            }
        });
        _content.Add(OdfSourceContent.With(head, paragraphs));
        return true;
    }

    private void ReadTextBox(XmlReader child)
    {
        OdfPartContext part = _page.Part;
        DiagnosticLocation? location = part.Locate(child);
        Length? minHeight = ReadLimit(child, "min-height", location);
        Length? minWidth = ReadLimit(child, "min-width", location);
        bool limited = minHeight is not null || minWidth is not null || ReadLimit(child, "max-height", location) is not null || ReadLimit(child, "max-width", location) is not null;
        if (OdfNamespaces.GetAttribute(child, OdfNamespace.Draw, "chain-next-name") is { Length: > 0 })
        {
            part.Document.Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.textbox.chain");
        }

        var shape = new VectorShape { IsTextBox = _attributes.Placeholder is null || _attributes.IsTextBox };
        _ = Begin(shape);
        if (shape.DeclaredTransform is null)
        {
            // A frame that grows with its text has no height of its own, only the least one.
            shape.DeclaredTransform = PlaceGrowing(minWidth, minHeight);
        }

        if (OdfNamespaces.GetAttribute(child, OdfNamespace.Draw, "corner-radius") is { } radius)
        {
            shape.Geometry = BasicShapeReader.Rectangle(radius, part, _attributes, shape.DeclaredTransform?.Extent ?? default);
        }

        _ = part.Capture.CaptureAttributes(child, shape, static r => IsTextBoxMapped(r));
        OdfTextBodyBuilder builder = OdfDrawingReader.BeginText(_attributes, _page, _drawing);
        OdfPartContext.ReadTextChildren(child, builder);
        TextBody body = builder.Complete();
        ShapeFormatMapper.ApplyText(body, shape, _attributes, _page);
        if (limited && body.Properties.Autofit is null)
        {
            body.Properties.Autofit = new Autofit.Shape();
        }

        ((ITextBodyOwner)shape).SetTextBody(body);
    }

    private static Length Sum(IEnumerable<Length> sizes)
    {
        return sizes.Aggregate(Length.Zero, static (sum, size) => sum + size);
    }

    private DeclaredTransform? PlaceGrowing(Length? minWidth, Length? minHeight)
    {
        return (_width ?? minWidth) is { } w && (_height ?? minHeight) is { } h && w >= Length.Zero && h >= Length.Zero
            ? ShapeCommonReader.Place(_attributes with { Box = new Rect2D(_x, _y, w, h) }, _page.Part, out _)
            : null;
    }

    private Length? ReadLimit(XmlReader reader, string localName, DiagnosticLocation? location)
    {
        string? text = OdfNamespaces.GetAttribute(reader, OdfNamespace.Fo, localName);

        // A percentage is relative to the page and none of the limits of the model.
        return text is not null && !text.TrimEnd().EndsWith('%')
            && OdfLength.TryRead(text, _page.Part.Scope, "fo:" + localName, location, out Length value) && value.IsCoordinate && value >= Length.Zero ? value : null;
    }

    private static bool IsTextBoxMapped(XmlReader reader)
    {
        return OdfNamespaces.Identify(reader.NamespaceURI) switch
        {
            OdfNamespace.Fo => reader.LocalName == "min-height",
            OdfNamespace.Draw => reader.LocalName == "corner-radius",
            _ => false,
        };
    }
}
