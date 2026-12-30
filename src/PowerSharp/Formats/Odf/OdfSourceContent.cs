// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Xml;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Media;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Odf;

/// <summary>A file of the package that an element of a frame named.</summary>
/// <param name="Path">The path in the package.</param>
/// <param name="MediaType">The media type of the manifest, possibly empty.</param>
/// <param name="Id">The content in the blob store of the presentation.</param>
internal sealed record OdfSourceFile(string Path, string MediaType, BlobId Id);

/// <summary>
/// The pictures, the medium or the object of a frame as the ODF file had them (FR-ODP-371): the elements with their attributes and children, which the model does not have all of, and the picture that a
/// producer puts beside a table, a chart or an object for programs that cannot show it. It is written again only while nothing on the shape has changed, because such a picture shows what the shape was.
/// </summary>
/// <param name="Elements">The elements in the order of the frame; the table of a frame is not among them.</param>
/// <param name="Files">The files that the elements name, by the reference; a reference without a file names a document inside of the package.</param>
internal sealed record OdfSourceContent(IReadOnlyList<OdfStyleElement> Elements, IReadOnlyDictionary<string, OdfSourceFile> Files)
{
    /// <summary>Gets the package of the document that the first element refers to, with its media type, when the model does not have it: that of a formula.</summary>
    internal (BlobId Package, string MediaType)? Document { get; init; }

    /// <summary>Gets how the medium plays, for the element of a medium.</summary>
    internal MediaPlayback? Playback { get; init; }

    /// <summary>Gets what the references that lead out of the document lead to.</summary>
    internal IReadOnlyDictionary<string, Uri> Links { get; init; } = ImmutableDictionary<string, Uri>.Empty;

    /// <summary>Takes the elements of a frame.</summary>
    /// <param name="elements">The elements.</param>
    /// <param name="content">The files of the document.</param>
    /// <returns>The content, or <see langword="null"/> when an element names something that the package does not have.</returns>
    internal static OdfSourceContent? From(IReadOnlyList<OdfStyleElement> elements, OdfDocumentContent content)
    {
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(content);
        var files = new Dictionary<string, OdfSourceFile>(StringComparer.Ordinal);
        var links = new Dictionary<string, Uri>(StringComparer.Ordinal);
        foreach (OdfStyleElement element in elements)
        {
            if (ReferenceOf(element) is not { } href)
            {
                return null;
            }

            if (element.LocalName == "object" && content.FindSubdocument(href) is not null)
            {
                continue;
            }

            if (!content.TryGetFile(href, out BlobId id, out string path))
            {
                if (OdfDocumentContent.GetExternalTarget(content, href) is { } target)
                {
                    links[href] = target;
                    continue;
                }

                return null;
            }

            files[href] = new OdfSourceFile(path, content.MediaTypeOf(path), id);
        }

        return elements.Count > 0 ? new OdfSourceContent(elements, files) { Links = links } : null;
    }

    /// <summary>Gives the reference of an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The value of <c>xlink:href</c>, or <see langword="null"/>.</returns>
    internal static string? ReferenceOf(OdfStyleElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetAttribute(OdfNamespace.Xlink, "href")?.Trim() is { Length: > 0 } href ? href : null;
    }

    /// <summary>Takes the start tag of an element, without moving the reader.</summary>
    /// <param name="reader">The reader, on the start tag.</param>
    /// <returns>The element without children.</returns>
    internal static OdfStyleElement Head(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var attributes = new List<OdfStyleAttribute>();
        for (bool more = reader.MoveToFirstAttribute(); more; more = reader.MoveToNextAttribute())
        {
            if (reader.Prefix != "xmlns" && reader.Name != "xmlns")
            {
                attributes.Add(new OdfStyleAttribute(OdfNamespaces.Identify(reader.NamespaceURI), reader.NamespaceURI, reader.LocalName, reader.Prefix, reader.Value));
            }
        }

        _ = reader.MoveToElement();
        return new OdfStyleElement(reader.NamespaceURI, reader.LocalName, reader.Prefix, attributes, [], string.Empty);
    }

    /// <summary>Gives an element children.</summary>
    /// <param name="element">The element.</param>
    /// <param name="children">The children.</param>
    /// <returns>The element with them.</returns>
    internal static OdfStyleElement With(OdfStyleElement element, IReadOnlyList<OdfStyleElement> children)
    {
        ArgumentNullException.ThrowIfNull(element);
        return new OdfStyleElement(element.NamespaceUri, element.LocalName, element.Prefix, element.Attributes, children, element.Text);
    }

    /// <summary>Gives an element another reference.</summary>
    /// <param name="element">The element.</param>
    /// <param name="href">The reference in the new package.</param>
    /// <returns>The element with the reference.</returns>
    internal static OdfStyleElement Refer(OdfStyleElement element, string href)
    {
        ArgumentNullException.ThrowIfNull(element);
        List<OdfStyleAttribute> attributes =
            [.. element.Attributes.Select(attribute => attribute is { Namespace: OdfNamespace.Xlink, LocalName: "href" } ? attribute with { Value = href } : attribute)];
        if (element.GetAttribute(OdfNamespace.Xlink, "type") is null)
        {
            // An element of a flat file has its content inside of it, so it names no type; one that refers to a file has to.
            OdfStyleAttribute reference = attributes.Find(static attribute => attribute is { Namespace: OdfNamespace.Xlink, LocalName: "href" });
            attributes.Add(new OdfStyleAttribute(OdfNamespace.Xlink, reference.NamespaceUri, "type", reference.Prefix, "simple"));
        }

        return new OdfStyleElement(
            element.NamespaceUri,
            element.LocalName,
            element.Prefix,
            attributes,
            element.Children,
            element.Text);
    }
}
