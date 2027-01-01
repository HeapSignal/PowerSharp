// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Equations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formatting;
using PowerSharp.Loading;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>What the shapes of one page are written against.</summary>
internal sealed class OdfShapeTarget
{
    /// <summary>Gets the resolver of the theme of the page.</summary>
    public required OdfThemeResolver Theme { get; init; }

    /// <summary>Gets the styles of the master page, which placeholders refer to.</summary>
    public required OutlineStyleSet TextStyles { get; init; }

    /// <summary>Gets the list styles that a style of the master page was made from: what a placeholder with that style need not say again.</summary>
    public Func<OutlineStyleRole, IReadOnlyList<ListStyle>>? Provided { get; init; }

    /// <summary>Gets a value indicating whether the page is a notes page or the notes part of a master page.</summary>
    public bool IsNotes { get; init; }

    /// <summary>Gets a value indicating whether the page is a master page, whose footer and header are fields and not text.</summary>
    public bool IsTemplate { get; init; }

    /// <summary>Gets what writes the attributes that every shape of the page has, or <see langword="null"/>.</summary>
    public Action<XmlWriter>? WriteAttributes { get; init; }

    /// <summary>Gets the number of the page that a slide image shows, from 1, or <see langword="null"/>.</summary>
    public int? PageNumber { get; init; }

    /// <summary>
    /// Gets or sets the place of the next shape on its page, or <see langword="null"/> when the shapes are written in their order. It becomes <c>ps:order</c> with round-trip
    /// markers and is then <see langword="null"/>.
    /// </summary>
    public int? Order { get; set; }

    /// <summary>Gets the identifiers of the shapes that something else on the page refers to.</summary>
    public required OdfShapeIds Ids { get; init; }

    /// <summary>Gets the identifier of a paragraph that an animation refers to, or <see langword="null"/>.</summary>
    public Func<Paragraph, string?>? ParagraphId { get; init; }
}

/// <summary>Gives the shapes that connectors and animations refer to an identifier.</summary>
/// <param name="find">Gives the identifier that a shape has already, or <see langword="null"/>.</param>
internal sealed class OdfShapeIds(Func<ModelNode, string?>? find = null)
{
    private readonly Dictionary<Shape, string> _ids = new(ReferenceEqualityComparer.Instance);
    private readonly StrongBox<int> _count = new();

    private OdfShapeIds(Func<ModelNode, string?>? find, StrongBox<int> count)
        : this(find)
    {
        _count = count;
    }

    /// <summary>
    /// Makes the identifiers of a page that repeats shapes of another page, as each master page repeats the shapes of its master: the same shape gets another identifier there,
    /// because an identifier must be unique in its file.
    /// </summary>
    /// <returns>Identifiers that differ from those of this object.</returns>
    public OdfShapeIds ForPage()
    {
        return new OdfShapeIds(find, _count);
    }

    /// <summary>Gives the targets of the connectors of a page identifiers. This must be done before the first shape of the page is written.</summary>
    /// <param name="shapes">The shapes of the page.</param>
    /// <param name="isWritten">Whether the page has a shape, or <see langword="null"/> when it has all of them.</param>
    public void AddTargets(IEnumerable<Shape> shapes, Func<Shape, bool>? isWritten = null)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        foreach (Shape shape in shapes)
        {
            if (shape is Connector connector)
            {
                Add(connector, connector.Start, isWritten);
                Add(connector, connector.End, isWritten);
            }
        }
    }

    /// <summary>Gets the identifier of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The identifier, or <see langword="null"/> when nothing refers to the shape.</returns>
    public string? Find(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return find?.Invoke(shape) ?? _ids.GetValueOrDefault(shape);
    }

    private void Add(Connector connector, ConnectionEnd? end, Func<Shape, bool>? isWritten)
    {
        if (end is { } glue && ConnectionResolver.FindTarget(connector, glue) is { } target && Find(target) is null && isWritten?.Invoke(target) != false)
        {
            _count.Value++;
            _ids.Add(target, "shape" + _count.Value.ToString(CultureInfo.InvariantCulture));
        }
    }
}

/// <summary>What the shapes of all parts of a save share.</summary>
/// <param name="Presentation">The presentation.</param>
/// <param name="Options">The options of the save.</param>
/// <param name="Profile">What the target may contain.</param>
/// <param name="Graphics">Writes fills, lines and effects, and collects the gradients, markers and dashes that they name.</param>
/// <param name="Media">Writes the files of pictures, media and objects.</param>
/// <param name="Losses">Receives what cannot be written as it is.</param>
/// <param name="Scope">The operation.</param>
internal sealed record OdfShapeServices(
    Presentation Presentation,
    OdpSaveOptions Options,
    OdfTargetProfile Profile,
    OdfGraphicStyleWriter Graphics,
    OdfMediaWriter Media,
    OdfSaveLosses Losses,
    OperationScope Scope)
{
    /// <summary>Gets the name of the page of a slide, for the links to it.</summary>
    public Func<Slide, string?>? SlideName { get; init; }

    /// <summary>Gets the data styles of the dates and times in the part of the shapes.</summary>
    public OdfDateStyleTable DateStyles { get; init; } = new();

    /// <summary>Gets a value indicating whether nothing has changed since the presentation was loaded from an ODF file.</summary>
    public bool IsUntouched { get; init; }

    /// <summary>Gets what gives the shapes of the file that was read the styles that they had, or <see langword="null"/>.</summary>
    public OdfStyleKeeper? Keeper { get; init; }

    /// <summary>Gets what writes the charts, or <see langword="null"/> when they are written as their pictures.</summary>
    public OdfChartWriter? Charts { get; init; }

    /// <summary>Gets what lays out the diagrams whose drawing is missing or out of date, or <see langword="null"/>.</summary>
    public ISmartArtLayoutService? SmartArt { get; init; }

    /// <summary>Gets what draws ink that the file has no picture of, or <see langword="null"/>.</summary>
    public IInkSnapshotService? Ink { get; init; }
}

/// <summary>
/// Writes the shapes of a page (spec 23 FR-ODP-377 to FR-ODP-379, FR-ODP-382 to FR-ODP-386, FR-ODP-405, FR-ODP-414, FR-ODP-442, FR-ODP-444): the elements of the
/// drawing namespace with their geometry, their automatic styles, their text and their files.
/// </summary>
/// <remarks>
/// <para>
/// <b>Elements.</b> An auto shape is a <c>draw:custom-shape</c>, a text box a <c>draw:frame</c> with a <c>draw:text-box</c>, a connector a <c>draw:connector</c> or a
/// <c>draw:line</c>, a picture, a table, media and an object a <c>draw:frame</c> with their content, a group a <c>draw:g</c>. A placeholder is a frame with its
/// presentation class. A SmartArt diagram is the group of its drawing shapes. What ODF has no form for is its preview picture, and is left out when it has none; both
/// are reported. Ink is the picture that the file has of it, or one that the save-time service draws.
/// </para>
/// <para>
/// <b>Look.</b> The style of a shape states all of its effective fill, line, effects and text area, so it depends neither on the theme nor on the defaults of the
/// program that opens the file.
/// </para>
/// <para>
/// <b>Place.</b> Positions are those on the slide: a <c>draw:g</c> has no transform of its own. A turned shape has no <c>svg:x</c> and <c>svg:y</c> but a
/// <c>draw:transform</c> with the turn about the origin and the move after it.
/// </para>
/// <para>One writer belongs to one part (its automatic styles) of one save and is not thread-safe.</para>
/// </remarks>
internal sealed class OdfShapeWriter
{
    private const string FrameFeature = "graphicFrame.";
    private const double DecibelPerTen = 20.0;

    private readonly OdfShapeServices _services;
    private readonly AutomaticStyleTable _styles;
    private readonly OdfTextWriter _text;
    private (Shape? Shape, OutlineStyleSet? Page, OdfKeptLook? Look) _lastKept;
    private readonly OutlineStyleWriter _outline;
    private readonly Dictionary<OdfThemeResolver, OdfTableWriter> _tables = new(ReferenceEqualityComparer.Instance);
    private readonly Func<OdfThemeResolver, OdfTableWriter> _createTable;

