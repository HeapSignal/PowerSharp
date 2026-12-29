// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Meta;

/// <summary>Reads <c>office:meta</c> into the document properties by table 5.14 (FR-ODP-324, FR-ODP-325).</summary>
/// <remarks>
/// <para>
/// <c>meta:document-statistic</c>, <c>meta:printed-by</c>, <c>meta:hyperlink-behaviour</c>, <c>meta:auto-reload</c> and what the table does not list are
/// preserved with the core properties, where the writer finds them. No link is followed.
/// </para>
/// <para>
/// A user-defined property keeps its <c>meta:value-type</c> when the model has no type of its own for it (<c>percentage</c>, <c>currency</c>, <c>time</c>).
/// A value that does not fit its type is kept as a string and reported as PS2308. LibreOffice leaves the type out for a string.
/// </para>
/// </remarks>
internal sealed class OdfMetaReader
{
    private const string KeywordSeparator = "; ";
    private const string PartName = "meta.xml";

    private readonly OperationScope _scope;
    private readonly OdfPreservationCapture _capture;
    private readonly StyleNameMemory _names;
    private readonly string? _partName;
    private readonly SecuritySettings? _labels;
    private readonly OdfDocumentContent? _content;
    private readonly PresentationMetadata _properties;

    /// <summary>Initializes the reader.</summary>
    /// <param name="document">The context of the document.</param>
    /// <param name="part">The context of the part, or <see langword="null"/> to create one for <c>meta.xml</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    public OdfMetaReader(OdfReadContext document, OdfPartContext? part = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        part ??= new OdfPartContext(document, OdfStyleSource.Styles, PartName);
        _scope = part.Scope;
        _capture = part.Capture;
        _names = part.Names;
        _partName = part.PartName;
        _labels = document.Presentation.RecordedSecurity;
        _content = document.Content;
        _properties = document.Presentation.Properties;
    }

    /// <summary>Initializes a reader that fills new properties, for a caller without a presentation.</summary>
    /// <param name="scope">The operation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    public OdfMetaReader(OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
        _capture = new OdfPreservationCapture(scope, new OdpLoadOptions(), PartName);
        _names = new StyleNameMemory(scope, PartName);
        _partName = PartName;
        _properties = new PresentationMetadata();
    }

    /// <summary>Gets the properties that are filled.</summary>
    public PresentationMetadata Properties => _properties;

    /// <summary>Gets whether the element has been read.</summary>
    public bool IsRead { get; private set; }

    /// <summary>Gets the producer that <c>meta:generator</c> names.</summary>
    public OdfGenerator Generator { get; private set; } = OdfGenerator.Unknown;

    /// <summary>Gets the template that <c>meta:template</c> names, or <see langword="null"/>.</summary>
    public OdfTemplateLink? Template { get; private set; }

    /// <summary>Reads the element.</summary>
    /// <param name="reader">The reader, on the start tag of <c>office:meta</c>. It ends on the node after the element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">There are more user-defined properties than <see cref="ResourceLimits.MaxCustomProperties"/> (PS0511).</exception>
    public void Read(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _properties.Custom.MaxCount = _scope.Limits.MaxCustomProperties;
        OdfXmlWalk.ReadChildren(reader, ReadChild);
        if (_labels is not null)
        {
            _ = MsipPropertyMapper.Read(_labels, _properties.Custom, labelInfoPartExists: false, _scope.Diagnostics);
        }

        IsRead = true;
    }

    private void ReadChild(XmlReader child)
    {
        _scope.Cancellation.ThrowIfCancellationRequested();
        CoreProperties core = _properties.Core;
        ExtendedProperties extended = _properties.Extended;
        switch (OdfNamespaces.Identify(child.NamespaceURI), child.LocalName)
        {
            case (OdfNamespace.Dc, "title"):
                core.Title = Text(child);
                break;
            case (OdfNamespace.Dc, "subject"):
                core.Subject = Text(child);
                break;
            case (OdfNamespace.Dc, "description"):
                core.Description = Text(child);
                break;
            case (OdfNamespace.Dc, "creator"):
                core.LastModifiedBy = Text(child);
                break;
            case (OdfNamespace.Dc, "language"):
                core.Language = Text(child);
                break;
            case (OdfNamespace.Dc, "date"):
                core.Modified = Date(child, "dc:date") ?? core.Modified;
                break;
            case (OdfNamespace.Meta, "initial-creator"):
                core.Creator = Text(child);
                break;
            case (OdfNamespace.Meta, "creation-date"):
                core.Created = Date(child, "meta:creation-date") ?? core.Created;
                break;
            case (OdfNamespace.Meta, "print-date"):
                core.LastPrinted = Date(child, "meta:print-date") ?? core.LastPrinted;
                break;
            case (OdfNamespace.Meta, "keyword"):
                ReadKeyword(child, core);
                break;
            case (OdfNamespace.Meta, "editing-cycles"):
                core.Revision = Text(child).Trim();
                break;
            case (OdfNamespace.Meta, "editing-duration"):
                DiagnosticLocation? location = Locate(child);
                if (OdfDuration.TryRead(Text(child), _scope, "meta:editing-duration", location, out TimeSpan duration))
                {
                    extended.TotalEditingTime = duration;
                }

                break;
            case (OdfNamespace.Meta, "template"):
                ReadTemplate(child, extended);
                break;
            case (OdfNamespace.Meta, "generator"):
                ReadGenerator(child, extended);
                break;
            case (OdfNamespace.Meta, "user-defined"):
                ReadUserDefined(child);
                break;
            default:
                _capture.CaptureElement(child, core, PreservedAnchor.PartLevel);
                break;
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

    private string Text(XmlReader child)
    {
        return OdfXmlWalk.ReadText(child, _scope, Locate(child));
    }

    private DateTimeOffset? Date(XmlReader child, string name)
    {
        DiagnosticLocation? location = Locate(child);
        return OdfDateTime.TryRead(Text(child), _scope, name, location, out OdfDateTime value) ? value.ToLocalFields() : null;
    }

    private void ReadKeyword(XmlReader child, CoreProperties core)
    {
        string keyword = Text(child).Trim();
        if (keyword.Length > 0)
        {
            core.Keywords = string.IsNullOrEmpty(core.Keywords) ? keyword : core.Keywords + KeywordSeparator + keyword;
        }
    }

    private void ReadTemplate(XmlReader child, ExtendedProperties extended)
    {
        string address = OdfNamespaces.GetAttribute(child, OdfNamespace.Xlink, "href") ?? string.Empty;
        string? name = OdfNamespaces.GetAttribute(child, OdfNamespace.Xlink, "title");
        if (string.IsNullOrEmpty(name))
        {
            name = address;
        }

        if (!string.IsNullOrEmpty(name))
        {
            extended.Template = name;
            Template = new OdfTemplateLink(name, address, OdfDocumentContent.GetExternalTarget(_content, address));
        }

        child.Skip();
    }

    private void ReadGenerator(XmlReader child, ExtendedProperties extended)
    {
        Generator = OdfGenerator.Parse(Text(child));
        if (Generator.ProductName.Length == 0)
        {
            return;
        }

        extended.Application = Generator.ProductName;
        if (Generator.Version is { } version)
        {
            // The form that the other formats want: two digits, a dot and four digits.
            extended.AppVersion = string.Create(CultureInfo.InvariantCulture, $"{version.Major % 100:D2}.{version.Minor % 10_000:D4}");
        }
    }

    private void ReadUserDefined(XmlReader child)
    {
        string? name = OdfNamespaces.GetAttribute(child, OdfNamespace.Meta, "name");
        if (string.IsNullOrEmpty(name) || name.Length > CustomPropertyList.MaxNameLength)
        {
            _capture.CaptureElement(child, _properties.Core, PreservedAnchor.PartLevel);
            return;
        }

        if (_properties.Custom.Contains(name))
        {
            var holder = new VectorShape();
            _capture.CaptureElement(child, holder, PreservedAnchor.PartLevel);
            _properties.Custom.PreserveDuplicate(holder.Preserved[0], _scope.Diagnostics);
            return;
        }

        DiagnosticLocation? location = Locate(child);
        string type = OdfNamespaces.GetAttribute(child, OdfNamespace.Meta, "value-type")?.Trim() ?? "string";
        string text = Text(child);
        PropertyValue? value = Convert(type, text, location);
        CustomProperty property = _properties.Custom.AddLoaded(name, value ?? PropertyValue.From(text), pid: null, linkTarget: null);
        if (value is not null && type is "percentage" or "currency" or "time")
        {
            _ = _names.Record(property, OdfNamespace.Meta, "value-type", type);
        }
    }

    // The typed value, or null when the text does not fit the type (PS2308).
    private PropertyValue? Convert(string type, string text, DiagnosticLocation? location)
    {
        switch (type)
        {
            case "string":
                return PropertyValue.From(text);
            case "float" or "percentage" or "currency" when OdfNumber.TryParseDouble(text, out double number):
                return PropertyValue.From(number);
            case "boolean" when OdfBoolean.TryParse(text, out bool flag):
                return PropertyValue.From(flag);
            case "date" when OdfDateTime.TryParse(text, out OdfDateTime date) && date.ToLocalFields() is { } moment:
                return PropertyValue.From(moment);
            case "time" when OdfDuration.TryParse(text, out _):
                return PropertyValue.From(text.Trim());
            default:
                OdfValueSupport.ReportInvalid(_scope, "meta:user-defined", location);
                return null;
        }
    }
}
