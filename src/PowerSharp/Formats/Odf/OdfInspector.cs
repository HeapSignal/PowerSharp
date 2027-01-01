// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formats.Odf.Meta;
using PowerSharp.Formats.Odf.Scripts;
using PowerSharp.Formats.Odf.Signatures;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;

namespace PowerSharp.Formats.Odf;

/// <summary>
/// Inspects ODP, OTP and FODP files (FR-DOM-305, FR-DOM-306): the slides are the <c>draw:page</c> elements of the content, the slide size is that of the first master page and the macros are the
/// files and the element that <see cref="OdfMacroPreserver"/> keeps, as in a load; the document properties come from <c>office:meta</c> alone.
/// </summary>
/// <remarks>
/// <para>
/// An OpenDocument file has all its slides in one XML stream, so that stream is read to its end; the content of the pages is skipped unless the content summary is asked for. Of an encrypted file only
/// the properties can be read: without a password when <c>meta.xml</c> is in the open, else with it (FR-DOM-308). Only that part is decrypted.
/// </para>
/// <para>
/// The content summary (FR-DOM-309) counts the hidden slides, the pages with notes, the annotations of the pages, the references of the pages to something outside the document (each use, not each
/// target) and the OLE objects (<c>draw:object-ole</c>). OpenDocument has no custom XML parts.
/// </para>
/// </remarks>
internal sealed class OdfInspector : IPresentationInspector
{
    private const string ContentName = "content.xml";
    private const string StylesName = "styles.xml";
    private const string MetaName = "meta.xml";
    private const string DrawingPageFamily = "drawing-page";

    private static readonly DocumentFormat[] s_formats = [DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp];

    /// <summary>Gets the inspector; it has no state.</summary>
    internal static OdfInspector Instance { get; } = new();

    /// <inheritdoc />
    public IReadOnlyList<DocumentFormat> Formats => s_formats;

    /// <inheritdoc />
    public PresentationFacts Inspect(InspectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Encryption.IsEncrypted ? PresentationFacts.None : Tagged(context, InspectPlain);
    }

    /// <inheritdoc />
    public PresentationMetadata ReadProperties(InspectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Tagged(context, ReadPropertiesCore);
    }

    private static PresentationFacts InspectPlain(InspectionContext context)
    {
        var facts = new Facts(context);
        context.Source.Position = 0;
        if (context.Format == DocumentFormat.Fodp)
        {
            ReadFlat(context, facts.ReadChild);
            return facts.Complete(null, hasMacroFiles: false, isSigned: false);
        }

        using var package = OdfPackage.Open(context.Source, context.Scope);
        ReadPart(context, package, StylesName, facts.ReadChild);
        facts.Source = OdfStyleSource.Content;
        ReadPart(context, package, ContentName, facts.ReadChild);
        return facts.Complete(ContentName, HasMacroFiles(package), OdfSignatureReader.IsSigned(package));
    }

    private static PresentationMetadata ReadPropertiesCore(InspectionContext context)
    {
        var meta = new OdfMetaReader(context.Scope);
        context.Source.Position = 0;
        if (context.Format == DocumentFormat.Fodp)
        {
            ReadFlat(context, ReadMeta);
        }
        else if (context.Password is { } password)
        {
            ReadEncryptedMeta(context, password, ReadMeta);
        }
        else
        {
            using var package = OdfPackage.Open(context.Source, context.Scope);
            ReadPart(context, package, MetaName, ReadMeta);
        }

        // Of a damaged part nothing counts, as in a load.
        return meta.IsRead ? meta.Properties : new PresentationMetadata();

        void ReadMeta(XmlReader child)
        {
            // The first one counts, as in a load.
            if (!meta.IsRead && OdfNamespaces.IsElement(child, OdfNamespace.Office, "meta"))
            {
                meta.Read(child);
            }
            else
            {
                child.Skip();
            }
        }
    }