    /// <summary>Initializes a writer for one part.</summary>
    /// <param name="services">What the parts share.</param>
    /// <param name="styles">The automatic styles of the part.</param>
    /// <param name="text">The writer of text of the part.</param>
    /// <param name="outline">The writer that <paramref name="text"/> resolves its properties with; its theme follows the page.</param>
    /// <param name="createTable">Makes the writer of the tables of a theme.</param>
    public OdfShapeWriter(OdfShapeServices services, AutomaticStyleTable styles, OdfTextWriter text, OutlineStyleWriter outline, Func<OdfThemeResolver, OdfTableWriter> createTable)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(outline);
        ArgumentNullException.ThrowIfNull(createTable);
        _services = services;
        _styles = styles;
        _text = text;
        _outline = outline;
        _createTable = createTable;
    }

    /// <summary>Gets a value indicating whether a shape was written that is hidden, which needs <see cref="MasterPageWriter.HiddenLayer"/>.</summary>
    public bool HasHidden { get; private set; }

    /// <summary>Tells whether a placeholder is written as a flag of the page and a declaration, not as a frame (spec 23 FR-ODP-084).</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> for the date, the footer, the header and the slide number.</returns>
    public static bool IsDeclared(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.Placeholder?.Type is PlaceholderRole.DateTime or PlaceholderRole.Footer or PlaceholderRole.Header or PlaceholderRole.SlideNumber;
    }

    /// <summary>Writes a shape.</summary>
    /// <param name="xml">The writer, inside the page or the group.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="target">What it is written against.</param>
    public void Write(XmlWriter xml, Shape shape, OdfShapeTarget target)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(target);
        _services.Scope.Cancellation.ThrowIfCancellationRequested();
        ModelNode? before = _services.Losses.Enter(shape);
        OdfThemeResolver theme = _outline.Theme;
        _outline.Theme = target.Theme;
        try
        {
            ReportUnwritten(shape);
            ShapePlacement frame = FrameOf(shape);
            switch (shape)
            {
                case ShapeGroup group:
                    WriteGroup(xml, group, target);
                    break;
                case Connector connector:
                    WriteConnector(xml, connector, frame, target);
                    break;
                case PictureShape picture:
                    WritePicture(xml, picture, frame, target);
                    break;
                case VectorShape auto:
                    WriteAutoShape(xml, auto, frame, target);
                    break;
                case Table table:
                    WriteTable(xml, table, frame, target);
                    break;
                case DiagramShape diagram:
                    WriteDiagram(xml, diagram, target);
                    break;
                case EmbeddedObjectShape ole:
                    WriteObject(xml, ole, frame, target);
                    break;
                case ChartShape chart:
                    WriteChart(xml, chart, frame, target);
                    break;
                case InkShape or InkActionsShape:
                    WriteInk(xml, shape, frame, target);
                    break;
                case SummaryZoomShape zoom:
                    WriteSummaryZoom(xml, zoom, frame, target);
                    break;
                case LegacyDiagramShape diagram when diagram.BuildPreviewGroup(isSaved: true) is ({ } group, var isIncomplete):
                    _services.Losses.Report(
                        DiagnosticDescriptors.GraphicFrameWrittenAsPicture, ConversionLossKind.Flattened, isIncomplete ? LossSeverity.DataLoss : LossSeverity.Major, FrameFeature + shape.Kind, "written as a group of its shapes");
                    WriteGroup(xml, group, target, diagram);
                    break;
                default:
                    WritePreview(xml, shape, frame, target, DiagnosticDescriptors.GraphicFrameWrittenAsPicture, FrameFeature + shape.Kind);
                    break;
            }
        }
        finally
        {
            _outline.Theme = theme;
            _services.Losses.Leave(before);
        }
    }

    /// <summary>Writes the picture of a frame that ODF has no form for, or nothing when it has none.</summary>
    /// <param name="xml">The writer.</param>
    /// <param name="shape">The frame.</param>
    /// <param name="frame">Its place.</param>
    /// <param name="target">What it is written against.</param>
    /// <param name="descriptor">The diagnostic of the loss.</param>
    /// <param name="feature">The feature that is lost.</param>
    private void WritePreview(XmlWriter xml, Shape shape, ShapePlacement frame, OdfShapeTarget target, DiagnosticDescriptor descriptor, string feature)
    {
        if (shape is ChartShape chart && _services.Charts?.Draw(chart) is { } drawn)
        {
            _services.Losses.Report(descriptor, ConversionLossKind.Rasterized, LossSeverity.Major, feature, "written as a picture");
            WritePictureFrame(xml, shape, new PictureFill(new Blip()), drawn, frame, target);
            return;
        }

        WriteFramePicture(xml, shape, FallbackPictureReader.FindStored(shape), frame, target, descriptor, feature);
    }

    private void WriteInk(XmlWriter xml, Shape ink, ShapePlacement frame, OdfShapeTarget target)
    {
        FramePicture? picture = InkPictures.Find(ink, _services.Ink, _services.Scope.Cancellation);
        WriteFramePicture(xml, ink, picture, frame, target, DiagnosticDescriptors.GraphicFrameWrittenAsPicture, FrameFeature + ink.Kind);
    }

    // The pictures of the sections as they are in a PPT file; the picture of the file when there are none.
    private void WriteSummaryZoom(XmlWriter xml, SummaryZoomShape zoom, ShapePlacement frame, OdfShapeTarget target)
    {
        string feature = FrameFeature + zoom.Kind;
        (ShapeGroup group, int missing) = SummaryZoomPictures.Build(zoom);
        if (group.Shapes.Count == 0 || _services.Presentation.Slides.Count == 0)
        {
            WriteFramePicture(xml, zoom, FallbackPictureReader.Read(zoom), frame, target, DiagnosticDescriptors.GraphicFrameWrittenAsPicture, feature);
            return;
        }

        _services.Losses.Report(DiagnosticDescriptors.GraphicFrameWrittenAsPicture, ConversionLossKind.Rasterized, LossSeverity.Major, feature, "written as its preview pictures");
        if (missing > 0)
        {
            _services.Losses.Report(DiagnosticDescriptors.GraphicFrameWrittenAsPicture, ConversionLossKind.Dropped, LossSeverity.DataLoss, feature + ".item", "omitted: there is no picture of it");
        }

        WriteStandingGroup(xml, zoom, group, target);
    }

    // Writes the picture and says so, or says that the frame is left out.
    private void WriteFramePicture(XmlWriter xml, Shape shape, FramePicture? picture, ShapePlacement frame, OdfShapeTarget target, DiagnosticDescriptor descriptor, string feature)
    {
        PictureFill fill = picture?.Fill ?? new PictureFill(new Blip());
        IBlobSource? source = picture is null ? null : picture.Fill is null ? new OdfMediaWriter.BytesSource(picture.Data.ToArray()) : FindSource(fill);
        if (source is null && picture?.Source == FramePictureSource.Preview)
        {
            // A preview that is only linked has no bytes to write.
            picture = FallbackPictureReader.Read(shape);
            fill = picture?.Fill ?? new PictureFill(new Blip());
            source = picture is null ? null : picture.Fill is null ? new OdfMediaWriter.BytesSource(picture.Data.ToArray()) : FindSource(fill);
        }

        if (source is null && (fill.Blip.SvgPicture ?? fill.Blip.Image) is not null)
        {
            // The picture cannot be read, which is reported; the frame keeps its place.
            _services.Losses.Report(descriptor, ConversionLossKind.Dropped, LossSeverity.DataLoss, feature, "written as an empty frame: its picture cannot be read");
            WritePictureFrame(xml, shape, fill, null, picture!.GetFrame(frame), target);
            return;
        }

        if (source is null)
        {
            _services.Losses.Report(descriptor, ConversionLossKind.Dropped, LossSeverity.DataLoss, feature, "omitted: there is no picture of it");
            return;
        }

        _services.Losses.Report(descriptor, ConversionLossKind.Rasterized, LossSeverity.Major, feature, picture!.Action);
        WritePictureFrame(xml, shape, fill, source, picture.GetFrame(frame), target);
    }

    /// <summary>Writes the picture of a control, which ODF has no form for, or nothing when it has none.</summary>
    /// <param name="xml">The writer.</param>
    /// <param name="control">The control.</param>
    public void WriteControl(XmlWriter xml, ActiveXControl control)
    {
        const string Feature = FrameFeature + "Control";
        ArgumentNullException.ThrowIfNull(control);
        ModelNode? before = _services.Losses.Enter(control);
        IBlobSource? source = control.Fallback is { } fill ? FindSource(fill) : null;
        bool isUnreadable = source is null && control.Fallback is { Blip: var blip } && (blip.Link is null || (blip.SvgPicture ?? blip.Image) is not null);
        if (source is not null || isUnreadable)
        {
            if (isUnreadable)
            {
                _services.Losses.ReportUnreadable("picture");
            }

            _services.Losses.Report(DiagnosticDescriptors.GraphicFrameWrittenAsPicture, ConversionLossKind.Rasterized, LossSeverity.Major, Feature, "written as a picture");
            Start(xml, "frame");
            if (control.Name.Length > 0)
            {
                Attribute(xml, OdfNamespace.Draw, "name", XmlSafe(control.Name));
            }

            WritePlace(xml, control.Frame);
            if (source is not null)
            {
                _services.Media.WritePicture(xml, new OdfPictureSource(source, null));
            }

            xml.WriteEndElement();
        }
        else
        {
            _services.Losses.Report(DiagnosticDescriptors.GraphicFrameWrittenAsPicture, ConversionLossKind.Dropped, LossSeverity.DataLoss, Feature, "omitted: there is no picture of it");
        }

        _services.Losses.Leave(before);
    }

    private static ShapePlacement FrameOf(Shape shape)
    {
        return shape.ContainingGroup is null ? shape.GetEffectiveFrame().Value : ShapePose.Of(shape).ToFrameIn(null);
    }

    private static void Start(XmlWriter xml, string localName)
    {
        MasterPageWriter.Start(xml, OdfNamespace.Draw, localName);
    }

    private static void Attribute(XmlWriter xml, OdfNamespace ns, string localName, string value)
    {
        MasterPageWriter.Attribute(xml, ns, localName, value);
    }

    private static string XmlSafe(string text)
    {
        return Slides.OdfPageText.Clean(text);
    }

    // What the shape has and no element or attribute of ODF can say.
    private void ReportUnwritten(Shape shape)
    {
        OdfTargetProfile profile = _services.Profile;
        if (shape.ClickAction is { Tooltip.Length: > 0 })
        {
            profile.Omit(OdfTargetProfile.OmissionCode, "action.tooltip");
        }

        if (shape.IsDecorative && profile is { Version: < OdfVersion.Odf14, WritesLibreOfficeExtensions: false })
        {
            profile.Omit(OdfTargetProfile.OmissionCode, "shape.decorative");
        }

        if (shape.GrayscaleMode is not null)
        {
            profile.Omit(OdfTargetProfile.OmissionCode, "shape.blackWhiteMode");
        }

        // Every placeholder of a template is locked against grouping, which a presentation object of ODF is by itself.
        ShapeLockFlags implied = shape.Placeholder?.Type switch
        {
            null => ShapeLockFlags.None,
            PlaceholderRole.SlideImage => ShapeLockFlags.Grouping | ShapeLockFlags.Rotate | ShapeLockFlags.AspectRatio,
            _ => ShapeLockFlags.Grouping,
        };
        if ((shape.Locks & ~(implied | ShapeLockFlags.Move | ShapeLockFlags.Resize | ShapeLockFlags.EditText)) != ShapeLockFlags.None && shape is not (Table or GraphicShape or PictureShape))
        {
            profile.Omit(OdfTargetProfile.OmissionCode, "shape.locks");
        }
    }

    // ---- What all elements have ----

    private void WriteCommon(XmlWriter xml, Shape shape, OdfShapeTarget target, string? style, bool isPresentation = false, Shape? origin = null)
    {
        OdfKeptLook? kept = origin is null ? KeptOf(shape, target) : null;
        if (kept is not null)
        {
            style = kept.StyleName;
            isPresentation = kept.IsPresentation;
        }

        if (style is not null)
        {
            Attribute(xml, isPresentation ? OdfNamespace.Presentation : OdfNamespace.Draw, "style-name", style);
        }

        if (kept?.TextStyleName is { } textStyle)
        {
            Attribute(xml, OdfNamespace.Draw, "text-style-name", textStyle);
        }

        if (target.Ids.Find(origin ?? shape) is { } id)
        {
            xml.WriteAttributeString("xml", "id", null, id);
            Attribute(xml, OdfNamespace.Draw, "id", id);
        }

        OdfSourceShapes? source = _services.Presentation.OdfSource?.Shapes;
        if (shape.Name is { Length: > 0 } name && source?.HasMadeUpName(shape) != true)
        {
            Attribute(xml, OdfNamespace.Draw, "name", XmlSafe(name));
        }
        else if (shape is { Placeholder: not null, Name.Length: 0 } && !_services.Profile.WritesRoundTripMarkers)
        {
            // A reader makes a name of the kind of the placeholder, unless a marker says that it has none.
            _services.Profile.Omit(OdfTargetProfile.OmissionCode, "placeholder.name");
        }

        if (shape.IsHidden && source?.IsHiddenByClass(shape) != true)
        {
            HasHidden = true;
            Attribute(xml, OdfNamespace.Draw, "layer", MasterPageWriter.HiddenLayer);
        }
        else if (target.WriteAttributes is not null && source?.IsUnchanged(shape) != true)
        {
            target.WriteAttributes(xml);
        }
        else if (source?.FindLayer(shape) is { } layer && layer != MasterPageWriter.HiddenLayer)
        {
            Attribute(xml, OdfNamespace.Draw, "layer", XmlSafe(layer));
        }

        if (_services.Profile.WritesRoundTripMarkers && shape.HasId && shape.Id != 0)
        {
            Attribute(xml, OdfNamespace.PowerSharp, "shape-id", shape.Id.ToString(CultureInfo.InvariantCulture));
        }

        if (_services.Profile.WritesRoundTripMarkers)
        {
            if (shape.Name.Length == 0 && origin is null)
            {
                Attribute(xml, OdfNamespace.PowerSharp, "unnamed", "true");
            }

            if (shape is VectorShape { IsTextBox: true, Placeholder: not null })
            {
                Attribute(xml, OdfNamespace.PowerSharp, "text-box", "true");
            }

            if (shape.Placeholder is { } placeholder)
            {
                Attribute(xml, OdfNamespace.PowerSharp, "placeholder", XmlSafe(PlaceholderMarker.Format(placeholder)));
            }

            if (target.Order is { } order)
            {
                Attribute(xml, OdfNamespace.PowerSharp, "order", order.ToString(CultureInfo.InvariantCulture));
                target.Order = null;
            }
        }

        if (origin is null && source?.IsUnchanged(shape) == true)
        {
            OdfPreservedWriter.WriteRelativeSize(xml, shape);
        }

        OdfPreservedWriter.WriteAttributes(xml, shape);
    }

    private static void WritePlace(XmlWriter xml, ShapePlacement frame)
    {
        Attribute(xml, OdfNamespace.Svg, "width", OdfLength.Format(frame.Width));
        Attribute(xml, OdfNamespace.Svg, "height", OdfLength.Format(frame.Height));
        if (frame.Rotation == Angle.Zero)
        {
            Attribute(xml, OdfNamespace.Svg, "x", OdfLength.Format(frame.X));
            Attribute(xml, OdfNamespace.Svg, "y", OdfLength.Format(frame.Y));
            return;
        }

        // The upper left corner after a clockwise turn about the center.
        double angle = frame.Rotation.Degrees * Math.PI / 180.0;
        double halfWidth = frame.Width.Emu / 2.0;
        double halfHeight = frame.Height.Emu / 2.0;
        (double sin, double cos) = DeterministicMath.SinCos(angle);
        double x = frame.X.Emu + halfWidth - ((halfWidth * cos) - (halfHeight * sin));
        double y = frame.Y.Emu + halfHeight - ((halfWidth * sin) + (halfHeight * cos));
        Attribute(
            xml,
            OdfNamespace.Draw,
            "transform",
            "rotate (" + OdfAngle.FormatRadians(Counterclockwise(frame.Rotation)) + ") translate (" + OdfLength.Format(ToLength(x)) + " " + OdfLength.Format(ToLength(y)) + ")");
    }

    // ODF turns counterclockwise; the angle is between minus and plus a half turn.
    private static Angle Counterclockwise(Angle rotation)
    {
        Angle turned = rotation.Normalize();
        int half = Angle.FromDegrees(180).Units;
        return new Angle(turned.Units > half ? (2 * half) - turned.Units : -turned.Units);
    }

    private static Length ToLength(double emu)
    {
        return new Length((long)Math.Round(emu, MidpointRounding.AwayFromZero));
    }

    private static void WriteDescription(XmlWriter xml, Shape shape)
    {
        WriteText(xml, "title", shape.AltTextTitle);
        WriteText(xml, "desc", shape.AltText);

        static void WriteText(XmlWriter xml, string localName, string? text)
        {
            if (!string.IsNullOrEmpty(text))
            {
                MasterPageWriter.Start(xml, OdfNamespace.Svg, localName);
                xml.WriteString(XmlSafe(text));
                xml.WriteEndElement();
            }
        }
    }

    private void WriteListeners(XmlWriter xml, Shape shape)
    {
        _ = _text.WriteActions(xml, shape.ClickAction, shape.HoverAction, new OdfTextContext { SlideName = _services.SlideName, SoundPath = _services.Media.AddSound }, OdfPreservedWriter.FindListeners(shape));
    }

    private void WriteKept(XmlWriter xml, Shape shape, bool hasContent = false)
    {
        if (shape.HasPreserved)
        {
            OdfPreservedWriter.WriteElements(xml, shape, _services.Profile, _services.Scope, hasContent);
        }
    }

    private void WriteFrameEnd(XmlWriter xml, Shape shape, bool hasContent = false)
    {
        WriteListeners(xml, shape);
        WriteDescription(xml, shape);
        WriteKept(xml, shape, hasContent);
        xml.WriteEndElement();
    }

    // Writes the pictures, the medium or the object of a frame of the file that has not changed.
    private bool TryWriteContent(XmlWriter xml, Shape shape, string mediaType = "", IReadOnlyList<OdfObjectFile>? files = null)
    {
        if (_services.Presentation.OdfSource?.Shapes.FindContent(shape) is not { } content)
        {
            return false;
        }

        // How a medium plays is part of the timing of the slide, not of the shape.
        if (shape is MediaShape { Playback: var plays } && content.Playback is { } played && (plays.Loop != played.Loop || plays.Volume != played.Volume))
        {
            return false;
        }

        if (content.Document is { } original)
        {
            if (!OdfEmbeddedDocument.TryRead(_services.Presentation.Blobs.Get(original.Package), original.MediaType, _services.Scope, out OdfEmbeddedDocument? document))
            {
                return false;
            }

            mediaType = document.MediaType;
            files = document.Files;
        }

        _services.Media.WriteContent(xml, content, _services.Presentation.Blobs.Get, _services.Profile.IsFlat, mediaType, files);
        return true;
    }

    private void DropFlip(ShapePlacement frame)
    {
        if (frame.FlipHorizontal || frame.FlipVertical)
        {
            _services.Losses.Report(DiagnosticDescriptors.FlipDropped);
        }
    }

    // ---- Styles ----

    // The styles and the lists of the file for a shape that has not changed.
    private OdfKeptLook? KeptOf(Shape shape, OdfShapeTarget target)
    {
        OutlineStyleSet? page = target is { IsNotes: true, IsTemplate: true } ? target.TextStyles : null;
        if (!ReferenceEquals(_lastKept.Shape, shape) || !ReferenceEquals(_lastKept.Page, page))
        {
            TextBody? text = (shape as VectorShape)?.TextBody;

            // A text in the place of a footer shows on every slide, and a slide that was changed may declare another one.
            bool isFixed = !_services.IsUntouched && text is not null && HasText(text) && target.IsTemplate && shape.Placeholder?.Type is PlaceholderRole.Footer or PlaceholderRole.Header && !IsField(text);
            _lastKept = (shape, page, !isFixed && _services.Keeper is { } keeper ? keeper.Find(shape, page) : null);
        }

        return _lastKept.Look;
    }

    private List<AutomaticStyleProperty> CreateStyle(Shape shape, ShapePlacement frame, OdfShapeTarget target, bool hasFill = true)
    {
        var properties = new List<AutomaticStyleProperty>();
        if (KeptOf(shape, target) is not null)
        {
            return properties;
        }

        EffectiveShapeFormat format = shape.GetEffectiveFormat();
        OdfGraphicStyleWriter graphics = _services.Graphics;
        if (LettersOf(shape) is { } letters)
        {
            // The letters of a fontwork have the fill, the line and the shadow of the shape.
            graphics.AddFill(properties, letters.Fill, target.Theme, frame.Extent);
            graphics.AddLine(properties, LineOf(letters.Outline, format.Line), target.Theme);
            graphics.AddEffects(properties, letters.Effects, target.Theme);
            AddProtection(properties, shape);
            AddDecorative(properties, shape);
            return properties;
        }

        if (hasFill)
        {
            graphics.AddFill(properties, FillOf(shape, format), target.Theme, frame.Extent);
        }

        graphics.AddLine(properties, format.Line, target.Theme);
        graphics.AddEffects(properties, format.Effects.Value, target.Theme);
        if (format.Scene3D.Value is not null || format.Shape3D.Value is not null)
        {
            _services.Losses.Report(DiagnosticDescriptors.EffectDroppedOrApproximated, "effect.threeD");
        }

        if (format.Line.IsVisible && format.Line.Sketch.Value is not null)
        {
            _services.Losses.Report(DiagnosticDescriptors.LineApproximated2, "line.sketch");
        }

        AddProtection(properties, shape);
        AddDecorative(properties, shape);
        return properties;
    }

    // The format of the first run of a WordArt, or null for a shape that is not written as a fontwork.
    private static EffectiveRunProperties? LettersOf(Shape shape)
    {
        return shape is VectorShape { TextBody: { } body } && IsFontwork(body) ? body.Paragraphs.SelectMany(static paragraph => paragraph.Runs).FirstOrDefault()?.GetEffective() : null;
    }

    private static bool IsFontwork(TextBody body)
    {
        return body.GetEffective() is { Warp: { } warp, FromWordArt: true } && warp.Preset != TextWarpPreset.NoShape && HasText(body);
    }

    private static EffectiveLine LineOf(LineProperties? outline, EffectiveLine line)
    {
        return line with
        {
            IsVisible = outline?.Fill is not (null or NoFill),
            Width = Of(outline?.Width ?? LineDefaults.Width),
            Cap = Of(outline?.Cap ?? LineCap.Flat),
            Compound = Of(outline?.Compound ?? CompoundLine.Single),
            Alignment = Of(outline?.Alignment ?? PenAlignment.Center),
            Fill = Of(outline?.Fill ?? Fill.None),
            Dash = Of(outline?.Dash ?? LineDash.Solid),
            Join = Of(outline?.Join ?? LineJoin.Round),
            Sketch = Of(outline?.Sketch),
        };

        static EffectiveValue<T> Of<T>(T value)
        {
            return new EffectiveValue<T>(value, SourceLevel.Declared, null);
        }
    }

    private Fill FillOf(Shape shape, EffectiveShapeFormat format)
    {
        if (shape is VectorShape && format.Fill.Source == SourceLevel.Background)
        {
            _services.Losses.Report(DiagnosticDescriptors.GradientApproximatedOnSave, "fill.slideBackground");
        }

        return format.Fill.Value;
    }

    // ODF 1.4 has the mark as a property of the style (OFFICE-4142). LibreOffice writes and reads its own name for it, in files of ODF 1.4 too.
    private void AddDecorative(List<AutomaticStyleProperty> properties, Shape shape)
    {
        const string Decorative = "decorative";
        if (!shape.IsDecorative)
        {
            return;
        }

        if (_services.Profile.Version >= OdfVersion.Odf14)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, Decorative, "true"));
        }

        if (_services.Profile.WritesLibreOfficeExtensions)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Loext, Decorative, "true"));
        }
    }

    private static void AddProtection(List<AutomaticStyleProperty> properties, Shape shape)
    {
        var parts = new List<string>(3);
        ShapeLockFlags locks = shape.Locks;
        if ((locks & ShapeLockFlags.EditText) != 0)
        {
            parts.Add("content");
        }

        if ((locks & ShapeLockFlags.Move) != 0)
        {
            parts.Add("position");
        }

        if ((locks & ShapeLockFlags.Resize) != 0)
        {
            parts.Add("size");
        }

        if (parts.Count > 0)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Style, "protect", string.Join(' ', parts)));
        }
    }

    private string NameOf(List<AutomaticStyleProperty> properties, string? parent = null)
    {
        return _styles.GetName(parent is null ? AutomaticStyleFamily.Graphic : AutomaticStyleFamily.Presentation, new AutomaticStyleSpec(parent, properties))!;
    }

    // ---- Text ----

    // The formula of a text that has nothing else.
    private static MathContent? FormulaOf(TextBody? body)
    {
        return body is { Paragraphs: [{ Items: [EquationItem item] }] } ? item.Content : null;
    }

    // The frame of a formula in a text, which only a file of PowerPoint has: with its place and size, and the formula as it is now.
    private bool WriteInlineFormula(XmlWriter? xml, EquationItem item, string? styleName)
    {
        if (_services.Presentation.OdfSource?.Shapes.FindInlineFrame(item) is not { } frame)
        {
            return false;
        }

        if (xml is not null)
        {
            Start(xml, "frame");
            foreach (OdfStyleAttribute attribute in frame.Attributes)
            {
                if (attribute.Namespace is OdfNamespace.Text or OdfNamespace.Svg or OdfNamespace.Style)
                {
                    MasterPageWriter.Attribute(xml, attribute.Namespace, attribute.LocalName, attribute.Value);
                }
            }

            if (styleName is not null)
            {
                MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "style-name", styleName);
            }

            if (!_services.Media.WriteFormula(xml, item.Content))
            {
                _services.Losses.Report(DiagnosticDescriptors.MathConvertedOrWrittenAsPicture, ConversionLossKind.Approximated, LossSeverity.Major, "math.inline", "MathML does not say all of it");
            }

            xml.WriteEndElement();
        }

        return true;
    }

    // Whether the style draws anything around the content of the frame.
    private static bool HasInk(List<AutomaticStyleProperty> properties)
    {
        return properties.Exists(static property => property is { Namespace: OdfNamespace.Draw, LocalName: "fill" or "stroke", Value: not "none" });
    }

    internal static bool HasText([NotNullWhen(true)] TextBody? body)
    {
        return body is not null && (body.Paragraphs.Count > 1 || (body.Paragraphs.Count == 1 && body.Paragraphs[0].Items.Count > 0));
    }

    private static string? PlainTextOf(Paragraph paragraph)
    {
        return paragraph.Items.All(static item => item is Run) ? XmlSafe(string.Concat(paragraph.Items.Cast<Run>().Select(static run => run.Text))) : null;
    }

    private static bool IsField(TextBody body)
    {
        return body is { Paragraphs: [{ Items: [TextField { Type.Kind: FieldKind.Footer or FieldKind.Header }] }] };
    }

    // The footer and the header of a master page stand for the text that a slide declares. Without a field in it, the place shows nothing on any slide,
    // so that an empty place, which most templates have for their footer, gets one too, as do the empty places of the date and of the number.
    private static TextBody AsField(TextBody body, PlaceholderRole type)
    {
        TextFieldKind? kind = type switch
        {
            PlaceholderRole.Footer => TextFieldKind.Footer,
            PlaceholderRole.Header => TextFieldKind.Header,
            PlaceholderRole.DateTime when !HasText(body) => TextFieldKind.DateTime,
            PlaceholderRole.SlideNumber when !HasText(body) => TextFieldKind.SlideNumber,
            _ => null,
        };
        if (kind is not { } shown || IsField(body))
        {
            return body;
        }

        TextBody made = body.Clone();
        Paragraph paragraph = made.Paragraphs[0];
        RunProperties? look = paragraph.Items is [Run run, ..] ? run.Properties : paragraph.Items.Count == 0 ? paragraph.EndProperties : null;
        TextField field = paragraph.AppendField(shown, look);
        while (!ReferenceEquals(paragraph.Items[0], field))
        {
            paragraph.RemoveItemAt(0);
        }

        return made;
    }

    private void WriteText(XmlWriter xml, TextBody body, OdfShapeTarget target, string? presentationClass = null, TextBody? attached = null, OdfKeptNames? look = null)
    {
        IReadOnlyList<ListStyle> provided = [];
        IReadOnlyList<OutlineListLevel?>? levels = null;
        if (presentationClass is not null)
        {
            OutlineStyleRole role = MasterPageWriter.StyleRoleOf(presentationClass);
            provided = target.Provided?.Invoke(role) ?? [];
            if (role == OutlineStyleRole.Outline1)
            {
                var given = new OutlineListLevel?[ListStyle.LevelCount];
                for (int i = 0; i < given.Length; i++)
                {
                    given[i] = target.TextStyles[role + i].ListLevel;
                }

                levels = given;
            }
        }

        _text.Write(
            xml,
            body,
            new OdfTextContext
            {
                Kept = look,
                Inherited = OdfInheritedText.Of(attached ?? body),
                Provided = provided,
                ProvidedListLevels = levels,
                SlideName = _services.SlideName,
                SoundPath = _services.Media.AddSound,
                ParagraphId = target.ParagraphId,
                InlineFormula = WriteInlineFormula,
                DateTimeStyleName = _services.DateStyles.GetName,
                KeptDataStyle = name => _services.Keeper?.FindDataStyle(name) is { } data ? _services.DateStyles.GetName(data) : null,
                IsPlaceholder = presentationClass is not null,

                // The body differs from the attached one when a field stands for its text.
                MarksDateFormat = _services.Profile.WritesRoundTripMarkers,
                FieldText = attached is null || ReferenceEquals(attached, body) || !_services.Profile.WritesRoundTripMarkers ? null : PlainTextOf(attached.Paragraphs[0]),
            });
    }

    // ---- Auto shapes ----

    private void WriteAutoShape(XmlWriter xml, VectorShape shape, ShapePlacement frame, OdfShapeTarget target)
    {
        if (_services.Presentation.OdfSource?.Shapes.FindContent(shape) is not null && KeptOf(shape, target) is not null)
        {
            // A formula of the file, which was an object there.
            StartFrame(xml, shape, frame, target, []);
            if (!TryWriteContent(xml, shape))
            {
                _ = _services.Media.WriteFormula(xml, FormulaOf(shape.TextBody)!);
            }

            WriteFrameEnd(xml, shape);
            return;
        }

        EffectiveTextBodyProperties? body = shape.TextBody?.GetEffective();
        ShapeGeometry geometry = SketchedGeometry.GetDrawn(shape);
        bool isBox = geometry is PresetGeometry { Preset: PresetShape.Rectangle };
        List<AutomaticStyleProperty> properties = CreateStyle(shape, frame, target);
        if (body is not null)
        {
            _services.Graphics.AddTextArea(properties, body);
            ReportText(body, shape.Placeholder is null && !shape.IsTextBox);
        }

        string? presentationClass = shape.Placeholder is { } placeholder ? ClassOf(placeholder.Type, target)
            : target.IsTemplate ? _services.Presentation.OdfSource?.Shapes.FindClass(shape)
            : null;
        if (presentationClass is not null)
        {
            if (!isBox)
            {
                _services.Profile.Omit(OdfTargetProfile.OmissionCode, "placeholder.geometry");
            }

            if (shape.IsTextBox && !_services.Profile.WritesRoundTripMarkers)
            {
                _services.Profile.Omit(OdfTargetProfile.OmissionCode, "placeholder.textBox");
            }

            DropFlip(frame);
            if (presentationClass == "page")
            {
                WriteThumbnail(xml, shape, frame, target, properties);
                return;
            }

            OdfKeptNames? names = KeptOf(shape, target)?.Names;
            bool isFurniture = target.IsTemplate && names is null && shape is { TextBody.Paragraphs.Count: > 0, Placeholder.Type: PlaceholderRole.DateTime or PlaceholderRole.Footer or PlaceholderRole.Header or PlaceholderRole.SlideNumber };
            bool hasNoText = !isFurniture && !HasText(shape.TextBody);
            bool isEmpty = hasNoText && _services.Presentation.OdfSource?.Shapes.IsEmptyPlaceholder(shape) != false;
            StartPlaceholder(xml, shape, frame, target, properties, presentationClass, isEmpty);
            if (shape.TextBody is null && KeptOf(shape, target) is not null)
            {
                // The frame of the file has nothing in it, as that of a picture has.
                WriteFrameEnd(xml, shape);
                return;
            }

            Start(xml, "text-box");
            if (hasNoText)
            {
                if (!isEmpty && names is { Count: > 0 })
                {
                    // An empty paragraph of the file, which has a style.
                    WriteText(xml, shape.TextBody!, target, presentationClass, shape.TextBody, names);
                }
            }
            else
            {
                WriteText(xml, target.IsTemplate && names is null && shape.Placeholder is { } field ? AsField(shape.TextBody!, field.Type) : shape.TextBody!, target, presentationClass, shape.TextBody, names);
            }

            xml.WriteEndElement();
            WriteFrameEnd(xml, shape);
            return;
        }

        if (shape.IsTextBox && isBox && !frame.FlipHorizontal && !frame.FlipVertical && FormulaOf(shape.TextBody) is { } formula && !HasInk(properties))
        {
            StartFrame(xml, shape, frame, target, properties);
            bool isWhole = _services.Media.WriteFormula(xml, formula);
            _services.Losses.Report(
                DiagnosticDescriptors.MathConvertedOrWrittenAsPicture,
                ConversionLossKind.Approximated,
                isWhole ? LossSeverity.Minor : LossSeverity.Major,
                "math",
                "written as a formula object, which has its own font and size");
            WriteFrameEnd(xml, shape);
            return;
        }

        if (shape.IsTextBox && isBox && body?.Warp is null or { Preset: TextWarpPreset.NoShape } && !frame.FlipHorizontal && !frame.FlipVertical)
        {
            Start(xml, "frame");
            WriteCommon(xml, shape, target, NameOf(properties));
            WritePlace(xml, frame);
            Start(xml, "text-box");
            if (shape.TextBody is { } text)
            {
                WriteText(xml, text, target, look: KeptOf(shape, target)?.Names);
            }

            xml.WriteEndElement();
            WriteFrameEnd(xml, shape);
            return;
        }

        if (shape.IsTextBox && !_services.Profile.WritesRoundTripMarkers)
        {
            _services.Profile.Omit(OdfTargetProfile.OmissionCode, "shape.textBox");
        }

        // A rectangle, an ellipse, a polygon or a path of the file stays one while its outline is the same (FR-ODP-371).
        OdfStyleElement? source = _services.Presentation.OdfSource?.Shapes.FindGeometry(shape);
        bool isOfFile = source is not null;
        bool isBasic = source is { LocalName: not "enhanced-geometry" };
        if (isBasic && (shape.IsTextBox || frame.FlipHorizontal || frame.FlipVertical || frame.Rotation != Angle.Zero))
        {
            (source, isBasic) = (null, false);
        }

        Start(xml, isBasic ? source!.LocalName : "custom-shape");
        WriteCommon(xml, shape, target, NameOf(properties));
        if (shape is { IsTextBox: true, Placeholder: null } && _services.Profile.WritesRoundTripMarkers)
        {
            Attribute(xml, OdfNamespace.PowerSharp, "text-box", "true");
        }

        WritePlace(xml, frame);
        foreach (OdfStyleAttribute attribute in isBasic ? source!.Attributes : [])
        {
            Attribute(xml, attribute.Namespace, attribute.LocalName, attribute.Value);
        }

        WriteDescription(xml, shape);
        WriteListeners(xml, shape);
        OdfKeptNames? look = KeptOf(shape, target)?.Names;

        // The one empty paragraph of a shape of the file is written again: without it the next load finds no text, and the style loses what it says about the text.
        if (HasText(shape.TextBody) || ((look is not null || isOfFile) && shape.TextBody is { Paragraphs.Count: 1 }))
        {
            WriteText(xml, shape.TextBody!, target, look: look);
        }

        if (isBasic)
        {
            WriteKept(xml, shape);
            xml.WriteEndElement();
            return;
        }

        if (source is { } kept)
        {
            // The same shape as in the file that was read: the formulas of that file, and not those of the guides that the model made of them.
            OdfResourcePreservation.Write(xml, kept);
            WriteKept(xml, shape);
            xml.WriteEndElement();
            return;
        }

        EnhancedGeometryLoss loss = shape.TextBody is { } letters && IsFontwork(letters) && body?.Warp is { } warp
            ? EnhancedGeometryWriter.WriteFontwork(xml, warp, frame.Width, frame.Height, frame.FlipHorizontal, frame.FlipVertical, sameHeights: false, _services.Profile.Version)
            : EnhancedGeometryWriter.Write(xml, geometry, frame.Width, frame.Height, frame.FlipHorizontal, frame.FlipVertical, body?.Rotation ?? default, _services.Profile.Version);
        ReportGeometry(loss);
        WriteKept(xml, shape);
        xml.WriteEndElement();
    }

    private void ReportGeometry(EnhancedGeometryLoss loss)
    {
        if (loss == EnhancedGeometryLoss.None)
        {
            return;
        }

        foreach (EnhancedGeometryLoss part in (ReadOnlySpan<EnhancedGeometryLoss>)
            [EnhancedGeometryLoss.PathShading, EnhancedGeometryLoss.Formulas, EnhancedGeometryLoss.Handles])
        {
            if ((loss & part) != 0)
            {
                _services.Profile.Omit(OdfTargetProfile.OmissionCode, "geometry." + part);
            }
        }

        if ((loss & EnhancedGeometryLoss.Warp) != 0)
        {
            _services.Losses.Report(DiagnosticDescriptors.TextFeatureApproximated, "text.warp");
        }
    }

    private void ReportText(EffectiveTextBodyProperties body, bool isCustomShape)
    {
        OdfSaveLosses losses = _services.Losses;
        if (body.InsetLeft < Length.Zero || body.InsetTop < Length.Zero || body.InsetRight < Length.Zero || body.InsetBottom < Length.Zero)
        {
            losses.Report(DiagnosticDescriptors.TextFeatureApproximated, "text.inset");
        }

        if (body.ColumnCount > 1)
        {
            losses.Report(DiagnosticDescriptors.TextFeatureApproximated, "text.columns");
        }

        if (body.Autofit is Autofit.Normal normal && ((normal.FontScale ?? Ratio.One) != Ratio.One || (normal.LineSpacingReduction ?? Ratio.Zero) != Ratio.Zero))
        {
            losses.Report(DiagnosticDescriptors.TextFeatureApproximated, "text.autofitScale");
        }

        if (body.Anchor is TextAnchor.Justified or TextAnchor.Distributed)
        {
            losses.Report(DiagnosticDescriptors.TextFeatureApproximated, "text.anchor");
        }

        if (body.VerticalOverflow is TextVerticalOverflow.Ellipsis or TextVerticalOverflow.Clip)
        {
            losses.Report(DiagnosticDescriptors.TextFeatureApproximated, "text.overflow");
        }

        if (body.VerticalType is VerticalTextKind.WordArtVertical or VerticalTextKind.WordArtVerticalRtl)
        {
            losses.Report(DiagnosticDescriptors.TextFeatureApproximated, "text.vertical");
        }

        if (body.Upright || (body.Rotation != Angle.Zero && !isCustomShape))
        {
            losses.Report(DiagnosticDescriptors.TextFeatureApproximated, "text.rotation");
        }

        if (body.Warp is { Preset: not TextWarpPreset.NoShape } && !body.FromWordArt)
        {
            losses.Report(DiagnosticDescriptors.TextFeatureApproximated, "text.warp");
        }
    }

    // ---- Placeholders ----

    private string ClassOf(PlaceholderRole type, OdfShapeTarget target)
    {
        if (type is PlaceholderRole.Unknown or PlaceholderRole.Media or PlaceholderRole.ClipArt || (type == PlaceholderRole.SlideImage && !target.IsNotes))
        {
            _services.Losses.Report(DiagnosticDescriptors.PlaceholderTypeMappedToNearest2, "placeholder." + type);
        }

        return type == PlaceholderRole.SlideImage && !target.IsNotes ? "object" : MasterPageWriter.ClassOf(type, target.IsNotes);
    }

    private void StartPlaceholder(XmlWriter xml, Shape shape, ShapePlacement frame, OdfShapeTarget target, List<AutomaticStyleProperty> properties, string presentationClass, bool isEmpty)
    {
        Start(xml, "frame");

        // To ask for the name of a style of the master page is to refer to it, and a style that nothing refers to is not written.
        string? style = KeptOf(shape, target) is null ? NameOf(properties, target.TextStyles.NameOf(MasterPageWriter.StyleRoleOf(presentationClass))) : null;
        WriteCommon(xml, shape, target, style, isPresentation: true);
        WritePlace(xml, frame);
        WriteClass(xml, shape, presentationClass, isEmpty);
    }

    private void WriteClass(XmlWriter xml, Shape shape, string presentationClass, bool isEmpty)
    {
        Attribute(xml, OdfNamespace.Presentation, "class", presentationClass);
        if (isEmpty)
        {
            Attribute(xml, OdfNamespace.Presentation, "placeholder", OdfBoolean.Format(true));
        }

        if (shape.DeclaredTransform is not null && _services.Presentation.OdfSource?.Shapes.IsOnPlaceOfLayout(shape) != true)
        {
            Attribute(xml, OdfNamespace.Presentation, "user-transformed", OdfBoolean.Format(true));
        }
    }

    private void WriteThumbnail(XmlWriter xml, Shape shape, ShapePlacement frame, OdfShapeTarget target, List<AutomaticStyleProperty> properties)
    {
        Start(xml, "page-thumbnail");
        WriteCommon(xml, shape, target, KeptOf(shape, target) is null ? NameOf(properties, target.TextStyles.NameOf(OutlineStyleRole.Title)) : null, isPresentation: true);
        WritePlace(xml, frame);
        if (_services.Presentation.OdfSource?.Shapes.HasPageNumber(shape) == true && target.PageNumber is { } number)
        {
            Attribute(xml, OdfNamespace.Draw, "page-number", number.ToString(CultureInfo.InvariantCulture));
        }

        WriteClass(xml, shape, "page", isEmpty: false);
        WriteDescription(xml, shape);
        xml.WriteEndElement();
    }

    // Starts the frame of a shape that has other content than text: a placeholder keeps its class.
    private void StartFrame(XmlWriter xml, Shape shape, ShapePlacement frame, OdfShapeTarget target, List<AutomaticStyleProperty> properties)
    {
        if (shape.Placeholder is { } placeholder && ClassOf(placeholder.Type, target) is not "page" and { } presentationClass)
        {
            StartPlaceholder(xml, shape, frame, target, properties, presentationClass, isEmpty: false);
            return;
        }

        Start(xml, "frame");
        WriteCommon(xml, shape, target, NameOf(properties));
        WritePlace(xml, frame);
    }

    // ---- Groups ----

    // The origin is what the presentation has in place of the group, and what animations name.
    private void WriteGroup(XmlWriter xml, ShapeGroup group, OdfShapeTarget target, Shape? origin = null)
    {
        EffectiveShapeFormat format = group.GetEffectiveFormat();
        if (format.Effects.Value is not EffectList { IsEmpty: true } || format.Scene3D.Value is not null)
        {
            _services.Losses.Report(DiagnosticDescriptors.EffectDroppedOrApproximated, "effect.group");
        }

        // A group of ODF has no frame of its own: it is as large as its shapes (FR-ODP-123).
        if (group.Shapes.Count > 0 && !IsNear(ShapeTree.GetUnion(group.Shapes), EffectiveFrameResolver.Default.GetChildSpace(group)))
        {
            _services.Profile.Omit(OdfTargetProfile.OmissionCode, "group.frame");
        }

        // The shapes stand where the turned or mirrored group shows them, but the next person gets a group that is not turned.
        if (group.DeclaredGroupTransform is { } place && ((place.Rotation ?? Angle.Zero) != Angle.Zero || place.FlipHorizontal == true || place.FlipVertical == true))
        {
            _services.Profile.Omit(OdfTargetProfile.OmissionCode, "group.rotation");
        }

        Start(xml, "g");
        var properties = new List<AutomaticStyleProperty>();
        AddDecorative(properties, group);
        WriteCommon(xml, group, target, properties.Count > 0 ? NameOf(properties) : null, origin: origin);
        WriteDescription(xml, group);
        WriteListeners(xml, group);
        foreach (Shape child in group.Shapes)
        {
            Write(xml, child, target);
        }

        WriteKept(xml, group);
        xml.WriteEndElement();
    }

    // The lengths of the file have two decimals of a millimetre.
    private static bool IsNear(Rect2D first, Rect2D second)
    {
        const long Tolerance = 720;
        return Math.Abs(first.Left.Emu - second.Left.Emu) <= Tolerance && Math.Abs(first.Top.Emu - second.Top.Emu) <= Tolerance
            && Math.Abs(first.Right.Emu - second.Right.Emu) <= Tolerance && Math.Abs(first.Bottom.Emu - second.Bottom.Emu) <= Tolerance;
    }

    private void WriteDiagram(XmlWriter xml, DiagramShape frame, OdfShapeTarget target)
    {
        SmartArtDrawing? drawing = frame.Diagram.Drawing;
        bool isFresh = drawing is { Shapes.Count: > 0 } && frame.Diagram.DrawingState == SmartArtDrawingState.Fresh;
        if (!isFresh && _services.SmartArt?.Layout(frame, new SmartArtLayoutRequest(ProduceDrawing: true, ReportFit: false), _services.Scope.Cancellation) is { } result && !SmartArtDiagram.IsFailure(result))
        {
            drawing = result.Drawing;
            isFresh = true;
        }

        if (drawing is not { Shapes.Count: > 0 } || _services.Presentation.Slides.Count == 0)
        {
            WriteFramePicture(xml, frame, FallbackPictureReader.Read(frame), FrameOf(frame), target, DiagnosticDescriptors.SmartArtWrittenAsShapesOrPicture2, "smartArt");
            return;
        }

        _services.Losses.Report(DiagnosticDescriptors.SmartArtWrittenAsShapesOrPicture2, ConversionLossKind.Flattened, LossSeverity.Major, "smartArt", "written as a group of its shapes");
        if (!isFresh)
        {
            _services.Losses.Report(DiagnosticDescriptors.SmartArtWrittenAsShapesOrPicture2, ConversionLossKind.Approximated, LossSeverity.Major, "smartArt.staleDrawing", "written as it was before the last change");
        }

        WriteStandingGroup(xml, frame, SmartArtConverter.CreateGroup(frame, drawing), target);
    }

    // The shapes resolve their theme and defaults through a page, and the page of the frame must not change: they stand on a slide that is in no presentation.
    private void WriteStandingGroup(XmlWriter xml, Shape frame, ShapeGroup group, OdfShapeTarget target)
    {
        var stand = new Slide(_services.Presentation) { Layout = (frame.Tree?.Parent as Slide)?.Layout ?? _services.Presentation.Slides[0].Layout };
        stand.Shapes.Shapes.Add(group);
        WriteGroup(xml, group, target, frame);
    }

    // ---- Lines ----

    private void WriteConnector(XmlWriter xml, Connector connector, ShapePlacement frame, OdfShapeTarget target)
    {
        ShapeGeometry geometry = connector.GetEffectiveGeometry().Value;
        Shape? start = Target(connector, connector.Start);
        Shape? end = Target(connector, connector.End);
        string? type = geometry is PresetGeometry { Preset: var preset } ? TypeOf(preset) : null;
        List<AutomaticStyleProperty> properties = CreateStyle(connector, frame, target, hasFill: false);
        if (type is null)
        {
            // A connector with the outline of another shape: the outline matters more than the kind of the element.
            _services.Losses.Report(DiagnosticDescriptors.LineApproximated2, "connector.geometry");
            Start(xml, "custom-shape");
            WriteCommon(xml, connector, target, NameOf(properties));
            WritePlace(xml, frame);
            WriteDescription(xml, connector);
            WriteListeners(xml, connector);
            ReportGeometry(EnhancedGeometryWriter.Write(xml, geometry, frame.Width, frame.Height, frame.FlipHorizontal, frame.FlipVertical, version: _services.Profile.Version));
            WriteKept(xml, connector);
            xml.WriteEndElement();
            return;
        }

        List<(SegmentKind Kind, double[] Values)> route = RouteOf(geometry, frame);
        double[] last = route[^1].Values;
        bool isLine = type == "line" && start is null && end is null && _services.Presentation.OdfSource?.Shapes.WasConnector(connector) != true;
        Start(xml, isLine ? "line" : "connector");
        WriteCommon(xml, connector, target, NameOf(properties));
        if (!isLine)
        {
            Attribute(xml, OdfNamespace.Draw, "type", type);
        }

        WritePoint(xml, "1", route[0].Values[0], route[0].Values[1]);
        WritePoint(xml, "2", last[^2], last[^1]);
        if (!isLine)
        {
            OdfSourceConnector? source = _services.Presentation.OdfSource?.Shapes.FindConnector(connector, start, end);
            WriteEnd(xml, "start", start, connector.Start, target, source is null ? null : source.StartGlue ?? string.Empty);
            WriteEnd(xml, "end", end, connector.End, target, source is null ? null : source.EndGlue ?? string.Empty);
            if (source?.Skew is { } skew)
            {
                Attribute(xml, OdfNamespace.Draw, "line-skew", skew);
            }

            // The schemas require the box, also without a path.
            (string viewBox, string path) = PathOf(route);
            Attribute(xml, OdfNamespace.Svg, "viewBox", source?.ViewBox ?? viewBox);
            if (source is null || source.Path is not null)
            {
                Attribute(xml, OdfNamespace.Svg, "d", source?.Path ?? path);
            }
        }

        WriteDescription(xml, connector);
        WriteListeners(xml, connector);
        WriteKept(xml, connector);
        xml.WriteEndElement();
    }

    private static Shape? Target(Connector connector, ConnectionEnd? end)
    {
        return end is { } glue ? ConnectionResolver.FindTarget(connector, glue) : null;
    }

    private static string? TypeOf(PresetShape preset)
    {
        return preset switch
        {
            PresetShape.Line or PresetShape.StraightConnector1 => "line",
            PresetShape.BentConnector2 or PresetShape.BentConnector3 or PresetShape.BentConnector4 or PresetShape.BentConnector5 => "standard",
            PresetShape.CurvedConnector2 or PresetShape.CurvedConnector3 or PresetShape.CurvedConnector4 or PresetShape.CurvedConnector5 => "curve",
            _ => null,
        };
    }

    // The outline on the slide, in hundredths of a millimeter.
    private static List<(SegmentKind Kind, double[] Values)> RouteOf(ShapeGeometry geometry, ShapePlacement frame)
    {
        ShapeTransform place = TransformComposer.Place(frame);
        var route = new List<(SegmentKind, double[])>();
        foreach (EvaluatedPath path in GeometryEvaluator.Evaluate(geometry, frame.Width, frame.Height).Paths)
        {
            foreach (EvaluatedSegment segment in path.Segments)
            {
                double[] values = segment.Kind switch
                {
                    SegmentKind.MoveTo or SegmentKind.LineTo => [segment.X1, segment.Y1],
                    SegmentKind.CubicTo => [segment.X1, segment.Y1, segment.X2, segment.Y2, segment.X3, segment.Y3],
                    _ => [],
                };
                if (values.Length == 0)
                {
                    continue;
                }

                for (int i = 0; i < values.Length; i += 2)
                {
                    (values[i], values[i + 1]) = place.TransformPoint(values[i], values[i + 1]);
                }

                route.Add((segment.Kind, values));
            }
        }

        return route;
    }

    private static (string ViewBox, string Path) PathOf(List<(SegmentKind Kind, double[] Values)> route)
    {
        const double EmuPerUnit = 360.0;
        long[] least = [long.MaxValue, long.MaxValue];
        long[] most = [long.MinValue, long.MinValue];
        var path = new System.Text.StringBuilder();
        foreach ((SegmentKind kind, double[] values) in route)
        {
            _ = path.Append(kind == SegmentKind.MoveTo ? 'M' : kind == SegmentKind.LineTo ? 'L' : 'C');
            for (int i = 0; i < values.Length; i++)
            {
                long value = (long)Math.Round(values[i] / EmuPerUnit, MidpointRounding.AwayFromZero);
                least[i % 2] = Math.Min(least[i % 2], value);
                most[i % 2] = Math.Max(most[i % 2], value);
                _ = path.Append(i == 0 ? string.Empty : " ").Append(value.ToString(CultureInfo.InvariantCulture));
            }
        }

        return (string.Create(CultureInfo.InvariantCulture, $"{least[0]} {least[1]} {most[0] - least[0]} {most[1] - least[1]}"), path.ToString());
    }

    private static void WritePoint(XmlWriter xml, string number, double x, double y)
    {
        Attribute(xml, OdfNamespace.Svg, "x" + number, OdfLength.Format(ToLength(x)));
        Attribute(xml, OdfNamespace.Svg, "y" + number, OdfLength.Format(ToLength(y)));
    }

    private static void WriteEnd(XmlWriter xml, string side, Shape? shape, ConnectionEnd? end, OdfShapeTarget target, string? sourceGlue)
    {
        if (shape is null || end is not { } glue || target.Ids.Find(shape) is not { } id)
        {
            return;
        }

        Attribute(xml, OdfNamespace.Draw, side + "-shape", id);
        string point = sourceGlue ?? GluePointOf(shape, glue.SiteIndex).ToString(CultureInfo.InvariantCulture);
        if (point.Length > 0)
        {
            Attribute(xml, OdfNamespace.Draw, side + "-glue-point", point);
        }
    }

    // The four edges have the numbers 0 to 3 on every shape; the sites of a custom shape follow them.
    private static int GluePointOf(Shape shape, int site)
    {
        ShapeGeometry geometry = SketchedGeometry.FindBent(shape) ?? shape.CurrentGeometry;
        ShapePlacement frame = shape.GetEffectiveFrame().Value;
        for (int number = 0; number < GluePointMap.DefaultCount; number++)
        {
            if (GluePointMap.FindSite(number, geometry, frame.Width, frame.Height) == site)
            {
                return number;
            }
        }

        // The writer leaves out the sites that are the edges, so the others keep their number.
        int first = GluePointMap.HasDefaultSites(geometry) ? 0 : GluePointMap.DefaultCount;
        return shape is VectorShape { IsTextBox: false, Placeholder: null } ? first + site : 0;
    }

    // ---- Pictures, media, objects and tables ----

    private IBlobSource? FindSource(PictureFill fill)
    {
        // The raster picture stands alone when the vector picture cannot be read.
        return FindSource(fill.Blip.SvgPicture) ?? FindSource(fill.Blip.Image);
    }

    private IBlobSource? FindSource(ImageReference? picture)
    {
        return picture is { } reference && _services.Losses.FindImage(_services.Presentation, reference) is { } image ? OdfGraphicStyleWriter.SourceOf(image) : null;
    }

    private void WritePicture(XmlWriter xml, PictureShape picture, ShapePlacement frame, OdfShapeTarget target)
    {
        if (picture is MediaShape media && WriteMedia(xml, media, frame, target))
        {
            return;
        }

        if (picture is CameraFeedShape)
        {
            bool isShown = FallbackPictureReader.IsKnown(_services.Presentation, picture.Fill.Blip);
            _services.Losses.Report(
                DiagnosticDescriptors.GraphicFrameWrittenAsPicture,
                isShown ? ConversionLossKind.Rasterized : ConversionLossKind.Dropped,
                isShown ? LossSeverity.Major : LossSeverity.DataLoss,
                FrameFeature + picture.Kind,
                isShown ? "written as a picture" : "written as an empty frame: there is no picture of it");
        }

        WritePictureFrame(xml, picture, picture.Fill, FindSource(picture.Fill), frame, target);
    }

    private void WritePictureFrame(XmlWriter xml, Shape shape, PictureFill fill, IBlobSource? source, ShapePlacement frame, OdfShapeTarget target)
    {
        List<AutomaticStyleProperty> properties = CreateStyle(shape, frame, target);
        _services.Graphics.AddPicture(properties, fill, frame.FlipHorizontal, frame.FlipVertical);
        ReportPicture(shape, fill);
        StartFrame(xml, shape, frame, target, properties);
        if (shape is PictureShape && TryWriteContent(xml, shape))
        {
            WriteFrameEnd(xml, shape, hasContent: true);
            return;
        }

        if (source is not null)
        {
            IBlobSource? raster = fill.Blip.SvgPicture is { } vector && vector.TryRead(out _) ? FindSource(fill.Blip.Image) : null;
            _services.Media.WritePicture(xml, new OdfPictureSource(source, raster));
        }
        else if (fill.Blip.Link is { } link)
        {
            Start(xml, "image");
            Attribute(xml, OdfNamespace.Xlink, "href", XmlSafe(OdfDocumentContent.GetReference(link, _services.Profile.IsFlat)));
            Attribute(xml, OdfNamespace.Xlink, "type", "simple");
            Attribute(xml, OdfNamespace.Xlink, "show", "embed");
            Attribute(xml, OdfNamespace.Xlink, "actuate", "onLoad");
            xml.WriteEndElement();
        }
        else if (fill.Blip is { Image: null, SvgPicture: null })
        {
            // The file names a picture that it does not hold, or whose entry is damaged. What another frame has lost was reported before.
            if (shape is PictureShape and not CameraFeedShape)
            {
                _services.Losses.ReportUnreadable("picture");
            }
        }
        else if ((fill.Blip.SvgPicture ?? fill.Blip.Image) is { } absent && absent.TryRead(out _))
        {
            _services.Profile.Omit(OdfTargetProfile.OmissionCode, "picture.missing");
        }

        WriteFrameEnd(xml, shape);
    }

    private void ReportPicture(Shape shape, PictureFill fill)
    {
        if (shape is PictureShape && (SketchedGeometry.FindBent(shape) ?? shape.CurrentGeometry) is not PresetGeometry { Preset: PresetShape.Rectangle })
        {
            _services.Profile.Omit(OdfTargetProfile.OmissionCode, "picture.geometry");
        }

        foreach (ImageEffect effect in fill.Blip.Effects)
        {
            if (effect is not (GrayscaleEffect or BiLevelEffect or LuminanceEffect or AlphaModulateFixedEffect))
            {
                _services.Losses.Report(DiagnosticDescriptors.EffectDroppedOrApproximated, "picture." + effect.GetType().Name);
            }
        }
    }

    private bool WriteMedia(XmlWriter xml, MediaShape media, ShapePlacement frame, OdfShapeTarget target)
    {
        if (media.Source is LinkedMedia linked)
        {
            StartFrame(xml, media, frame, target, CreateStyle(media, frame, target));
            if (TryWriteContent(xml, media))
            {
                WriteFrameEnd(xml, media, hasContent: true);
                return true;
            }

            // The type of the player says nothing about a sound, and the address of a stream has no extension that does.
            bool isMarked = media.MediaKind == MediaKind.Audio && OdfMediaReader.KindOfExtension(OdfMediaReader.ExtensionOf(linked.Target.OriginalString)) != MediaKind.Audio;
            if (isMarked && !_services.Profile.WritesRoundTripMarkers)
            {
                _services.Profile.Omit(OdfTargetProfile.OmissionCode, "media.kind");
            }

            _services.Media.WriteLinkedMedia(
                xml,
                XmlSafe(OdfDocumentContent.GetReference(linked.Target, _services.Profile.IsFlat)),
                SourceOf(media, null, string.Empty),
                isMarked && _services.Profile.WritesRoundTripMarkers);
            ReportPlayback(media.Playback);
            WriteFrameEnd(xml, media);
            return true;
        }

        MediaAsset? embedded = media.Source?.EmbeddedAsset;
        if (media.Source is MissingMedia || (embedded is not null && !PartFailures.TryReadForSave(_services.Presentation, () => embedded.Data, out _)))
        {
            _services.Losses.ReportUnreadable("medium");
            return false;
        }

        if (embedded is not { } asset)
        {
            // A track of an audio disc: the poster is what remains.
            _services.Losses.Report(DiagnosticDescriptors.MediaOptionsDropped, ConversionLossKind.Dropped, LossSeverity.Major, "media.source", "written as its picture");
            return false;
        }

        ReportPlayback(media.Playback);
        StartFrame(xml, media, frame, target, CreateStyle(media, frame, target));
        if (TryWriteContent(xml, media))
        {
            WriteFrameEnd(xml, media, hasContent: true);
            return true;
        }

        _services.Media.WriteMedia(xml, SourceOf(media, asset.Home.Blobs.Get(asset.Data), ExtensionOf(asset)));
        WriteFrameEnd(xml, media);
        return true;
    }

    private void ReportPlayback(MediaPlayback playback)
    {
        if (playback.Rewind || playback.HideWhenNotPlaying || playback.FullScreen || playback.PlayAcrossSlides != 1)
        {
            _services.Losses.Report(DiagnosticDescriptors.MediaOptionsDropped, "media.playback");
        }
    }

    private OdfMediaSource SourceOf(MediaShape media, IBlobSource? content, string extension)
    {
        MediaPlayback playback = media.Playback;
        double level = playback.Volume.Level.ToFraction();
        return new OdfMediaSource(
            content,
            extension,
            media.RendersPlaceholder ? null : FindSource(media.Fill),
            playback.Loop,
            playback.Volume.Muted,
            level > 0 ? DecibelPerTen * DeterministicMath.Log10(level) : null,
            media.Bookmarks.Count > 0,
            media.Trim != default,
            media.Fade != default);
    }

    private static string ExtensionOf(MediaAsset asset)
    {
        string extension = asset.FileExtension?.TrimStart('.') ?? string.Empty;
        foreach (char c in extension)
        {
            if (!char.IsAsciiLetterOrDigit(c))
            {
                return asset.Kind == MediaKind.Audio ? "wav" : "mp4";
            }
        }

        return extension.Length > 0 ? extension : asset.Kind == MediaKind.Audio ? "wav" : "mp4";
    }

    private void WriteObject(XmlWriter xml, EmbeddedObjectShape ole, ShapePlacement frame, OdfShapeTarget target)
    {
        if (ole.Source is EmbeddedOle { Data: { } held } && !PartFailures.TryReadForSave(_services.Presentation, () => held.Data, out _))
        {
            _services.Losses.ReportUnreadable("object");
            DropFlip(frame);
            WritePictureFrame(xml, ole, ole.Preview ?? new PictureFill(new Blip()), ole.Preview is { } shown ? FindSource(shown) : null, frame, target);
            return;
        }

        if (ole.Source is EmbeddedOle { Data: { Kind: OleDataKind.Unknown } odf } && OdfEmbeddedDocument.TryRead(_services.Presentation.Blobs.Get(odf.Data), odf.ContentType, _services.Scope, out OdfEmbeddedDocument? document))
        {
            DropFlip(frame);
            StartFrame(xml, ole, frame, target, CreateStyle(ole, frame, target));
            if (!TryWriteContent(xml, ole, document.MediaType, document.Files))
            {
                _services.Media.WriteEmbedded(xml, document, ole.Preview is { } picture ? FindSource(picture) : null);
            }

            WriteFrameEnd(xml, ole);
            return;
        }

        if (ole.Source is LinkedOle { Target: { } file } link)
        {
            WriteLinkedObject(xml, ole, link, file, frame, target);
            return;
        }

        if (ole.Source is not EmbeddedOle { Data: { } data } || data.Kind == OleDataKind.Unknown)
        {
            WritePreview(xml, ole, frame, target, DiagnosticDescriptors.GraphicFrameWrittenAsPicture, "object.data");
            return;
        }

        DropFlip(frame);
        StartFrame(xml, ole, frame, target, CreateStyle(ole, frame, target));
        if (TryWriteContent(xml, ole))
        {
            WriteFrameEnd(xml, ole);
            return;
        }

        _services.Media.WriteOle(
            xml,
            new OdfOleSource(
                _services.Presentation.Blobs.Get(data.Data),
                data.Kind == OleDataKind.OoxmlPackage ? OdfOleContent.OoxmlPackage : OdfOleContent.CompoundFile,
                ole.Preview is { } preview ? FindSource(preview) : null,
                ole.ProgId,
                data.UserType,
                data.ClassId ?? default));
        WriteFrameEnd(xml, ole);
    }

    private void WriteLinkedObject(XmlWriter xml, EmbeddedObjectShape ole, LinkedOle link, Uri file, ShapePlacement frame, OdfShapeTarget target)
    {
        DropFlip(frame);
        StartFrame(xml, ole, frame, target, CreateStyle(ole, frame, target));
        if (!TryWriteContent(xml, ole))
        {
            if (link.UpdateAutomatically)
            {
                // ODF has one way to follow a link, when the document is opened, and no attribute for another.
                _services.Profile.Omit(OdfTargetProfile.OmissionCode, "object.link.update");
            }

            _services.Media.WriteLinkedObject(
                xml,
                XmlSafe(OdfDocumentContent.GetReference(new Uri(OleObjectWriter.ToAddress(file.OriginalString), UriKind.RelativeOrAbsolute), _services.Profile.IsFlat)),
                IsOpenDocument(file.OriginalString),
                ole.Preview is { } preview ? FindSource(preview) : null);
        }

        WriteFrameEnd(xml, ole);
    }

    // ODF 1.4 part 3: draw:object names an object with an XML representation in OpenDocument, draw:object-ole any other.
    private static bool IsOpenDocument(string path)
    {
        string name = path.Split('!', '?', '#')[0];
        int dot = name.LastIndexOf('.');
        return dot >= 0 && name[(dot + 1)..].ToLowerInvariant() is "odt" or "ods" or "odp" or "odg" or "odc" or "odf" or "odi" or "ott" or "ots" or "otp" or "otg" or "fodt" or "fods" or "fodp" or "fodg";
    }

    private void WriteChart(XmlWriter xml, ChartShape chart, ShapePlacement frame, OdfShapeTarget target)
    {
        if (_services.Charts?.Prepare(chart, target.Theme) is not { } document)
        {
            WritePreview(xml, chart, frame, target, DiagnosticDescriptors.ChartWrittenAsPicture2, "chart");
            return;
        }

        DropFlip(frame);
        StartFrame(xml, chart, frame, target, CreateStyle(chart, frame, target));
        if (!document.IsOriginal || !TryWriteContent(xml, chart, OdfMediaWriter.ChartMediaType, document.Files))
        {
            _services.Media.WriteChart(xml, document.Files, _services.Options.WriteObjectReplacements ? FindPicture() : null);
        }

        WriteFrameEnd(xml, chart);

        // The picture that came with the document shows what the document shows; a new document needs a new one.
        IBlobSource? FindPicture()
        {
            IBlobSource? known = ((IPreviewImageOwner)chart).PreviewImage is { } preview ? FindSource(preview) : null;
            return document.IsOriginal ? known ?? _services.Charts.Draw(chart) : _services.Charts.Draw(chart) ?? known;
        }
    }

    private static Length SumOf(IEnumerable<Length> sizes, Length fallback)
    {
        long sum = 0;
        foreach (Length size in sizes)
        {
            sum = Math.Min(sum + size.Emu, Length.MaxCoordinate.Emu);
        }

        return sum > 0 ? new Length(sum) : fallback;
    }

    private void WriteTable(XmlWriter xml, Table table, ShapePlacement frame, OdfShapeTarget target)
    {
        DropFlip(frame);
        if (frame.Rotation != Angle.Zero)
        {
            // PowerPoint shows a table upright, whatever its frame says.
            _services.Profile.Omit(OdfTargetProfile.OmissionCode, "table.rotation");
        }

        // A table is as large as its columns and rows. The frame of a file may be out of date, and other programs take the size from there.
        Length width = SumOf(table.Columns.Select(static column => column.Width), frame.Width);
        Length height = SumOf(table.Rows.Select(static row => row.Height), frame.Height);
        OdfSourceTable? source = _services.Presentation.OdfSource?.Shapes.FindTable(table);
        width = source?.Width ?? width;
        height = source?.Height ?? height;
        frame = new ShapePlacement(frame.X, frame.Y, width, height, Angle.Zero, flipHorizontal: false, flipVertical: false);
        if (!_tables.TryGetValue(target.Theme, out OdfTableWriter? writer))
        {
            writer = _createTable(target.Theme);
            _tables.Add(target.Theme, writer);
        }

        var properties = new List<AutomaticStyleProperty>();
        AddProtection(properties, table);
        AddDecorative(properties, table);
        StartFrame(xml, table, frame, target, properties);
        writer.Write(xml, table, new OdfTextContext { SlideName = _services.SlideName, SoundPath = _services.Media.AddSound, ParagraphId = target.ParagraphId, InlineFormula = WriteInlineFormula, DateTimeStyleName = _services.DateStyles.GetName, KeptDataStyle = name => _services.Keeper?.FindDataStyle(name) is { } data ? _services.DateStyles.GetName(data) : null });
        _ = TryWriteContent(xml, table);
        WriteFrameEnd(xml, table);
    }
}
