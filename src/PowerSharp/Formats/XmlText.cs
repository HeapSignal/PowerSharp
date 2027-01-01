// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml;

namespace PowerSharp.Formats;

/// <summary>Checks texts that a file holds as they are, without an escape for the characters that XML 1.0 forbids.</summary>
internal static class XmlText
{
    /// <summary>Tells whether every character of a text is one that XML 1.0 allows, and every surrogate has its other half.</summary>
    /// <param name="text">The text.</param>
    internal static bool IsValid(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (!XmlConvert.IsXmlChar(text[i]) && !(i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[++i], text[i - 1])))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Throws when a text has a character that XML 1.0 forbids.</summary>
    /// <param name="text">The text; <see langword="null"/> is valid.</param>
    /// <param name="paramName">The name of the parameter.</param>
    /// <exception cref="ArgumentException">The text has such a character.</exception>
    internal static void ThrowIfInvalid(string? text, string paramName)
    {
        if (!IsValid(text))
        {
            throw new ArgumentException("The text has a character that a file cannot hold.", paramName);
        }
    }

    /// <summary>Gives a text without the characters that XML 1.0 forbids: each becomes U+FFFD.</summary>
    /// <param name="text">The text.</param>
    internal static string Clean(string text)
    {
        if (IsValid(text))
        {
            return text;
        }

        char[] clean = text.ToCharArray();
        for (int i = 0; i < clean.Length; i++)
        {
            if (i + 1 < clean.Length && XmlConvert.IsXmlSurrogatePair(clean[i + 1], clean[i]))
            {
                i++;
            }
            else if (!XmlConvert.IsXmlChar(clean[i]))
            {
                clean[i] = '\uFFFD';
            }
        }

        return new string(clean);
    }
}
