// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Puts an empty group in the place of each graphic frame that refers to a VML drawing (<c>com:legacyDrawing</c>), for a Strict file, which has neither (spec 21 section 6.9, FR-PPTX-184).
/// </summary>
/// <remarks>
/// PowerPoint refuses a file with a frame whose <c>a:graphicData</c> is empty, and one with an animation of a shape that is missing (16.0 build 20729). It opens one with an empty group. The group has the
/// ID, the name, the alternative text and the place of the frame, so the animations, connectors and comments that name the frame stay valid.
/// </remarks>
internal static class StrictLegacyFrames
{
    /// <summary>Replaces the frames of a part.</summary>
    /// <param name="input">The XML of the part.</param>
    /// <param name="scope">The scope of the save.</param>
    /// <param name="partName">The part name, for diagnostics.</param>
    /// <param name="reportDropped">Called with the part name and the construct when there is such a frame; it may throw to refuse the save.</param>
    /// <returns>The new content, or <see langword="null"/> when the part has no such frame.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static Stream? Replace(Stream input, OperationScope scope, string partName, Action<string, string> reportDropped)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(partName);
        ArgumentNullException.ThrowIfNull(reportDropped);
        XDocument document;
        using (XmlReader reader = SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, scope, partName))
        {
            document = XDocument.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        }

        XElement[] found = [.. document.Descendants().Where(static element => Is(element, PptxNames.DrawingMl, "graphicData") && (string?)element.Attribute("uri") == GraphicDataUriTable.LegacyDiagramUri)];
        bool isChanged = false;
        foreach (XElement data in found)
        {
            if (data.Parent?.Parent is { } frame && Is(frame, PptxNames.PresentationMl, "graphicFrame"))
            {
                reportDropped(partName, "com:legacyDrawing");
                frame.ReplaceWith(CreateGroup(frame, data.Name.Namespace));
                isChanged = true;
            }
        }

        if (!isChanged)
        {
            return null;
        }

        var output = new MemoryStream();
        using (XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default))
        {
            document.Save(writer);
        }

        output.Position = 0;
        return output;
    }

    private static bool Is(XElement element, string transitionalNamespace, string localName)
    {
        return element.Name.LocalName == localName && OoxmlNamespaces.ToTransitional(element.Name.NamespaceName) == transitionalNamespace;
    }

    // The locks of a frame are others than those of a group, and a group is no placeholder, so both are left out.
    private static XElement CreateGroup(XElement frame, XNamespace a)
    {
        XNamespace p = frame.Name.Namespace;
        XElement? nonVisual = frame.Element(p + "nvGraphicFramePr");
        XElement? application = nonVisual?.Element(p + "nvPr");
        application?.Element(p + "ph")?.Remove();
        XElement? transform = frame.Element(p + "xfrm");
        XElement? offset = transform?.Element(a + "off");
        XElement? extent = transform?.Element(a + "ext");
        return new XElement(
            p + "grpSp",
            new XElement(p + "nvGrpSpPr", nonVisual?.Element(p + "cNvPr"), new XElement(p + "cNvGrpSpPr"), application ?? new XElement(p + "nvPr")),
            new XElement(
                p + "grpSpPr",
                frame.Attribute("bwMode"),
                offset is null || extent is null
                    ? null
                    : new XElement(a + "xfrm", transform!.Attributes(), offset, extent, new XElement(a + "chOff", offset.Attributes()), new XElement(a + "chExt", extent.Attributes()))),
            frame.Element(p + "extLst"));
    }
}
