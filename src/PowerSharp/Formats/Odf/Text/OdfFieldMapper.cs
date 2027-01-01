// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Text;

/// <summary>The date and time of a slide's footer area as the declaration chosen by <c>presentation:use-date-time-name</c> gives it (FR-ODP-201).</summary>
/// <param name="isFixed">Whether the text is a fixed date (<c>presentation:source</c> is <c>fixed</c>) or the current date and time (<c>current-date</c>).</param>
/// <param name="text">The fixed text; <see langword="null"/> for the current date.</param>
/// <param name="format">The date and time field type that the data style's nearest model format gives; <see cref="TextFieldKind.DateTime"/> when the declaration names no readable data style. Meaningless for a fixed date.</param>
/// <param name="dataStyleName">The <c>style:data-style-name</c> of the declaration, kept as preserved data, or <see langword="null"/>.</param>
internal sealed class OdfPageDateTime(bool isFixed, string? text, TextFieldKind format, string? dataStyleName)
{
    public bool IsFixed { get; } = isFixed;

    public string? Text { get; } = text;

    public TextFieldKind Format { get; } = format;

    public string? DataStyleName { get; } = dataStyleName;
}

/// <summary>The header, footer, date-time and slide-number areas of one page as the declarations and the display flags of its style give them (FR-ODP-201).</summary>
/// <param name="slideNumberVisible">Whether <c>presentation:display-page-number</c> is true.</param>
/// <param name="footerVisible">Whether <c>presentation:display-footer</c> is true.</param>
/// <param name="dateTimeVisible">Whether <c>presentation:display-date-time</c> is true.</param>
/// <param name="headerVisible">Whether <c>presentation:display-header</c> is true.</param>
/// <param name="footerText">The text of the footer declaration the page uses, or <see langword="null"/>.</param>
/// <param name="headerText">The text of the header declaration the page uses, or <see langword="null"/>.</param>
/// <param name="dateTime">The date and time declaration the page uses, or <see langword="null"/>.</param>
internal sealed class OdfPageHeaderFooter(
    bool slideNumberVisible,
    bool footerVisible,
    bool dateTimeVisible,
    bool headerVisible,
    string? footerText,
    string? headerText,
    OdfPageDateTime? dateTime)
{
    public bool SlideNumberVisible { get; } = slideNumberVisible;

    public bool FooterVisible { get; } = footerVisible;

    public bool DateTimeVisible { get; } = dateTimeVisible;

    public bool HeaderVisible { get; } = headerVisible;

    public string? FooterText { get; } = footerText;

    public string? HeaderText { get; } = headerText;

    public OdfPageDateTime? DateTime { get; } = dateTime;
}

/// <summary>
/// Maps the hyperlinks and the fields of ODF text to the text model, and the header, footer and date-time declarations of a presentation to the
/// values of a page (T23.08.05, FR-ODP-194, FR-ODP-200, FR-ODP-201, FR-ODP-202, FR-ODP-206): the <see cref="IOdfTextExtension.TryReadInline"/> of an
/// <see cref="OdfTextReader"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Links.</b> <c>text:a</c> gives its content to the paragraph with the link on every run (<see cref="RunProperties.ClickHyperlink"/>): an
/// <c>xlink:href</c> that starts with <c>#</c> names a slide and becomes a slide jump, any other value a link to the URL as written (unsafe schemes
/// are kept, like the PPTX loader keeps them, because the library does not follow links); <c>office:title</c> is the tooltip, and
/// <c>office:target-frame-name</c> (else <c>xlink:show="new"</c> as <c>_blank</c>) the target frame. <c>text:style-name</c> formats the link text
/// like a span. The slide of a jump may not be read yet: the link is then a link to the URL <c>#&lt;name&gt;</c> until
/// <see cref="ResolveSlideLinks"/> finds the slide (PS2306 for a name no slide has). A link without an address can have an event listener, which is how
/// PowerPoint writes a jump to the next, previous, first, last or last viewed slide and the end of the show.
/// </para>
/// <para>
/// <b>Fields.</b> <c>text:page-number</c> and <c>presentation:date-time</c>, <c>presentation:header</c> and <c>presentation:footer</c> become
/// <see cref="TextField"/>s; <c>text:date</c> and <c>text:time</c> too unless <c>text:fixed</c> is true, when they are plain text. The format of a
/// date or time field is the model format (<c>datetime1</c> to <c>datetime13</c>) whose components are nearest to the data style the field
/// names (<see cref="SelectDateTimeFormat"/>); the data style name stays as a preserved attribute of the field. <c>text:page-count</c> and the
/// document information, statistic, variable and reference fields become a run with their current text, and the element stays with the run as
/// preserved content (PS2325, FR-ODP-200); fields the mapper does not know are left to the reader.
/// </para>
/// <para>
/// <b>Declarations.</b> <see cref="TryReadDeclaration"/> collects <c>presentation:header-decl</c>, <c>presentation:footer-decl</c> and
/// <c>presentation:date-time-decl</c>; <see cref="ResolveHeaderFooter"/> gives the values of the page that names them.
/// </para>
/// <para>
/// The mapper forwards <see cref="IOdfTextExtension.FormatParagraph"/>, <see cref="IOdfTextExtension.FormatRun"/> and the inline elements it does not
/// handle to a formatting extension (usually <see cref="OdfTextPropertiesMapper"/>), so that one object serves as the reader's extension. A mapper
/// belongs to one operation and one thread.
/// </para>
/// </remarks>
internal sealed class OdfFieldMapper : IOdfTextExtension
{
    private const string PageNumber = "page-number";

