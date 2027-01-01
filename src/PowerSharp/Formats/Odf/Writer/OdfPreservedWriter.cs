// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>Writes the content that was kept from an ODF file back to the element it came from (FR-ODP-393).</summary>
/// <remarks>
/// The payloads were read from a file and checked then: their text is well-formed and holds no document type. Attributes and elements that the writer makes itself
/// come first, so a payload never says the same thing twice.
/// </remarks>
internal static class OdfPreservedWriter
{
    // What the reader keeps of the styles of a shape, because its value in the model is not exact. It is no content of the shape.
    private static readonly HashSet<string> s_resources = new(StringComparer.Ordinal)
    {
        "graphic-properties", "hatch", "marker", "gradient", "opacity", "fill-image", "stroke-dash", "enhanced-geometry",
    };

    /// <summary>Tells whether an element stands for the whole shape: something that the model has no shape for.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> for a 3D scene and a control.</returns>
    private static bool IsWholeShape(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return IsElement(payload)
            && ((payload.LocalName == "scene" && OdfNamespaces.Identify(payload.NamespaceUri) == OdfNamespace.Dr3d)
                || (payload.LocalName == "control" && OdfNamespaces.Identify(payload.NamespaceUri) == OdfNamespace.Draw));
    }

    /// <summary>Writes the attributes that programs added in namespaces of their own.</summary>
    /// <param name="xml">The writer, in the start tag of the element.</param>
    /// <param name="node">The node.</param>
    /// <remarks>
    /// The attributes of ODF itself that the model does not have are about the look or the place that the element had, which may have changed; they are not written,
    /// and <see cref="WriteElements"/> counts them.
    /// </remarks>
    public static void WriteAttributes(XmlWriter xml, ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(node);
        if (!node.HasPreserved)
        {
            return;
        }

        var written = new HashSet<(string, string)>();
        foreach (PreservedPayload payload in node.Preserved)
        {
            if (payload is { Format: PreservedFormat.Odf, Kind: PreservedKind.Attribute, NamespaceUri.Length: > 0, Text: { } text }
                && IsForeign(payload)
                && written.Add((payload.NamespaceUri, payload.LocalName)))
            {
                string prefix = xml.LookupPrefix(payload.NamespaceUri) ?? string.Empty;
                xml.WriteAttributeString(prefix.Length > 0 ? prefix : "ns" + written.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), payload.LocalName, payload.NamespaceUri, text);
            }
        }
    }

    /// <summary>Writes the relative size of a frame, which the model has no place for.</summary>
    /// <param name="xml">The writer, in the start tag of the frame.</param>
    /// <param name="node">The shape, which has the size that it had in the file.</param>
    public static void WriteRelativeSize(XmlWriter xml, ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(node);
        if (!node.HasPreserved)
        {
            return;
        }

        foreach (PreservedPayload payload in node.Preserved)
        {
            if (payload is { Format: PreservedFormat.Odf, Kind: PreservedKind.Attribute, LocalName: "rel-width" or "rel-height", Text: { } text } && OdfNamespaces.Identify(payload.NamespaceUri) == OdfNamespace.Style)
            {
                MasterPageWriter.Attribute(xml, OdfNamespace.Style, payload.LocalName, text);
            }
        }
    }

    /// <summary>Writes the elements that were kept among the children of an element.</summary>
    /// <param name="xml">The writer, inside the element.</param>
    /// <param name="node">The node.</param>
    /// <param name="profile">Counts what is left out.</param>
    /// <param name="scope">The operation, for its limits.</param>
    /// <param name="hasContent">Whether the medium of the frame was written as it was (<see cref="OdfSourceContent"/>), so that its parameters are there already.</param>
    /// <param name="written">An element that is written elsewhere, or <see langword="null"/>.</param>
    /// <remarks>
    /// An element that names a style or a file of the document it comes from is left out and counted: the names mean something else in the new document, or nothing.
    /// </remarks>
    public static void WriteElements(XmlWriter xml, ModelNode node, OdfTargetProfile profile, OperationScope scope, bool hasContent = false, PreservedPayload? written = null)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(profile);
        if (!node.HasPreserved)
        {
            return;
        }

        foreach (PreservedPayload payload in node.Preserved)
        {
            if (payload.Format != PreservedFormat.Odf || ReferenceEquals(payload, written) || IsResource(payload) || IsListener(payload) || (payload.Kind == PreservedKind.Attribute && IsForeign(payload))
                || (hasContent && payload.LocalName == "param" && OdfNamespaces.Identify(payload.NamespaceUri) == OdfNamespace.Draw))
            {
                continue;
            }

            if (IsElement(payload) && !IsWholeShape(payload) && IsSelfContained(payload))
            {
                WriteElement(xml, payload, scope);
            }
            else
            {
                profile.Omit(OdfTargetProfile.OmissionCode, "kept." + payload.LocalName);
            }
        }
    }

    /// <summary>Finds the listeners of a shape for events that the model does not have. They have an element around them.</summary>
    /// <param name="node">The shape.</param>
    /// <returns>The listeners.</returns>
    internal static IReadOnlyList<PreservedPayload> FindListeners(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.HasPreserved ? [.. node.Preserved.Where(static payload => IsListener(payload) && IsSelfContained(payload))] : [];
    }

    private static bool IsListener(PreservedPayload payload)
    {
        return payload.Format == PreservedFormat.Odf && payload.LocalName == "event-listener" && IsElement(payload);
    }

    /// <summary>Writes one kept element.</summary>
    /// <param name="xml">The writer.</param>
    /// <param name="payload">The element.</param>
    /// <param name="scope">The operation, for its limits.</param>
    public static void WriteElement(XmlWriter xml, PreservedPayload payload, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(scope);
        using XmlReader reader = OdfPayloadXml.Open(payload, scope);
        if (reader.NodeType == XmlNodeType.Element)
        {
            xml.WriteNode(reader, false);
        }
    }

    /// <summary>Writes the children of a kept element whose styles belong to the document that it came from, with the names that the styles have now.</summary>
    /// <param name="xml">The writer, inside the start element that stands for the kept one.</param>
    /// <param name="payload">The element.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="findStyle">Gives the new name of a style, by its family and its name, or <see langword="null"/> when the style is not written. The family <c>list</c> is that of list styles.</param>
    /// <returns><see langword="false"/> when the element refers to something that is not written; nothing was written then.</returns>
    internal static bool TryWriteChildren(XmlWriter xml, PreservedPayload payload, OperationScope scope, Func<string, string, string?> findStyle)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(findStyle);
        if (!Copy(null))
        {
            return false;
        }

        return Copy(xml);

        bool Copy(XmlWriter? target)
        {
            using XmlReader reader = OdfPayloadXml.Open(payload, scope);
            if (reader.NodeType != XmlNodeType.Element)
            {
                return false;
            }

            int depth = reader.Depth;
            bool more = !reader.IsEmptyElement && reader.Read();
            for (; more && reader.Depth > depth; more = reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        bool isEmpty = reader.IsEmptyElement;
                        target?.WriteStartElement(reader.Prefix, reader.LocalName, reader.NamespaceURI);
                        if (!CopyAttributes(reader, target, findStyle))
                        {
                            return false;
                        }

                        if (isEmpty)
                        {
                            target?.WriteEndElement();
                        }

                        break;
                    case XmlNodeType.EndElement:
                        target?.WriteEndElement();
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace:
                        target?.WriteString(reader.Value);
                        break;
                }
            }

            return true;
        }
    }

    private static bool CopyAttributes(XmlReader reader, XmlWriter? target, Func<string, string, string?> findStyle)
    {
        string element = reader.LocalName;
        for (bool more = reader.MoveToFirstAttribute(); more; more = reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI == "http://www.w3.org/2000/xmlns/")
            {
                continue;
            }

            string? value = reader.Value;
            if (reader.LocalName.EndsWith("style-name", StringComparison.Ordinal) || reader.LocalName == "style-override")
            {
                string? family = (OdfNamespaces.Identify(reader.NamespaceURI), reader.LocalName) switch
                {
                    (OdfNamespace.Draw, "style-name") => "graphic",
                    (OdfNamespace.Presentation, "style-name") => "presentation",
                    (OdfNamespace.Draw, "text-style-name") => "paragraph",
                    (OdfNamespace.Text, "style-name") when element is "p" or "h" => "paragraph",
                    (OdfNamespace.Text, "style-name") when element is "span" => "text",
                    (OdfNamespace.Text, "style-name") when element is "list" => "list",
                    (OdfNamespace.Text, "style-override") => "list",
                    _ => null,
                };
                value = family is null ? null : findStyle(family, value);
            }
            else if (reader.LocalName is "href" or "class-names" or "id" or "continue-list")
            {
                value = null;
            }

            if (value is null)
            {
                return false;
            }

            target?.WriteAttributeString(reader.Prefix, reader.LocalName, reader.NamespaceURI, value);
        }

        _ = reader.MoveToElement();
        return true;
    }

    private static bool IsElement(PreservedPayload payload)
    {
        return payload is { Format: PreservedFormat.Odf, Kind: PreservedKind.Element };
    }

    private static bool IsForeign(PreservedPayload payload)
    {
        return OdfNamespaces.Identify(payload.NamespaceUri) == OdfNamespace.Unknown;
    }

    private static bool IsSelfContained(PreservedPayload payload)
    {
        return payload.Text is { } text && !text.Contains("style-name=", StringComparison.Ordinal) && !text.Contains("href=", StringComparison.Ordinal);
    }

    private static bool IsResource(PreservedPayload payload)
    {
        return s_resources.Contains(payload.LocalName) && OdfNamespaces.Identify(payload.NamespaceUri) is OdfNamespace.Style or OdfNamespace.Draw;
    }
}
