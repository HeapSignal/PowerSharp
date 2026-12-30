// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Text;
using System.Xml;

namespace PowerSharp.Resources;

/// <summary>Opens the XML parts that are embedded in this assembly: the built-in themes and the parts of the default template.</summary>
internal static class EmbeddedXml
{
    private const int FirstLength = 1 << 17;

    /// <summary>
    /// Opens a part without the comments and the indentation of the source file, which would otherwise be kept as unknown content and saved with every new presentation.
    /// </summary>
    /// <param name="resourceName">The logical name of the resource.</param>
    /// <returns>The part in UTF-8, at its start.</returns>
    /// <exception cref="InvalidOperationException">The resource is missing, which is a defect of the build.</exception>
    public static MemoryStream Open(string resourceName)
    {
        using Stream resource = EmbeddedResources.Open(resourceName);
        var part = new MemoryStream();
        using (var reader = XmlReader.Create(resource, new XmlReaderSettings { IgnoreComments = true, IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
        using (var writer = XmlWriter.Create(part, new XmlWriterSettings { Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false) }))
        {
            writer.WriteNode(reader, defattr: false);
        }

        part.Position = 0;
        return part;
    }

    /// <summary>
    /// Reads a part without its comments and its indentation like <see cref="Open"/>, but without parsing it: for files that have neither CDATA nor a document type declaration, such as the SmartArt library.
    /// </summary>
    /// <param name="resourceName">The logical name of the resource.</param>
    /// <param name="length">The length of the part.</param>
    /// <returns>A buffer of <see cref="ArrayPool{T}.Shared"/> that begins with the part; the caller returns it.</returns>
    /// <exception cref="InvalidOperationException">The resource is missing, which is a defect of the build.</exception>
    public static byte[] Rent(string resourceName, out int length)
    {
        using Stream resource = EmbeddedResources.Open(resourceName);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(FirstLength);
        length = 0;
        while (resource.Read(buffer, length, buffer.Length - length) is > 0 and int read)
        {
            length += read;
            if (length == buffer.Length)
            {
                byte[] larger = ArrayPool<byte>.Shared.Rent(length * 2);
                buffer.AsSpan(0, length).CopyTo(larger);
                ArrayPool<byte>.Shared.Return(buffer);
                buffer = larger;
            }
        }

        length = Compact(buffer.AsSpan(0, length));
        return buffer;
    }

    // Moves the tags and the texts together. No attribute value has a '<', so only white space between two tags can stand between a '>' and the next '<' alone.
    private static int Compact(Span<byte> part)
    {
        int written = 0;
        int position = 0;
        while (position < part.Length)
        {
            int text = part[position..].IndexOf((byte)'<');
            text = text < 0 ? part.Length - position : text;
            if (part.Slice(position, text).ContainsAnyExcept(" \t\r\n"u8))
            {
                part.Slice(position, text).CopyTo(part[written..]);
                written += text;
            }

            position += text;
            ReadOnlySpan<byte> tag = part[position..];
            if (tag.StartsWith("<!--"u8))
            {
                position += tag.IndexOf("-->"u8) + 3;
                continue;
            }

            int end = tag.IndexOf((byte)'>') + 1;
            tag[..end].CopyTo(part[written..]);
            written += end;
            position += end;
        }

        return written;
    }
}