    private static void ReadEncryptedMeta(InspectionContext context, SecretValue password, Action<XmlReader> readChild)
    {
        OperationScope scope = context.Scope;
        OdfEntryCipherFactory blowfish = BlowfishCfbDecryptor.CreateFactory(scope);
        using (var whole = EncryptedPackageReader.TryOpen(context.Source, scope))
        {
            if (whole is not null)
            {
                using var blobs = new BlobStore(new BlobStoreOptions(), scope.Diagnostics);
                LoadOptions options = context.Options.ToPasswordOptions() with { Password = password, PasswordProvider = null };
                using OdfDecryptedPackage inner = whole.Decrypt(options, blobs, blowfish);
                ReadPart(context, inner.Package, MetaName, readChild);
                return;
            }
        }

        context.Source.Position = 0;
        using var package = OdfPackage.Open(context.Source, scope);
        if (!package.TryGetEntry(MetaName, out ZipPackageEntry? entry))
        {
            return;
        }

        if (!package.GetManifest().TryGetEntry(MetaName, out ManifestEntry? listed) || !listed.IsEncrypted)
        {
            ReadPart(context, package, MetaName, readChild);
            return;
        }

        using var decryptor = new OdfEntryDecryptor(password, scope, blowfish);
        using Stream content = decryptor.Open(listed, package.Zip.OpenEntry(entry));
        ReadXml(context, MetaName, () => OdfXmlReaderFactory.OpenPart(content, scope, MetaName, out _), readChild);
    }

    private static bool HasMacroFiles(OdfPackage package)
    {
        foreach (ZipPackageEntry entry in package.Zip.Entries)
        {
            if (!entry.IsFolder && entry.IsReadable && OdfMacroPreserver.IsMacroPath(entry.Name))
            {
                return true;
            }
        }

        return false;
    }

    private static void ReadPart(InspectionContext context, OdfPackage package, string name, Action<XmlReader> readChild)
    {
        if (package.TryGetEntry(name, out ZipPackageEntry? entry))
        {
            ReadXml(context, name, () => OdfXmlReaderFactory.OpenPart(package.Zip, entry, context.Scope, out _), readChild);
        }
    }

    private static void ReadFlat(InspectionContext context, Action<XmlReader> readChild)
    {
        ReadXml(context, null, () => SafeXml.CreateReader(context.Source, FlatOdfReader.XmlOptions, context.Scope, null), readChild);
    }

