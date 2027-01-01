// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Tells whether the fallbacks of a loaded Strict file have the Transitional names (FR-PPTX-183). PowerPoint 16.0 (build 20729) writes what is in an <c>mc:Fallback</c> of a Strict file so, and
/// declares the Transitional namespaces at the fallback.
/// </summary>
/// <remarks>A part is written as it was read: the first element of the Office vocabularies in a fallback decides. The source is read only when a part with a fallback is written.</remarks>
/// <param name="source">What the presentation was loaded from, or <see langword="null"/>.</param>
/// <param name="scope">The scope of the save.</param>
internal sealed class StrictFallbackForm(PptxSourcePackage? source, OperationScope scope)
{
    private readonly Dictionary<string, bool> _parts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Tells whether the content of the fallbacks of a part stays Transitional in Strict output.</summary>
    /// <param name="partName">The name of the part.</param>
    /// <returns><see langword="true"/> for a part of a Strict file whose fallbacks are Transitional.</returns>
    public bool IsTransitional(string partName)
    {
        if (source is null || source.Content.Tracker?.Conformance != OoxmlConformance.Strict)
        {
            return false;
        }

        if (!_parts.TryGetValue(partName, out bool isTransitional))
        {
            isTransitional = PartName.TryParse(partName, out PartName name, out _) && source.Package.GetPart(name) is { } part && Read(part);
            _parts.Add(partName, isTransitional);
        }

        return isTransitional;
    }

    private bool Read(OpcPart part)
    {
        try
        {
            using Stream content = part.OpenRead();
            using XmlReader reader = SafeXml.CreateReader(content, SafeXmlReaderOptions.Default, scope, part.Name.Value);
            int fallback = -1;
            while (reader.Read())
            {
                if (fallback >= 0 && reader.Depth <= fallback)
                {
                    fallback = -1;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (fallback < 0)
                {
                    if (reader.LocalName == "Fallback" && reader.NamespaceURI == PptxNames.MarkupCompatibility)
                    {
                        fallback = reader.Depth;
                    }
                }
                else if (OoxmlNamespaces.ToStrict(reader.NamespaceURI) != reader.NamespaceURI)
                {
                    return true;
                }
                else if (OoxmlNamespaces.ToTransitional(reader.NamespaceURI) != reader.NamespaceURI)
                {
                    return false;
                }
            }
        }
        catch (XmlException)
        {
            // A damaged part was reported when it was loaded.
        }

        return false;
    }
}