    // The fields whose current text is what the standard keeps of them; the element stays with the run (FR-ODP-200).
    private static readonly HashSet<string> s_documentFields = new(StringComparer.Ordinal)
    {
        "page-count", "title", "subject", "description", "keywords", "author-name", "author-initials", "initial-creator", "creator",
        "creation-date", "creation-time", "modification-date", "modification-time", "print-date", "print-time", "printed-by",
        "editing-cycles", "editing-duration", "file-name", "template-name", "user-defined", "chapter",
        "object-count", "table-count", "image-count", "paragraph-count", "word-count", "character-count",
        "variable-get", "user-field-get", "expression", "sequence", "page-variable-get", "bookmark-ref", "reference-ref", "note-ref",
        "sequence-ref", "conditional-text", "placeholder", "sender-firstname", "sender-lastname", "sender-initials", "sender-title",
        "sender-position", "sender-email", "sender-phone-private", "sender-fax", "sender-company", "sender-phone-work", "sender-street",
        "sender-city", "sender-postal-code", "sender-country", "sender-state-or-province",
    };

    // Table of the model's date and time formats (the patterns of spec 07 section 3.4): what each one shows.
    private static readonly FormatTarget[] s_targets =
    [
        new(1, true, false, true, 1, 4, false, false, false, false),
        new(2, true, true, true, 3, 4, false, false, false, false),
        new(3, true, false, true, 3, 4, true, false, false, false),
        new(4, true, false, true, 3, 4, false, false, false, false),
        new(5, true, false, true, 2, 2, true, false, false, false),
        new(6, true, false, false, 3, 2, false, false, false, false),
        new(7, true, false, false, 2, 2, false, false, false, false),
        new(8, true, false, true, 1, 4, false, true, true, false),
        new(9, true, false, true, 1, 4, false, true, true, true),
        new(10, false, false, false, 0, 0, false, true, false, false),
        new(11, false, false, false, 0, 0, false, true, false, true),
        new(12, false, false, false, 0, 0, false, true, true, false),
        new(13, false, false, false, 0, 0, false, true, true, true),
    ];

    private readonly OperationScope _scope;
    private readonly OdfLoadReportBuilder _losses;
    private readonly OdfPreservationCapture _capture;
    private readonly StyleNameMemory _names;
    private readonly OdfStyleIndex? _styles;
    private readonly OdfStyleSource _source;
    private readonly string? _partName;
    private readonly IOdfTextExtension? _formatting;
    private readonly Func<string, Slide?>? _slides;
    private readonly List<PendingLink> _pending = [];
    private Jump? _jump;
    private readonly Dictionary<string, string> _headers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _footers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeDeclaration> _dateTimes = new(StringComparer.Ordinal);
    private long _declaredBytes;

    /// <summary>Initializes a mapper for the text of one part.</summary>
    /// <param name="scope">The operation scope: limits, diagnostics and cancellation.</param>
    /// <param name="capture">The preservation capture of the part, the same instance as the text reader's.</param>
    /// <param name="names">The style name memory of the part, the same instance as the text reader's.</param>
    /// <param name="styles">The styles of the document, for the data styles of date and time fields, or <see langword="null"/> when there are none.</param>
    /// <param name="source">The file the text is in: automatic styles are scoped to it.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <param name="formatting">The extension that formats paragraphs and runs and reads the elements this mapper does not handle, or <see langword="null"/> for none.</param>
    /// <param name="slides">Finds the slide of a page name when the link is read, or <see langword="null"/> when the slides are not known yet (see <see cref="ResolveSlideLinks"/>).</param>
    /// <param name="losses">Where approximations are reported, or <see langword="null"/> for the diagnostics of the scope alone.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/>, <paramref name="capture"/> or <paramref name="names"/> is <see langword="null"/>.</exception>
    public OdfFieldMapper(
        OperationScope scope,
        OdfPreservationCapture capture,
        StyleNameMemory names,
        OdfStyleIndex? styles = null,
        OdfStyleSource source = OdfStyleSource.Content,
        string? partName = null,
        IOdfTextExtension? formatting = null,
        Func<string, Slide?>? slides = null,
        OdfLoadReportBuilder? losses = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(names);
        _scope = scope;
        _losses = losses ?? new OdfLoadReportBuilder(scope, enabled: false);
        _capture = capture;
        _names = names;
        _styles = styles;
        _source = source;
        _partName = partName;
        _formatting = formatting;
        _slides = slides;
    }

    /// <summary>Gets a value indicating whether the markers of PowerSharp are read.</summary>
    public bool UsesMarkers { get; init; }

    /// <summary>Gets the number of links to slides that still wait for <see cref="ResolveSlideLinks"/>.</summary>
    public int PendingLinkCount => _pending.Count;

