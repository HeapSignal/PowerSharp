// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.Text;
using System.Xml;

namespace PowerSharp.Export.Web.Html;

/// <summary>What a content security policy asks about in markup.</summary>
internal enum MarkupStyleKind
{
    /// <summary>Nothing more.</summary>
    None = 0,

    /// <summary>The value of a <c>style</c> attribute.</summary>
    Attribute,

    /// <summary>The text of a <c>style</c> element.</summary>
    Element,

    /// <summary>An <c>href</c> with a data URI.</summary>
    DataReference,
}

/// <summary>
/// Finds the styles and data URIs in well-formed XML markup without a document type (FR-WEB-007). The markup is that of our own writers; most of it is
/// outlines and pictures in attributes, which are passed over as a whole instead of being read as an XML reader does.
/// </summary>
/// <param name="markup">The markup.</param>
internal ref struct MarkupStyleReader(ReadOnlySpan<char> markup)
{
    private static readonly SearchValues<char> s_nameEnds = SearchValues.Create(" \t\r\n/>");

    private readonly ReadOnlySpan<char> _markup = markup;
    private int _position;
    private bool _isInTag;
    private bool _isStyle;

    /// <summary>Gets the value that was found: without escapes, and with the white space that an XML reader gives.</summary>
    internal ReadOnlySpan<char> Value { get; private set; }

    /// <summary>Goes to the next one.</summary>
    /// <returns>What it is.</returns>
    /// <exception cref="XmlException">The markup is not well-formed.</exception>
    internal MarkupStyleKind Read()
    {
        while (true)
        {
            MarkupStyleKind found = _isInTag ? ReadAttribute() : ReadTag();
            if (found != MarkupStyleKind.None || (!_isInTag && _position >= _markup.Length))
            {
                return found;
            }
        }
    }

    // Goes behind the name of the next element, or behind something that is none.
    private MarkupStyleKind ReadTag()
    {
        int start = _markup[_position..].IndexOf('<');
        if (start < 0)
        {
            _position = _markup.Length;
            return MarkupStyleKind.None;
        }

        _position += start + 1;
        ReadOnlySpan<char> rest = _markup[_position..];
        if (rest.StartsWith("!--", StringComparison.Ordinal))
        {
            _position += 3;
            _ = Through("-->");
        }
        else if (rest.StartsWith("![CDATA[", StringComparison.Ordinal))
        {
            _ = Through("]]>");
        }
        else if (rest.StartsWith("?", StringComparison.Ordinal))
        {
            _ = Through("?>");
        }
        else if (rest.StartsWith("/", StringComparison.Ordinal))
        {
            _ = Through(">");
        }
        else
        {
            int length = rest.IndexOfAny(s_nameEnds);
            if (length <= 0 || rest[0] == '!')
            {
                throw Malformed();
            }

            _isStyle = LocalName(rest[..length]).SequenceEqual("style");
            _isInTag = true;
            _position += length;
        }

        return MarkupStyleKind.None;
    }

    private MarkupStyleKind ReadAttribute()
    {
        ReadOnlySpan<char> rest = _markup[_position..];
        int start = rest.IndexOfAnyExcept(" \t\r\n");
        if (start < 0)
        {
            throw Malformed();
        }

        _position += start;
        rest = rest[start..];
        if (rest[0] is '>' or '/')
        {
            _isInTag = false;
            _ = Through(">");
            return rest[0] == '>' && _isStyle ? ReadText() : MarkupStyleKind.None;
        }

        int equals = rest.IndexOf('=');
        int open = equals < 0 ? -1 : rest.IndexOfAny('"', '\'');
        int length = open < 0 ? -1 : rest[(open + 1)..].IndexOf(rest[open]);
        if (length < 0)
        {
            throw Malformed();
        }

        ReadOnlySpan<char> name = rest[..equals].TrimEnd();
        ReadOnlySpan<char> value = rest.Slice(open + 1, length);
        _position += open + length + 2;
        if (name.SequenceEqual("style"))
        {
            Value = Decode(value, isAttribute: true);
            return MarkupStyleKind.Attribute;
        }

        if (name.EndsWith("href", StringComparison.Ordinal) && LocalName(name).SequenceEqual("href"))
        {
            // Only the start is looked at: the rest can be a picture of some megabytes.
            Value = Decode(value[..Math.Min(value.Length, 64)], isAttribute: true);
            return Value.StartsWith("data:", StringComparison.Ordinal) ? MarkupStyleKind.DataReference : MarkupStyleKind.None;
        }

        return MarkupStyleKind.None;
    }

    // The first text of a style element, as a text or as a CDATA section.
    private MarkupStyleKind ReadText()
    {
        ReadOnlySpan<char> rest = _markup[_position..];
        const string Section = "<![CDATA[";
        if (rest.StartsWith(Section, StringComparison.Ordinal))
        {
            _position += Section.Length;
            Value = Through("]]>");
            return MarkupStyleKind.Element;
        }

        int length = rest.IndexOf('<');
        if (length < 0)
        {
            throw Malformed();
        }

        _position += length;
        if (rest[..length].IndexOfAnyExcept(" \t\r\n") < 0)
        {
            return MarkupStyleKind.None;
        }

        Value = Decode(rest[..length], isAttribute: false);
        return MarkupStyleKind.Element;
    }

    // Goes behind an end and returns what comes before it.
    private ReadOnlySpan<char> Through(string end)
    {
        ReadOnlySpan<char> rest = _markup[_position..];
        int length = rest.IndexOf(end, StringComparison.Ordinal);
        if (length < 0)
        {
            throw Malformed();
        }

        _position += length + end.Length;
        return rest[..length];
    }

    private static ReadOnlySpan<char> LocalName(ReadOnlySpan<char> name)
    {
        return name[(name.IndexOf(':') + 1)..];
    }

    // Line ends become one character, which is a space in an attribute, and references the character that they stand for.
    private static ReadOnlySpan<char> Decode(ReadOnlySpan<char> text, bool isAttribute)
    {
        if (text.IndexOfAny(isAttribute ? "&\r\n\t" : "&\r") < 0)
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '&')
            {
                int length = text[i..].IndexOf(';');
                if (length < 0)
                {
                    // Cut off in the middle of a reference.
                    break;
                }

                Append(result, text.Slice(i + 1, length - 1));
                i += length;
                continue;
            }

            if (c == '\r')
            {
                i += i + 1 < text.Length && text[i + 1] == '\n' ? 1 : 0;
                c = '\n';
            }

            _ = result.Append(isAttribute && c is '\n' or '\t' ? ' ' : c);
        }

        return result.ToString();
    }

    private static void Append(StringBuilder result, ReadOnlySpan<char> reference)
    {
        if (reference.StartsWith("#", StringComparison.Ordinal))
        {
            bool isHex = reference.StartsWith("#x", StringComparison.Ordinal);
            if (!int.TryParse(reference[(isHex ? 2 : 1)..], isHex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out int number) || !Rune.IsValid(number))
            {
                throw Malformed();
            }

            _ = result.Append(new Rune(number).ToString());
            return;
        }

        _ = result.Append(reference switch
        {
            "amp" => '&',
            "lt" => '<',
            "gt" => '>',
            "quot" => '"',
            "apos" => '\'',
            _ => throw Malformed(),
        });
    }

    private static XmlException Malformed()
    {
        return new XmlException("The markup of a slide is not well-formed.");
    }
}
