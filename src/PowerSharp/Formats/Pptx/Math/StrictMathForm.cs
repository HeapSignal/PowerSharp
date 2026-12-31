// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>
/// Tells which namespace the equations of a loaded Strict file have (SR-MTH-057). The schema of ISO/IEC 29500-1 has a Strict one, and PowerPoint 16.0 (build 20729) leaves the Transitional one in the
/// Strict files that it saves.
/// </summary>
/// <remarks>
/// A part is written as it was read. A part without equations in the source follows the first part of the file that has some. The source is read only when a part with math is written.
/// </remarks>
/// <param name="source">What the presentation was loaded from, or <see langword="null"/>.</param>
/// <param name="scope">The scope of the save.</param>
internal sealed class StrictMathForm(PptxSourcePackage? source, OperationScope scope)
{
    private readonly Dictionary<string, bool?> _parts = new(StringComparer.OrdinalIgnoreCase);
    private bool? _file;

    /// <summary>Tells whether the math of a part stays in the Transitional namespace in Strict output.</summary>
    /// <param name="partName">The name of the part.</param>
    /// <returns><see langword="true"/> for a part of a Strict file whose equations are Transitional.</returns>
    public bool IsTransitional(string partName)
    {
        if (source is null || source.Content.Tracker?.Conformance != OoxmlConformance.Strict)
        {
            return false;
        }

        if (!_parts.TryGetValue(partName, out bool? form))
        {
            form = PartName.TryParse(partName, out PartName name, out _) && source.Package.GetPart(name) is { } part ? Read(part) : null;
            _parts.Add(partName, form);
        }

        return form ?? (_file ??= ReadFile());
    }

    private bool ReadFile()
    {
        foreach (OpcPart part in source!.Package.Parts)
        {
            if (Read(part) is { } form)
            {
                return form;
            }
        }

        return false;
    }

    // Whether the first element of Office Math is Transitional; null for a part without one, and for a part that cannot be read.
    private bool? Read(OpcPart part)
    {
        if (!ConformanceTranslator.IsTranslated(part.ContentType))
        {
            return null;
        }

        try
        {
            using Stream content = part.OpenRead();
            using XmlReader reader = SafeXml.CreateReader(content, SafeXmlReaderOptions.Default, scope, part.Name.Value);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && MathReader.IsMathNamespace(reader.NamespaceURI))
                {
                    return string.Equals(reader.NamespaceURI, MathReader.MathNamespace, StringComparison.Ordinal);
                }
            }
        }
        catch (XmlException)
        {
            // A damaged part was reported when it was loaded.
        }

        return null;
    }
}
