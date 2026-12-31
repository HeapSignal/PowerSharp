// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Meta;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Odf;

/// <summary>
/// Updates the properties of an OpenDocument presentation (FR-DOM-307, FR-ODP-396): the <c>office:meta</c> element is written from the edited properties, and every other file of the package keeps its compressed bytes. In a flat file the
/// element is replaced in the document. The generator stays, because readers judge the content by the program that wrote it.
/// </summary>
internal sealed class OdfPropertyUpdater : IPropertyUpdater
{
    private const string MetaName = "meta.xml";
    private const string ManifestName = "META-INF/manifest.xml";

    private OdfPropertyUpdater()
    {
    }

    internal static OdfPropertyUpdater Instance { get; } = new();

    /// <inheritdoc/>
    public IReadOnlyList<DocumentFormat> Formats => OdfInspector.Instance.Formats;

    /// <inheritdoc/>
    public void Update(InspectionContext context, PresentationMetadata properties, Stream output)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(output);
        if (context.Password is not null)
        {
            Refuse(context);
        }

        context.Source.Position = 0;
        if (context.Format == DocumentFormat.Fodp)
        {
            XmlDocument flat = Load(SafeXml.CreateReader(context.Source, FlatOdfReader.XmlOptions, context.Scope, null));
            ReplaceMeta(flat, properties, context);
            Save(flat, output);
            return;
        }

        var replaced = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
        var added = new List<KeyValuePair<string, ReadOnlyMemory<byte>>>();
        using (var package = OdfPackage.Open(context.Source, context.Scope))
        {
            if (package.TryGetEntry(MetaName, out ZipPackageEntry? entry))
            {
                XmlDocument meta = Load(OdfXmlReaderFactory.OpenPart(package.Zip, entry, context.Scope, out _));
                ReplaceMeta(meta, properties, context);
                replaced[MetaName] = ToBytes(meta);
            }
            else
            {
                added.Add(new(MetaName, Create(properties, OdfTargetProfile.From(new OdpSaveOptions()), null, null, context)));
                if (package.TryGetEntry(ManifestName, out ZipPackageEntry? manifest) && !package.GetManifest().TryGetEntry(MetaName, out _))
                {
                    replaced[ManifestName] = AddToManifest(Load(OdfXmlReaderFactory.OpenPart(package.Zip, manifest, context.Scope, out _)));
                }
            }
        }

        // The mimetype file stays the first.
        ZipPatcher.Rewrite(context.Source, output, replaced, added, "styles.xml", context.Scope);
    }

    // The checksum and the key of the file are in the manifest, and the file itself has to be stored without compression.
    private static void Refuse(InspectionContext context)
    {
        const string Message = "Updating the properties of an encrypted OpenDocument presentation is not implemented. Nothing was written. Load it with its password, change Properties and save it.";
        context.Scope.Diagnostics.ReportAndThrow(
            new Diagnostic
            {
                Code = FormatErrorCodes.Write,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.NotImplemented,
                Message = Message,
            },
            new FeatureNotSupportedException(FormatErrorCodes.Write, Message));
    }

    private static void ReplaceMeta(XmlDocument document, PresentationMetadata properties, InspectionContext context)
    {
        XmlElement root = document.DocumentElement!;
        XmlElement? old = root.ChildNodes.OfType<XmlElement>().FirstOrDefault(static child => child is { LocalName: "meta", NamespaceURI: OdfNamespaces.OfficeUri });
        string? generator = old?.ChildNodes.OfType<XmlElement>().FirstOrDefault(static child => child is { LocalName: "generator", NamespaceURI: OdfNamespaces.MetaUri })?.InnerText;
        OdfTemplateLink? template = null;
        if (old is not null)
        {
            var reader = new OdfMetaReader(context.Scope);
            using var element = new XmlNodeReader(old);
            _ = element.MoveToContent();
            reader.Read(element);
            template = reader.Template;
        }

        bool isLatest = string.Equals(root.GetAttribute("version", OdfNamespaces.OfficeUri), "1.4", StringComparison.Ordinal);
        var profile = OdfTargetProfile.From(new OdpSaveOptions { Version = isLatest ? OdfVersion.Odf14 : OdfVersion.Odf13, Flat = context.Format == DocumentFormat.Fodp });
        using var bytes = new MemoryStream(Create(properties, profile, generator, template, context));
        XmlElement written = Load(OdfXmlReaderFactory.Create(bytes, context.Scope, MetaName)).DocumentElement!.ChildNodes.OfType<XmlElement>().First();
        XmlNode imported = document.ImportNode(written, deep: true);
        _ = old is null ? root.PrependChild(imported) : root.ReplaceChild(imported, old);
    }

    private static byte[] Create(PresentationMetadata properties, OdfTargetProfile profile, string? generator, OdfTemplateLink? template, InspectionContext context)
    {
        using var part = new MemoryStream();
        OdfXmlPartWriter.Write(part, OdfRootKind.Meta, profile.Version, xml => OdfMetaWriter.Write(xml, properties, profile, context.Scope, generator, template), context.Scope);
        return part.ToArray();
    }

    private static byte[] AddToManifest(XmlDocument manifest)
    {
        XmlElement root = manifest.DocumentElement!;
        XmlElement entry = manifest.CreateElement(root.Prefix, "file-entry", OdfNamespaces.ManifestUri);
        _ = entry.SetAttribute("full-path", OdfNamespaces.ManifestUri, MetaName);
        _ = entry.SetAttribute("media-type", OdfNamespaces.ManifestUri, "text/xml");
        _ = root.AppendChild(entry);
        return ToBytes(manifest);
    }

    private static XmlDocument Load(XmlReader reader)
    {
        using (reader)
        {
            var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
            document.Load(reader);
            return document;
        }
    }

    private static byte[] ToBytes(XmlDocument document)
    {
        using var bytes = new MemoryStream();
        Save(document, bytes);
        return bytes.ToArray();
    }

    private static void Save(XmlDocument document, Stream output)
    {
        using XmlWriter writer = SafeXml.CreateWriter(output, new SafeXmlWriterOptions(WriteDeclaration: true, Standalone: false));
        document.DocumentElement!.WriteTo(writer);
    }
}