    /// <inheritdoc/>
    public void FormatParagraph(Paragraph paragraph, in OdfParagraphStyleRefs refs)
    {
        _formatting?.FormatParagraph(paragraph, in refs);
    }

    /// <inheritdoc/>
    public void FormatRun(RunProperties target, in OdfParagraphStyleRefs paragraph, IReadOnlyList<OdfSpanStyleRefs> spans)
    {
        _formatting?.FormatRun(target, in paragraph, spans);
    }

    /// <inheritdoc/>
    public bool TryReadInline(XmlReader reader, OdfInlineSink sink)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(sink);
        if (reader.NodeType == XmlNodeType.Element)
        {
            switch (OdfNamespaces.Identify(reader.NamespaceURI))
            {
                case OdfNamespace.Text:
                    if (ReadTextElement(reader, sink))
                    {
                        return true;
                    }

                    break;
                case OdfNamespace.Presentation:
                    if (ReadPresentationField(reader, sink))
                    {
                        return true;
                    }

                    break;
                case OdfNamespace.Office when _jump is not null && reader.LocalName == "event-listeners":
                    ReadJump(reader, sink, _jump);
                    return true;
            }
        }

        return _formatting?.TryReadInline(reader, sink) ?? false;
    }

    /// <summary>
    /// Finds the slides of the links that named a slide the lookup did not know when they were read. A link whose slide is found becomes a slide
    /// jump (keeping tooltip and target frame); a name that no slide has is reported (PS2306) and the link stays a link to the URL <c>#&lt;name&gt;</c>.
    /// </summary>
    /// <param name="lookup">Finds the slide of a page name, or returns <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="lookup"/> is <see langword="null"/>.</exception>
    public void ResolveSlideLinks(Func<string, Slide?> lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        foreach (PendingLink pending in _pending)
        {
            if (FindSlide(lookup, pending.Name) is { } slide)
            {
                pending.Properties.ClickHyperlink = Hyperlink.ToSlide(slide) with { Tooltip = pending.Tooltip, TargetFrame = pending.Frame };
            }
            else
            {
                _scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, pending.Location, deduplicationKey: "odf.link.slide:" + pending.Name);
            }
        }

        _pending.Clear();
    }

    /// <summary>
    /// Reads a <c>presentation:header-decl</c>, <c>presentation:footer-decl</c> or <c>presentation:date-time-decl</c> the reader is on, and keeps what
    /// <see cref="ResolveHeaderFooter"/> needs.
    /// </summary>
    /// <param name="reader">The reader, on an element. It ends on the node after the element when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the element is one of the three declarations and was consumed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The declarations hold more text than the text limit allows (PS0511).</exception>
    public bool TryReadDeclaration(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (reader.NodeType != XmlNodeType.Element || !OdfNamespaces.IsElement(reader, OdfNamespace.Presentation, reader.LocalName))
        {
            return false;
        }

        string kind = reader.LocalName;
        if (kind is not ("header-decl" or "footer-decl" or "date-time-decl"))
        {
            return false;
        }

        DiagnosticLocation? location = Locate(reader);
        string? name = OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "name");
        string? source = OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "source");
        string? dataStyle = OdfNamespaces.GetAttribute(reader, OdfNamespace.Style, "data-style-name");
        string text = ReadFieldText(reader, location);
        if (string.IsNullOrEmpty(name))
        {
            OdfValueSupport.ReportInvalid(_scope, "presentation:name", location);
            return true;
        }

        CountDeclaration(name.Length + text.Length + (dataStyle?.Length ?? 0) + 32, location);
        bool added;
        switch (kind)
        {
            case "header-decl":
                added = _headers.TryAdd(name, text);
                break;
            case "footer-decl":
                added = _footers.TryAdd(name, text);
                break;
            default:
                bool isFixed = true;
                if (source is not null)
                {
                    string trimmed = source.Trim();
                    if (string.Equals(trimmed, "current-date", StringComparison.Ordinal))
                    {
                        isFixed = false;
                    }
                    else if (!string.Equals(trimmed, "fixed", StringComparison.Ordinal))
                    {
                        OdfValueSupport.ReportInvalid(_scope, "presentation:source", location);
                    }
                }

                added = _dateTimes.TryAdd(name, new DateTimeDeclaration(isFixed, text, string.IsNullOrEmpty(dataStyle) ? null : dataStyle, location));
                break;
        }

        if (!added)
        {
            _scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.decl:" + kind + ":" + name);
        }

        return true;
    }

    /// <summary>Gives the header, footer and date-time values of a page: the declarations it names and the display flags of its style.</summary>
    /// <param name="useHeaderName"><c>presentation:use-header-name</c> of the page, or <see langword="null"/>.</param>
    /// <param name="useFooterName"><c>presentation:use-footer-name</c> of the page, or <see langword="null"/>.</param>
    /// <param name="useDateTimeName"><c>presentation:use-date-time-name</c> of the page, or <see langword="null"/>.</param>
    /// <param name="pageLayers">The places of the page's drawing-page style (the page's automatic style, its parents, the master page's style) for the display flags, or <see langword="null"/> when there is none: ODF's default, true, applies.</param>
    /// <param name="location">Where the page is, for the report of a declaration that does not exist (PS2306), or <see langword="null"/>.</param>
    /// <returns>The values.</returns>
    public OdfPageHeaderFooter ResolveHeaderFooter(string? useHeaderName, string? useFooterName, string? useDateTimeName, OdfStyleLayers? pageLayers, DiagnosticLocation? location = null)
    {
        string? header = null;
        if (!string.IsNullOrEmpty(useHeaderName) && !_headers.TryGetValue(useHeaderName, out header))
        {
            ReportMissingDeclaration("header", useHeaderName, location);
        }

        string? footer = null;
        if (!string.IsNullOrEmpty(useFooterName) && !_footers.TryGetValue(useFooterName, out footer))
        {
            ReportMissingDeclaration("footer", useFooterName, location);
        }

        OdfPageDateTime? dateTime = null;
        if (!string.IsNullOrEmpty(useDateTimeName))
        {
            if (_dateTimes.TryGetValue(useDateTimeName, out DateTimeDeclaration? declaration))
            {
                TextFieldKind format = declaration.IsFixed ? TextFieldKind.DateTime : ChooseFieldType(declaration.DataStyleName, false, declaration.Location ?? location);
                dateTime = new OdfPageDateTime(declaration.IsFixed, declaration.IsFixed ? declaration.Text : null, format, declaration.DataStyleName);
            }
            else
            {
                ReportMissingDeclaration("date-time", useDateTimeName, location);
            }
        }

        return new OdfPageHeaderFooter(
            DisplayFlag(pageLayers, "display-page-number", location),
            DisplayFlag(pageLayers, "display-footer", location),
            DisplayFlag(pageLayers, "display-date-time", location),
            DisplayFlag(pageLayers, "display-header", location),
            footer,
            header,
            dateTime);
    }

    /// <summary>
    /// Selects the model date and time format (<c>datetime1</c> to <c>datetime13</c>, FR-ODP-206) whose components are nearest to a data style: the
    /// weekday, day, month (as number, abbreviated or full name), year (two or four digits), their order, the hours (12 or 24 hour clock), minutes and
    /// seconds are compared; a difference in whether there is a date or a time outweighs all others, and the lowest number wins a tie.
    /// </summary>
    /// <param name="description">The date or time style.</param>
    /// <param name="distance">0 when the model format shows exactly the components of the style; greater when it is an approximation.</param>
    /// <returns>The format number, 1 to 13.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="description"/> is <see langword="null"/>.</exception>
    public static int SelectDateTimeFormat(OdfDataStyleDescription description, out int distance)
    {
        ArgumentNullException.ThrowIfNull(description);
        int best = 1;
        int bestScore = int.MaxValue;
        foreach (FormatTarget target in s_targets)
        {
            int score = target.DistanceTo(description);
            if (score < bestScore)
            {
                best = target.Number;
                bestScore = score;
            }
        }

        distance = bestScore;
        return best;
    }

    // ---- text: elements ----

    private bool ReadTextElement(XmlReader reader, OdfInlineSink sink)
    {
        string name = reader.LocalName;
        switch (name)
        {
            case "a":
                ReadAnchor(reader, sink);
                return true;
            case PageNumber:
                ReadPageNumber(reader, sink);
                return true;
            case "date":
                ReadDateTime(reader, sink, false);
                return true;
            case "time":
                ReadDateTime(reader, sink, true);
                return true;
            default:
                if (s_documentFields.Contains(name))
                {
                    ReadDocumentField(reader, sink);
                    return true;
                }

                return false;
        }
    }

    private void ReadAnchor(XmlReader reader, OdfInlineSink sink)
    {
        DiagnosticLocation? location = sink.Locate(reader);
        string? href = OdfNamespaces.GetAttribute(reader, OdfNamespace.Xlink, "href");
        string? title = OdfNamespaces.GetAttribute(reader, OdfNamespace.Office, "title");
        string? frame = OdfNamespaces.GetAttribute(reader, OdfNamespace.Office, "target-frame-name");
        string? show = OdfNamespaces.GetAttribute(reader, OdfNamespace.Xlink, "show");
        string? styleName = OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, "style-name");
        if (OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, "visited-style-name") is { Length: > 0 })
        {
            _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.text.visitedStyle");
        }

        string? target = string.IsNullOrWhiteSpace(frame) ? (string.Equals(show?.Trim(), "new", StringComparison.Ordinal) ? "_blank" : null) : frame.Trim();
        string? tooltip = string.IsNullOrEmpty(title) ? null : title;
        string? slideName = null;
        Hyperlink? link = null;
        Jump? outer = _jump;
        Jump? jump = null;
        if (string.IsNullOrWhiteSpace(href))
        {
            jump = new Jump();
        }
        else if (href.Length > 1 && href[0] == '#')
        {
            slideName = href[1..];
            link = _slides is not null && FindSlide(_slides, slideName) is { } slide
                ? Hyperlink.ToSlide(slide) with { Tooltip = tooltip, TargetFrame = target }
                : Hyperlink.ToUrl(href, allowUnsafeScheme: true) with { Tooltip = tooltip, TargetFrame = target };
            if (link.ActionType != LinkAction.Slide && _slides is not null)
            {
                _scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.link.slide:" + slideName);
                slideName = null;
            }
        }
        else if (href.Length == 1 && href[0] == '#')
        {
            OdfValueSupport.ReportInvalid(_scope, "xlink:href", location);
        }
        else
        {
            link = Hyperlink.ToUrl(href, allowUnsafeScheme: true) with { Tooltip = tooltip, TargetFrame = target };
        }

        sink.PreserveAttributes(reader, static r => IsAnchorAttribute(r));
        List<OdfSpanStyleRefs>? linkSpans = null;
        if (!string.IsNullOrEmpty(styleName) && _formatting is not null)
        {
            linkSpans = [.. sink.Spans, new OdfSpanStyleRefs(styleName, _source, location)];
        }

        _jump = jump;
        OdfParagraphStyleRefs paragraph = sink.Paragraph;
        string? pendingName = slideName is not null && link?.ActionType == LinkAction.Url ? slideName : null;
        sink.ReadContent(reader, properties =>
        {
            if (linkSpans is not null)
            {
                _formatting!.FormatRun(properties, in paragraph, linkSpans);
            }

            if ((link ?? jump?.Action) is { } action)
            {
                properties.ClickHyperlink = jump is null ? action : action with { Tooltip = tooltip };
            }

            if (pendingName is not null)
            {
                _pending.Add(new PendingLink(properties, pendingName, tooltip, target, location));
            }
        });
        _jump = outer;
        if (jump is { Action: null })
        {
            OdfValueSupport.ReportInvalid(_scope, "xlink:href", location);
        }
    }

    // The listeners stand before the text of the link.
    private void ReadJump(XmlReader reader, OdfInlineSink sink, Jump jump)
    {
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (jump.Action is null
                && OdfNamespaces.IsElement(child, OdfNamespace.Presentation, "event-listener")
                && OdfNamespaces.GetAttribute(child, OdfNamespace.Script, "event-name") is "dom:click" or "click" or "on-click"
                && OdfActionMap.TryGet(OdfNamespaces.GetAttribute(child, OdfNamespace.Presentation, "action"), out OdfActionKind kind, out Hyperlink? action)
                && kind == OdfActionKind.Fixed)
            {
                jump.Action = action;
            }
            else
            {
                _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, sink.Locate(child), deduplicationKey: "odf.listener");
            }

            child.Skip();
        });
    }

    private void ReadPageNumber(XmlReader reader, OdfInlineSink sink)
    {
        DiagnosticLocation? location = sink.Locate(reader);
        if (ReadMarkedText(reader, sink, location))
        {
            return;
        }

        string? select = OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, "select-page");
        string? adjust = OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, "page-adjust");
        bool approximated = select is not null && !string.Equals(select.Trim(), "current", StringComparison.Ordinal);
        if (adjust is not null)
        {
            if (!OdfNumber.TryParseInt32(adjust.AsSpan().Trim(), out int shift))
            {
                OdfValueSupport.ReportInvalid(_scope, "text:page-adjust", location);
            }
            else if (shift != 0)
            {
                approximated = true;
            }
        }

        if (approximated)
        {
            _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.field.pageNumber");
        }

        var field = new TextField(TextFieldKind.SlideNumber);
        _ = _capture.CaptureAttributes(reader, field, static r => IsTextAttribute(r, "select-page") || IsTextAttribute(r, "page-adjust"));
        _ = _names.Record(field, OdfNamespace.Text, "select-page", select);
        AddField(reader, sink, field, location);
    }

    private void ReadDateTime(XmlReader reader, OdfInlineSink sink, bool time)
    {
        DiagnosticLocation? location = sink.Locate(reader);
        string? fixedText = OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, "fixed");
        if (fixedText is not null)
        {
            if (!OdfBoolean.TryParse(fixedText.AsSpan().Trim(), out bool isFixed))
            {
                OdfValueSupport.ReportInvalid(_scope, "text:fixed", location);
            }
            else if (isFixed)
            {
                // A fixed date or time is the text it shows (FR-ODP-202).
                sink.ReadContent(reader);
                return;
            }
        }

        string? dataStyle = OdfNamespaces.GetAttribute(reader, OdfNamespace.Style, "data-style-name");
        var field = new TextField(ChooseFieldType(dataStyle, time, location));
        _ = _names.Record(field, OdfNamespace.Style, "data-style-name", dataStyle);
        _ = _capture.CaptureAttributes(reader, field, static r => IsTextAttribute(r, "fixed") || IsStyleAttribute(r, "data-style-name"));
        AddField(reader, sink, field, location);
    }

    private void ReadDocumentField(XmlReader reader, OdfInlineSink sink)
    {
        DiagnosticLocation? location = sink.Locate(reader);
        string name = reader.LocalName;
        PreservedInline kept = sink.PreserveElement(reader);
        string text = Clean(TextOfPayload(kept.Payload, location));
        sink.CountText(text.Length, location);
        var run = new Run(text);
        FormatItem(run.Properties, run, sink);
        run.Preserved.Add(kept.Payload.WithAnchor(PreservedAnchor.BeforeChild(0)));
        sink.Add(run);
        _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.field." + name);
    }

    // ---- presentation: fields ----

    private bool ReadPresentationField(XmlReader reader, OdfInlineSink sink)
    {
        TextFieldKind type;
        switch (reader.LocalName)
        {
            case "date-time":
                type = TextFieldKind.DateTime;
                break;
            case "header":
                type = TextFieldKind.Header;
                break;
            case "footer":
                type = TextFieldKind.Footer;
                break;
            default:
                return false;
        }

        DiagnosticLocation? location = sink.Locate(reader);
        if (ReadMarkedText(reader, sink, location))
        {
            return true;
        }

        if (UsesMarkers && type == TextFieldKind.DateTime
            && int.TryParse(OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "format"), NumberStyles.None, CultureInfo.InvariantCulture, out int format) && format is >= 1 and <= 13)
        {
            type = TextFieldKind.DateTimeFormat(format);
        }

        var field = new TextField(type);
        _ = _capture.CaptureAttributes(reader, field);
        AddField(reader, sink, field, location);
        return true;
    }

    // ---- Shared ----

    // The master page had this text, or nothing, where ODF has only the field: the span around the field then gives the look of the empty paragraph.
    private bool ReadMarkedText(XmlReader reader, OdfInlineSink sink, DiagnosticLocation? location)
    {
        if (!UsesMarkers || OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "text") is not { } marked)
        {
            return false;
        }

        _ = ReadFieldText(reader, location);
        string text = Clean(marked);
        if (text.Length == 0)
        {
            // The next save must write the field again, and not the empty paragraph that is left of it.
            _names.OtherStyles?.Invoke(sink.Target);
            return true;
        }

        sink.CountText(text.Length, location);
        var run = new Run(text);
        FormatItem(run.Properties, run, sink);
        sink.Add(run);
        return true;
    }

    // Reads the content of the field element as its cached text and adds the field.
    private void AddField(XmlReader reader, OdfInlineSink sink, TextField field, DiagnosticLocation? location)
    {
        string text = Clean(ReadFieldText(reader, location));
        sink.CountText(text.Length, location);
        field.CachedText = text;
        FormatItem(field.Properties, field, sink);
        sink.Add(field);
    }

    private void FormatItem(RunProperties properties, InlineItem item, OdfInlineSink sink)
    {
        OdfParagraphStyleRefs paragraph = sink.Paragraph;
        IReadOnlyList<OdfSpanStyleRefs> spans = sink.Spans;
        if (spans.Count > 0)
        {
            _ = _names.RecordSpan(item, spans[^1]);
            if (spans.Count > 1)
            {
                _names.OtherStyles?.Invoke(item);
            }
        }

        _formatting?.FormatRun(properties, in paragraph, spans);
        sink.Decorate(properties);
    }

    private TextFieldKind ChooseFieldType(string? dataStyleName, bool time, DiagnosticLocation? location)
    {
        if (!string.IsNullOrEmpty(dataStyleName)
            && _styles is not null
            && DataStyleReader.TryReadReferenced(_styles, dataStyleName, _source, _scope, location, out OdfDataStyleDescription description))
        {
            int number = SelectDateTimeFormat(description, out int distance);
            if (distance != 0)
            {
                _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.field.dateFormat");
            }

            return TextFieldKind.DateTimeFormat(number);
        }

        // No (readable) data style: the model's default date format, or the time with seconds.
        return time ? TextFieldKind.DateTimeFormat(11) : TextFieldKind.DateTime;
    }

    private bool DisplayFlag(OdfStyleLayers? layers, string localName, DiagnosticLocation? location)
    {
        if (layers is null)
        {
            return true;
        }

        var property = new OdfPropertySpec(OdfPropertyGroup.DrawingPage, OdfNamespace.Presentation, localName, OdfValueKind.Boolean, "true");
        if (!layers.TryResolve(property, out OdfEmittedValue value))
        {
            return true;
        }

        if (OdfBoolean.TryParse(value.Value.AsSpan().Trim(), out bool flag))
        {
            return flag;
        }

        OdfValueSupport.ReportInvalid(_scope, "presentation:" + localName, location);
        return true;
    }

    private void ReportMissingDeclaration(string kind, string name, DiagnosticLocation? location)
    {
        _scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.decl.use:" + kind + ":" + name);
    }

    private void CountDeclaration(long bytes, DiagnosticLocation? location)
    {
        long max = _scope.Limits.MaxTextLength;
        _declaredBytes = bytes > long.MaxValue - _declaredBytes ? long.MaxValue : _declaredBytes + bytes;
        if (_declaredBytes > max)
        {
            _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxTextLength, max, _declaredBytes, location);
        }
    }

    private DiagnosticLocation? Locate(XmlReader reader)
    {
        if (reader is IXmlLineInfo info && info.HasLineInfo())
        {
            return new DiagnosticLocation(PartName: _partName, Line: info.LineNumber, Column: info.LinePosition);
        }

        return _partName is null ? null : new DiagnosticLocation(PartName: _partName);
    }

    /// <summary>Finds the slide that a link names, by the name as written and then with its escapes decoded.</summary>
    /// <param name="lookup">Finds a slide by the name of its page.</param>
    /// <param name="name">The name after the <c>#</c>.</param>
    /// <returns>The slide, or <see langword="null"/>.</returns>
    internal static Slide? FindSlide(Func<string, Slide?> lookup, string name)
    {
        string trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (lookup(trimmed) is { } exact)
        {
            return exact;
        }

        string decoded = Uri.UnescapeDataString(trimmed);
        return !string.Equals(decoded, trimmed, StringComparison.Ordinal) ? lookup(decoded) : null;
    }

    // A control character or a separator that a run cannot hold becomes a space; an unpaired surrogate or a character XML forbids, U+FFFD.
    private static string Clean(string text)
    {
        StringBuilder? fixedText = null;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            char replacement = c;
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
                continue;
            }

            if (c is '\n' or '\r' or '\u000B' or '\u2028' or '\u2029')
            {
                replacement = ' ';
            }
            else if (!XmlConvert.IsXmlChar(c))
            {
                replacement = '\uFFFD';
            }

            if (replacement != c)
            {
                fixedText ??= new StringBuilder(text, 0, i, text.Length);
            }

            _ = fixedText?.Append(replacement);
        }

        return fixedText?.ToString() ?? text;
    }

    private static bool IsAnchorAttribute(XmlReader reader)
    {
        return reader.LocalName switch
        {
            "href" or "type" or "show" or "actuate" => OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Xlink,
            "title" or "target-frame-name" => OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Office,
            "style-name" or "visited-style-name" => OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Text,
            _ => false,
        };
    }

    private static bool IsTextAttribute(XmlReader reader, string localName)
    {
        return string.Equals(reader.LocalName, localName, StringComparison.Ordinal) && OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Text;
    }

    private static bool IsStyleAttribute(XmlReader reader, string localName)
    {
        return string.Equals(reader.LocalName, localName, StringComparison.Ordinal) && OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Style;
    }

    // ---- The text of a field element ----

    // Reads the element the reader is on as the text it shows and leaves the reader on the node after it. White space collapses as in a paragraph;
    // text:s, text:tab and text:line-break give their spaces and tabs.
    private string ReadFieldText(XmlReader reader, DiagnosticLocation? location)
    {
        var builder = new FieldText(TextLimits.MaxRunLength);
        int depth = reader.Depth;
        bool empty = reader.IsEmptyElement;
        _ = reader.Read();
        if (empty)
        {
            return string.Empty;
        }

        while (!reader.EOF)
        {
            XmlNodeType type = reader.NodeType;
            if (type == XmlNodeType.EndElement && reader.Depth <= depth)
            {
                _ = reader.Read();
                break;
            }

            switch (type)
            {
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    builder.AddCharacters(reader.Value);
                    break;
                case XmlNodeType.Element:
                    if (OdfNamespaces.IsElement(reader, OdfNamespace.Text, "s"))
                    {
                        int count = 1;
                        if (OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, "c") is { } c
                            && (!OdfNumber.TryParseInt32(c.AsSpan().Trim(), out count) || count < 0))
                        {
                            OdfValueSupport.ReportInvalid(_scope, "text:c", location);
                            count = 1;
                        }

                        builder.AddLiteral(' ', count);
                    }
                    else if (OdfNamespaces.IsElement(reader, OdfNamespace.Text, "tab"))
                    {
                        builder.AddLiteral('\t', 1);
                    }
                    else if (OdfNamespaces.IsElement(reader, OdfNamespace.Text, "line-break"))
                    {
                        builder.AddLiteral(' ', 1);
                    }

                    break;
            }

            _ = reader.Read();
        }

        return builder.ToString();
    }

    // The text of a preserved element: its XML is read again, with the declarations that were made outside it.
    private string TextOfPayload(PreservedPayload payload, DiagnosticLocation? location)
    {
        if (payload.Text is not { Length: > 0 } xml)
        {
            return string.Empty;
        }

        var wrapped = new StringBuilder("<w");
        foreach (PreservedNamespace declaration in payload.Namespaces)
        {
            _ = wrapped.Append(declaration.Prefix.Length == 0 ? " xmlns=\"" : " xmlns:" + declaration.Prefix + "=\"")
                .Append(System.Security.SecurityElement.Escape(declaration.NamespaceUri)).Append('"');
        }

        _ = wrapped.Append('>').Append(xml).Append("</w>");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(wrapped.ToString()), writable: false);
        using XmlReader inner = OdfXmlReaderFactory.Create(stream, _scope, _partName);
        if (inner.MoveToContent() != XmlNodeType.Element || !inner.Read() || inner.MoveToContent() != XmlNodeType.Element)
        {
            return string.Empty;
        }

        return ReadFieldText(inner, location);
    }

    private sealed class FieldText(int max)
    {
        private readonly StringBuilder _text = new();
        private bool _pendingSpace;

        public void AddCharacters(string characters)
        {
            foreach (char c in characters)
            {
                if (c is ' ' or '\t' or '\r' or '\n' or '\u000B' or '\u2028' or '\u2029')
                {
                    _pendingSpace = _text.Length > 0;
                    continue;
                }

                if (_pendingSpace)
                {
                    Append(' ');
                    _pendingSpace = false;
                }

                Append(c);
            }
        }

        public void AddLiteral(char c, int count)
        {
            if (_pendingSpace)
            {
                Append(' ');
                _pendingSpace = false;
            }

            for (int i = 0; i < count && _text.Length < max; i++)
            {
                Append(c);
            }
        }

        public override string ToString()
        {
            // Never end on half of a surrogate pair that the limit cut.
            if (_text.Length > 0 && char.IsHighSurrogate(_text[^1]))
            {
                _ = _text.Remove(_text.Length - 1, 1);
            }

            return _text.ToString();
        }

        private void Append(char c)
        {
            if (_text.Length < max)
            {
                _ = _text.Append(c);
            }
        }
    }

    private sealed class PendingLink(RunProperties properties, string name, string? tooltip, string? frame, DiagnosticLocation? location)
    {
        public RunProperties Properties { get; } = properties;

        public string Name { get; } = name;

        public string? Tooltip { get; } = tooltip;

        public string? Frame { get; } = frame;

        public DiagnosticLocation? Location { get; } = location;
    }

    private sealed class DateTimeDeclaration(bool isFixed, string text, string? dataStyleName, DiagnosticLocation? location)
    {
        public bool IsFixed { get; } = isFixed;

        public string Text { get; } = text;

        public string? DataStyleName { get; } = dataStyleName;

        public DiagnosticLocation? Location { get; } = location;
    }

    /// <summary>What one model date and time format shows.</summary>
    private readonly struct FormatTarget(
        int number,
        bool hasDate,
        bool weekday,
        bool day,
        int monthClass,
        int yearDigits,
        bool dayFirst,
        bool hasTime,
        bool twelveHour,
        bool seconds)
    {
        public int Number { get; } = number;

        public bool HasDate { get; } = hasDate;

        public bool Weekday { get; } = weekday;

        public bool Day { get; } = day;

        public int MonthClass { get; } = monthClass;

        public int YearDigits { get; } = yearDigits;

        public bool DayFirst { get; } = dayFirst;

        public bool HasTime { get; } = hasTime;

        public bool TwelveHour { get; } = twelveHour;

        public bool Seconds { get; } = seconds;

        public int DistanceTo(OdfDataStyleDescription style)
        {
            int score = 0;
            if (style.HasDate != HasDate)
            {
                score += 100;
            }

            if (style.HasTime != HasTime)
            {
                score += 100;
            }

            if (HasDate)
            {
                score += (style.Weekday != OdfWeekdayForm.None) != Weekday ? 8 : 0;
                score += (style.Day != OdfDayForm.None) != Day ? 8 : 0;
                int month = style.Month switch
                {
                    OdfMonthForm.None => 0,
                    OdfMonthForm.Number or OdfMonthForm.PaddedNumber => 1,
                    OdfMonthForm.ShortName => 2,
                    _ => 3,
                };
                score += month == 0 || MonthClass == 0 ? (month == MonthClass ? 0 : 8) : Math.Abs(month - MonthClass) * 3;
                int year = style.Year switch
                {
                    OdfYearForm.None => 0,
                    OdfYearForm.TwoDigits => 2,
                    _ => 4,
                };
                score += year == 0 || YearDigits == 0 ? (year == YearDigits ? 0 : 8) : (year == YearDigits ? 0 : 2);
                if (style.Day != OdfDayForm.None && style.Month != OdfMonthForm.None && Day && MonthClass != 0 && DayBeforeMonth(style) != DayFirst)
                {
                    score += 1;
                }

                // Every model format has the year last.
                if (style.Year != OdfYearForm.None && YearFirst(style))
                {
                    score += 1;
                }
            }

            if (HasTime && style.HasTime)
            {
                score += style.HasSeconds != Seconds ? 4 : 0;
                score += style.IsTwelveHour != TwelveHour ? 3 : 0;
            }

            return score;
        }

        private static bool YearFirst(OdfDataStyleDescription style)
        {
            int year = -1;
            int other = -1;
            for (int i = 0; i < style.Components.Count; i++)
            {
                OdfDateTimeComponentKind kind = style.Components[i].Kind;
                if (kind == OdfDateTimeComponentKind.Year && year < 0)
                {
                    year = i;
                }
                else if (kind is OdfDateTimeComponentKind.Month or OdfDateTimeComponentKind.Day && other < 0)
                {
                    other = i;
                }
            }

            return other >= 0 && year >= 0 && year < other;
        }

        private static bool DayBeforeMonth(OdfDataStyleDescription style)
        {
            int day = -1;
            int month = -1;
            for (int i = 0; i < style.Components.Count; i++)
            {
                if (style.Components[i].Kind == OdfDateTimeComponentKind.Day && day < 0)
                {
                    day = i;
                }
                else if (style.Components[i].Kind == OdfDateTimeComponentKind.Month && month < 0)
                {
                    month = i;
                }
            }

            return day < month;
        }
    }

    // What the event listener of a link without an address does.
    private sealed class Jump
    {
        public Hyperlink? Action { get; set; }
    }
}
