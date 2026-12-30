// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace PowerSharp.Conformance.Ppt;

/// <summary>
/// What a package or an XML document in a record says (T22.26.02). A round-trip record and a <c>metroBlob</c> hold a ZIP file whose bytes depend on the program that compressed it, and the writer makes them
/// with the deterministic one of the library (FR-PPT-332). They are compared part by part, XML by its elements, attributes and text; the order of the attributes, the prefixes and the declaration say nothing.
/// </summary>
internal static class PackageContent
{
    /// <summary>Reads the content of data that is a package or an XML document, also behind the instance number that some round-trip records have in front.</summary>
    /// <param name="data">The data.</param>
    /// <param name="content">The content as text in UTF-8, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for a package or a document.</returns>
    public static bool TryRead(byte[] data, [NotNullWhen(true)] out byte[]? content)
    {
        content = null;
        try
        {
            if (data.AsSpan().StartsWith("PK\u0003\u0004"u8))
            {
                using var package = new ZipArchive(new MemoryStream(data, writable: false));
                var text = new StringBuilder();
                foreach (ZipArchiveEntry entry in package.Entries.OrderBy(static entry => entry.FullName, StringComparer.Ordinal))
                {
                    using Stream part = entry.Open();
                    using var copy = new MemoryStream();
                    part.CopyTo(copy);
                    byte[] bytes = copy.ToArray();
                    _ = text.Append("== ").Append(entry.FullName).Append('\n').Append(ReadXml(bytes) ?? Convert.ToHexString(bytes)).Append('\n');
                }

                content = Encoding.UTF8.GetBytes(text.ToString());
            }
            else if (data.AsSpan().StartsWith("<?xml"u8) && ReadXml(data) is { } document)
            {
                content = Encoding.UTF8.GetBytes(document);
            }
        }
        catch (InvalidDataException)
        {
            content = null;
        }

        return content is not null;
    }

    // A line for each start, text and end, or null when the data is no XML.
    private static string? ReadXml(byte[] data)
    {
        var text = new StringBuilder();
        string? space = null;
        bool isOpen = false;
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(data, writable: false), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            while (reader.Read())
            {
                // White space between elements says nothing, but as the only content of an element it is its text.
                if (reader.NodeType == XmlNodeType.EndElement && space is not null)
                {
                    _ = text.Append('"').Append(space).Append('\n');
                }

                space = null;
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        bool isEmpty = reader.IsEmptyElement;
                        _ = text.Append(CultureInfo.InvariantCulture, $"<{reader.NamespaceURI} {reader.LocalName}\n");
                        var attributes = new List<string>();
                        while (reader.MoveToNextAttribute())
                        {
                            if (reader.NamespaceURI != "http://www.w3.org/2000/xmlns/")
                            {
                                attributes.Add($"{reader.NamespaceURI} {reader.LocalName}={reader.Value}\n");
                            }
                        }

                        attributes.Sort(StringComparer.Ordinal);
                        _ = text.AppendJoin(string.Empty, attributes).Append(isEmpty ? ">\n" : string.Empty);
                        isOpen = !isEmpty;
                        continue;
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                        _ = text.Append('"').Append(reader.Value).Append('\n');
                        break;
                    case XmlNodeType.Whitespace:
                        space = isOpen ? reader.Value : null;
                        break;
                    case XmlNodeType.EndElement:
                        _ = text.Append(">\n");
                        break;
                    default:
                        break;
                }

                isOpen = false;
            }
        }
        catch (XmlException)
        {
            return null;
        }

        return text.ToString();
    }
}
