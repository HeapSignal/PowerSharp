// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Packaging.Opc;

// References that break the syntax of part names in a way that leaves no doubt about the part they mean. Some producers write the
// name of a file where a reference belongs: with a space or a bracket, with the separator of Windows, or with an escape that needs none.
public readonly partial record struct PartName
{
    /// <summary>
    /// Writes a relative reference the way that the standard asks for: without white space around it (<c>xsd:anyURI</c>
    /// collapses it), with '/' for '\', with the unreserved characters that are percent-encoded as themselves, and with the ASCII characters that
    /// a path cannot hold percent-encoded. A query and a fragment are kept. It is meant for a text that <see cref="TryResolve(string, out PartName)"/> refused.
    /// </summary>
    /// <param name="text">The text as written.</param>
    /// <param name="normalized">The text in the form of the standard; it can still be no part name.</param>
    /// <returns><see langword="true"/> when the form differs from the text.</returns>
    internal static bool TryNormalizeReference(string text, out string normalized)
    {
        ReadOnlySpan<char> trimmed = text.AsSpan().Trim(" \t\r\n");
        if (trimmed.Length > MaxLength)
        {
            normalized = text;
            return false;
        }

        int end = trimmed.IndexOfAny('#', '?');
        ReadOnlySpan<char> path = end < 0 ? trimmed : trimmed[..end];
        normalized = string.Concat(NormalizePath(path), end < 0 ? default : trimmed[end..]);
        return !string.Equals(normalized, text, StringComparison.Ordinal);
    }

    private static string NormalizePath(ReadOnlySpan<char> path)
    {
        var builder = new StringBuilder(path.Length + 16);
        for (int i = 0; i < path.Length; i++)
        {
            char c = path[i];
            if (c == '%')
            {
                if (i + 2 < path.Length && char.IsAsciiHexDigit(path[i + 1]) && char.IsAsciiHexDigit(path[i + 2]))
                {
                    char octet = (char)((HexValue(path[i + 1]) << 4) | HexValue(path[i + 2]));
                    if (IsUnreserved(octet))
                    {
                        builder.Append(octet);
                    }
                    else
                    {
                        builder.Append(path.Slice(i, 3));
                    }

                    i += 2;
                }
                else
                {
                    builder.Append("%25");
                }
            }
            else if (c == '\\')
            {
                builder.Append('/');
            }
            else if (c is ' ' or '"' or '<' or '>' or '[' or ']' or '^' or '`' or '{' or '|' or '}')
            {
                builder.Append('%').Append(HexDigits[c >> 4]).Append(HexDigits[c & 0xF]);
            }
            else
            {
                // A control character stays, so that the reference is refused as before.
                builder.Append(c);
            }
        }

        return builder.ToString();
    }
}