    // Gives each child of the root to the callback, which leaves the reader behind it.
    private static void ReadXml(InspectionContext context, string? partName, Func<XmlReader> open, Action<XmlReader> readChild)
    {
        try
        {
            using XmlReader reader = open();
            if (reader.MoveToContent() == XmlNodeType.Element)
            {
                OdfXmlWalk.ReadChildren(reader, readChild);
            }
        }
        catch (Exception exception) when (partName == MetaName && exception is (XmlException or CorruptDocumentException))
        {
            var xml = exception as XmlException;
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.PartUnreadable, OdfErrors.Locate(partName, xml?.LineNumber ?? 0, xml?.LinePosition ?? 0));
        }
        catch (XmlException exception)
        {
            OdfErrors.ThrowMalformedXml(context.Scope.Diagnostics, context.Format, partName, exception);
            throw;
        }
    }

    private static T Tagged<T>(InspectionContext context, Func<InspectionContext, T> read)
    {
        try
        {
            return read(context);
        }
        catch (PowerSharpException exception) when (OdfErrors.Tag(exception, context.Format))
        {
            throw;
        }
    }

    /// <summary>Collects the facts from the children of the roots: of <c>styles.xml</c> and then <c>content.xml</c>, or of the one root of a flat file.</summary>
    private sealed class Facts
    {
        private readonly InspectionContext _context;
        private readonly OperationScope _scope;
        private readonly OdfStyleIndex _index;
        private readonly OdfStyleResolver _resolver;
        private readonly bool _summarizes;
        private readonly Dictionary<string, bool> _hidden = new(StringComparer.Ordinal);
        private DeckSize _size = DeckSize.Default;
        private bool _hasMaster;
        private bool _hasPresentation;
        private bool _hasScripts;
        private bool _scriptsOver;
        private int _slides;
        private int _hiddenSlides;
        private int _notes;
        private int _comments;
        private int _external;
        private int _objects;

        internal Facts(InspectionContext context)
        {
            _context = context;
            _scope = context.Scope;
            _index = new OdfStyleIndex(_scope);
            _resolver = new OdfStyleResolver(_index, _scope, OdpLimits.From(_scope.Limits));
            _summarizes = context.Options.IncludeContentSummary;
        }

        /// <summary>Gets or sets the part that is read. A flat file is read as the styles, which its one set of automatic styles belongs to.</summary>
        internal OdfStyleSource Source { get; set; } = OdfStyleSource.Styles;

        internal void ReadChild(XmlReader child)
        {
            if (OdfNamespaces.IsElement(child, OdfNamespace.Office, "master-styles") && !_hasMaster)
            {
                OdfXmlWalk.ReadChildren(child, ReadMaster);
                return;
            }

            if (OdfNamespaces.IsElement(child, OdfNamespace.Office, "body"))
            {
                _scriptsOver = true;
                OdfXmlWalk.ReadChildren(child, ReadBody);
                return;
            }

            if (Source == OdfStyleSource.Content || _context.Format == DocumentFormat.Fodp)
            {
                // The first one counts, and only one before the automatic styles, as in a load.
                bool isScripts = OdfNamespaces.IsElement(child, OdfNamespace.Office, "scripts");
                _hasScripts |= isScripts && !_scriptsOver && !child.IsEmptyElement;
                _scriptsOver |= isScripts || OdfNamespaces.IsElement(child, OdfNamespace.Office, "automatic-styles");
            }

            if (!_index.TryReadStyles(child, Source, IsWanted))
            {
                child.Skip();
            }
        }

        internal PresentationFacts Complete(string? contentName, bool hasMacroFiles, bool isSigned)
        {
            if (!_hasPresentation)
            {
                OdfErrors.ThrowCorrupt(
                    _scope.Diagnostics, _context.Format, OdfErrors.StructureCode, OdpPresentationLoader.NoPresentationMessage, new DiagnosticLocation(PartName: contentName));
            }

            return new PresentationFacts
            {
                HasMacros = hasMacroFiles || _hasScripts,
                HasDigitalSignatures = isSigned,
                SlideCount = _slides,
                DeckSize = _size,
                Content = _summarizes
                    ? new PresentationContentSummary
                    {
                        SlideCount = _slides,
                        HiddenSlideCount = _hiddenSlides,
                        NotesPageCount = _notes,
                        CommentCount = _comments,
                        ExternalRelationshipCount = _external,
                        EmbeddedObjectCount = _objects,
                    }
                    : null,
            };
        }

        // The page layouts have the slide size, and the styles of the pages say which slides are hidden.
        private bool IsWanted(XmlReader style)
        {
            return OdfNamespaces.IsElement(style, OdfNamespace.Style, "page-layout")
                || (_summarizes
                    && (OdfNamespaces.IsElement(style, OdfNamespace.Style, "style") || OdfNamespaces.IsElement(style, OdfNamespace.Style, "default-style"))
                    && OdfNamespaces.GetAttribute(style, OdfNamespace.Style, "family") == DrawingPageFamily);
        }

        private void ReadMaster(XmlReader child)
        {
            if (!_hasMaster && OdfNamespaces.IsElement(child, OdfNamespace.Style, "master-page"))
            {
                _hasMaster = true;
                OdfStyleElement? layout = OdfPageLayouts.Find(_index, _scope, OdfNamespaces.GetAttribute(child, OdfNamespace.Style, "page-layout-name"), null);
                if (OdfPageLayouts.ReadSize(_scope, layout, null, DeckSize.IsSlideExtent) is Size2D size)
                {
                    _size = new DeckSize(size.Width, size.Height);
                }
            }

            child.Skip();
        }

        private void ReadBody(XmlReader child)
        {
            if (_hasPresentation || !OdfNamespaces.IsElement(child, OdfNamespace.Office, "presentation"))
            {
                child.Skip();
                return;
            }

            _hasPresentation = true;
            OdfXmlWalk.ReadChildren(child, ReadPage);
        }

        private void ReadPage(XmlReader child)
        {
            _scope.Cancellation.ThrowIfCancellationRequested();
            if (!OdfNamespaces.IsElement(child, OdfNamespace.Draw, "page"))
            {
                child.Skip();
                return;
            }

            _slides++;
            if (!_summarizes)
            {
                child.Skip();
                return;
            }

            _hiddenSlides += IsHidden(OdfNamespaces.GetAttribute(child, OdfNamespace.Draw, "style-name")) ? 1 : 0;
            bool hasNotes = false;
            OdfXmlWalk.ReadChildren(child, item =>
            {
                hasNotes |= OdfNamespaces.IsElement(item, OdfNamespace.Presentation, "notes");
                _comments += OdfNamespaces.IsElement(item, OdfNamespace.Office, "annotation") || OdfNamespaces.IsElement(item, OdfNamespace.Officeooo, "annotation") ? 1 : 0;
                Count(item);
            });
            _notes += hasNotes ? 1 : 0;
        }

        private bool IsHidden(string? styleName)
        {
            string key = styleName ?? string.Empty;
            if (!_hidden.TryGetValue(key, out bool hidden))
            {
                var layers = OdfStyleLayers.Create(_resolver, _index);
                if (_resolver.TryFindReferenced(DrawingPageFamily, styleName, Source, null, out OdfStyle style))
                {
                    layers = layers.WithChain(style);
                }

                hidden = layers.WithDefault(DrawingPageFamily).TryResolve(new OdfPropertySpec(OdfPropertyGroup.DrawingPage, OdfNamespace.Presentation, "visibility"), out OdfEmittedValue visibility)
                    && visibility.Value.Trim() == "hidden";
                _hidden.Add(key, hidden);
            }

            return hidden;
        }

        // Counts in an element and what is in it; a document inside it (a chart, a formula) is another document.
        private void Count(XmlReader element)
        {
            int depth = element.Depth;
            bool isOpen = !element.IsEmptyElement && !IsInnerContent(element);
            CountElement(element);
            while (isOpen && !element.EOF && element.Depth > depth)
            {
                if (element.NodeType == XmlNodeType.Element)
                {
                    CountElement(element);
                }
                else
                {
                    _ = element.Read();
                }
            }

            if (isOpen && !element.EOF)
            {
                _ = element.Read();
            }
        }

        private void CountElement(XmlReader element)
        {
            if (IsInnerContent(element))
            {
                element.Skip();
                return;
            }

            _objects += OdfNamespaces.IsElement(element, OdfNamespace.Draw, "object-ole") ? 1 : 0;
            _external += OdfNamespaces.GetAttribute(element, OdfNamespace.Xlink, "href") is { } address && IsExternal(address) ? 1 : 0;
            _ = element.Read();
        }

        private static bool IsInnerContent(XmlReader element)
        {
            return OdfNamespaces.IsElement(element, OdfNamespace.Office, "document") || OdfNamespaces.IsElement(element, OdfNamespace.Office, "binary-data");
        }

        // A flat file has no inside, so each address in it that is not a fragment leads out of it.
        private bool IsExternal(string address)
        {
            return _context.Format == DocumentFormat.Fodp ? address.Length > 0 && address[0] != '#' : OdfDocumentContent.GetExternalTarget(null, address) is not null;
        }
    }
}
