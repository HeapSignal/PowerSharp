// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp;

/// <summary>
/// URL handling of hyperlinks (spec 07 FR-DOM-223, FR-DOM-228, FR-DOM-229): reading the scheme the way applications read it,
/// the RFC 3986 test <see cref="IsValidUri"/>, the unsafe-scheme check and the risk class of a URL string. The strings are
/// never altered; nothing here touches the network, the file system or <see cref="Uri"/>, whose results depend on the platform.
/// </summary>
internal static class HyperlinkUrl
{
    /// <summary>
    /// Reads the scheme of <paramref name="url"/> the way applications read it, in lower case. Control characters and spaces
    /// before it are skipped and tabs and line breaks inside it are ignored, so that <c>"\tjava\nscript:"</c> is found as well
    /// as <c>"JavaScript:"</c>. A string without a valid scheme, such as a relative reference, is not an error.
    /// </summary>
    /// <param name="url">The URL string, or <see langword="null"/>.</param>
    /// <returns>The lower-case scheme (RFC 3986 section 3.1 syntax), or <see langword="null"/> when there is none.</returns>
    internal static string? GetScheme(string? url)
    {
        if (url is null)
        {
            return null;
        }

        int start = 0;
        while (start < url.Length && url[start] <= ' ')
        {
            start++;
        }

        if (start >= url.Length || !char.IsAsciiLetter(url[start]))
        {
            return null;
        }

        int length = 0;
        int colon = -1;
        for (int i = start; i < url.Length; i++)
        {
            char c = url[i];
            if (c == ':')
            {
                colon = i;
                break;
            }

            if (c is '\t' or '\r' or '\n')
            {
                continue;
            }

            if (!(char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.'))
            {
                return null;
            }

            length++;
        }

        if (colon < 0)
        {
            return null;
        }

        return string.Create(length, (url, start, colon), static (span, state) =>
        {
            int written = 0;
            for (int i = state.start; i < state.colon; i++)
            {
                char c = state.url[i];
                if (c is '\t' or '\r' or '\n')
                {
                    continue;
                }

                span[written++] = char.IsAsciiLetterUpper(c) ? (char)(c | 0x20) : c;
            }
        });
    }

    /// <summary>Tells whether <paramref name="scheme"/> is <c>javascript</c>, <c>vbscript</c> or <c>data</c>, ignoring case.</summary>
    /// <param name="scheme">A scheme without the colon, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for an unsafe scheme.</returns>
    internal static bool IsUnsafeScheme(string? scheme)
    {
        return scheme is not null
            && (scheme.Equals("javascript", StringComparison.OrdinalIgnoreCase)
                || scheme.Equals("vbscript", StringComparison.OrdinalIgnoreCase)
                || scheme.Equals("data", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Tells whether the scheme of <paramref name="url"/>, read by <see cref="GetScheme"/>, is unsafe (FR-DOM-228).</summary>
    /// <param name="url">The URL string, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the URL has the scheme <c>javascript</c>, <c>vbscript</c> or <c>data</c>.</returns>
    internal static bool HasUnsafeScheme(string? url)
    {
        return IsUnsafeScheme(GetScheme(url));
    }

    /// <summary>
    /// Classifies a URL string (FR-DOM-229): an unsafe scheme, the <c>file</c> scheme, a drive-letter or UNC path or a relative
    /// reference is a file, a reference that only names a fragment of the same document (or is empty) is internal, and every
    /// other scheme is web.
    /// </summary>
    /// <param name="url">The URL string, or <see langword="null"/>, which is classified as internal.</param>
    /// <returns>The risk class.</returns>
    internal static HyperlinkRisk Classify(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return HyperlinkRisk.Internal;
        }

        string? scheme = GetScheme(url);
        if (scheme is null)
        {
            int start = 0;
            while (start < url.Length && url[start] <= ' ')
            {
                start++;
            }

            return start >= url.Length || url[start] == '#' ? HyperlinkRisk.Internal : HyperlinkRisk.ExternalFile;
        }

        if (IsUnsafeScheme(scheme))
        {
            return HyperlinkRisk.UnsafeScheme;
        }

        // A single letter is a drive letter ("C:\deck.pptx"), not a scheme.
        if (scheme.Length == 1 || scheme == "file")
        {
            return HyperlinkRisk.ExternalFile;
        }

        return HyperlinkRisk.ExternalWeb;
    }

    /// <summary>
    /// Tells whether <paramref name="url"/> is a URI reference of RFC 3986 section 4.1, that is an absolute URI or a relative
    /// reference, by the ABNF of the RFC: ASCII only, no spaces, no backslashes, percent signs only as escapes, and a
    /// well-formed host, port and IP literal. The empty string is a valid (same-document) reference.
    /// </summary>
    /// <param name="url">The string to test, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the string is a valid URI reference; <see langword="false"/> for <see langword="null"/>.</returns>
    internal static bool IsValidUri(string? url)
    {
        if (url is null)
        {
            return false;
        }

        ReadOnlySpan<char> rest = url;
        int hash = rest.IndexOf('#');
        if (hash >= 0)
        {
            if (!IsQueryOrFragment(rest[(hash + 1)..]))
            {
                return false;
            }

            rest = rest[..hash];
        }

        int question = rest.IndexOf('?');
        if (question >= 0)
        {
            if (!IsQueryOrFragment(rest[(question + 1)..]))
            {
                return false;
            }

            rest = rest[..question];
        }

        // A colon before the first slash starts a scheme; a relative reference cannot have one in its first segment.
        int colon = rest.IndexOf(':');
        int slash = rest.IndexOf('/');
        if (colon >= 0 && (slash < 0 || colon < slash))
        {
            if (!IsScheme(rest[..colon]))
            {
                return false;
            }

            rest = rest[(colon + 1)..];
        }

        if (rest.StartsWith("//", StringComparison.Ordinal))
        {
            rest = rest[2..];
            int end = rest.IndexOf('/');
            ReadOnlySpan<char> authority = end < 0 ? rest : rest[..end];
            if (!IsAuthority(authority))
            {
                return false;
            }

            rest = end < 0 ? default : rest[end..];
        }

        return IsPath(rest);
    }

    /// <summary>
    /// Makes the target of a relationship from an address that is no valid URI reference, as PowerPoint does when it saves such a link (measured in PowerPoint 16.118.1 for macOS): blanks and the characters that
    /// a URI forbids become percent escapes, a drive or a UNC path becomes a <c>file</c> URI, a backslash becomes a slash. Letters outside of ASCII and everything behind the first <c>#</c> stay as they are.
    /// </summary>
    /// <param name="url">The address.</param>
    /// <returns>The target, or <see langword="null"/> when the address has a host that no escape can make valid; PowerPoint then writes no relationship either.</returns>
    internal static string? ToTarget(string url)
    {
        url = url.Trim();
        var target = new StringBuilder(url.Length + 16);
        if (url.StartsWith(@"\\", StringComparison.Ordinal))
        {
            AppendEscaped(target.Append("file:"), url, isPath: true);
            return target.ToString();
        }

        if (IsDrivePath(url))
        {
            AppendEscaped(target.Append("file:///"), url, isPath: true);
            return target.ToString();
        }

        int hash = url.IndexOf('#', StringComparison.Ordinal);
        ReadOnlySpan<char> rest = hash < 0 ? url : url.AsSpan(0, hash);
        int colon = rest.IndexOf(':');
        if (colon > 0 && IsScheme(rest[..colon]))
        {
            _ = target.Append(rest[..(colon + 1)]);
            bool isFile = rest[..colon].Equals("file", StringComparison.OrdinalIgnoreCase);
            rest = rest[(colon + 1)..];
            if (isFile && rest.StartsWith("//", StringComparison.Ordinal) && IsDrivePath(rest[2..]))
            {
                _ = target.Append("///");
                rest = rest[2..];
            }
        }

        if (rest.StartsWith("//", StringComparison.Ordinal))
        {
            int length = rest[2..].IndexOfAny('/', '\\', '?');
            ReadOnlySpan<char> authority = length < 0 ? rest[2..] : rest.Slice(2, length);
            int at = authority.LastIndexOf('@');
            ReadOnlySpan<char> host = authority[(at + 1)..];
            foreach (char c in host)
            {
                if (c is <= ' ' or '\u007F' or '"' or '<' or '>' or '^' or '`' or '{' or '}' or '|' or '%')
                {
                    return null;
                }
            }

            _ = target.Append("//");
            AppendEscaped(target, authority[..(at + 1)], isPath: false);
            _ = target.Append(host);
            rest = rest[(2 + authority.Length)..];
        }

        AppendEscaped(target, rest, isPath: false);
        return hash < 0 ? target.ToString() : target.Append(url, hash, url.Length - hash).ToString();
    }

    /// <summary>
    /// Makes the target of a relationship from the path of a link to a file or a program. PowerPoint for Windows writes such a target with backslashes, so these alone do not make an address wrong; blanks and other characters that a
    /// URI forbids do, and then <see cref="ToTarget"/> repairs it. The title of a slide behind the <c>#</c> has blanks in the files of PowerPoint too and does not count.
    /// </summary>
    /// <param name="path">The path or address.</param>
    /// <returns>The target.</returns>
    internal static string ToFileTarget(string path)
    {
        int fragment = path.IndexOf('#', StringComparison.Ordinal);
        string file = fragment < 0 ? path : path[..fragment];
        return IsValidUri(file.Replace('\\', '/')) ? path : ToTarget(path) ?? path;
    }

    /// <summary>Makes the <c>file</c> address of an absolute path in the form of PowerPoint for Windows: the backslashes stay, blanks and the characters that a URI forbids become escapes.</summary>
    /// <param name="path">The path with a drive or a server.</param>
    /// <returns>The address, or <see langword="null"/> when the path is not absolute.</returns>
    internal static string? FromFilePath(string path)
    {
        if (!IsDrivePath(path) && !path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return null;
        }

        var address = new StringBuilder("file:///", path.Length + 24);
        foreach (Range part in path.AsSpan().Split('\\'))
        {
            if (part.Start.Value > 0)
            {
                _ = address.Append('\\');
            }

            // An escape in the path of a file is kept: the older versions wrote them, and a file name with the same characters is rare.
            ReadOnlySpan<char> name = path.AsSpan(part);
            for (int mark = name.IndexOfAny('#', '?'); mark >= 0; mark = name.IndexOfAny('#', '?'))
            {
                AppendEscaped(address, name[..mark], isPath: false);
                AppendEscaped(address, name.Slice(mark, 1), isPath: true);
                name = name[(mark + 1)..];
            }

            AppendEscaped(address, name, isPath: false);
        }

        return address.ToString();
    }

    /// <summary>Undoes <see cref="FromFilePath"/> for a path without its scheme.</summary>
    /// <param name="path">The path with escapes.</param>
    /// <returns>The path as the file system has it; unchanged when it would then be read as another one.</returns>
    internal static string UnescapeFilePath(string path)
    {
        string plain = Uri.UnescapeDataString(path);
        return FromFilePath(plain) is { } address && string.Equals(Uri.UnescapeDataString(address.AsSpan("file:///".Length).ToString()), plain, StringComparison.Ordinal) ? plain : path;
    }

    /// <summary>
    /// Makes the target of a link to a picture, a workbook, an object or media from the address that a caller gives. The target of a relationship is a URI (ECMA-376 part 2,
    /// 6.5.3.4), so an address such as <c>my files/a b.xlsx</c> is escaped as <see cref="ToTarget"/> does it; one that is a URI stays as it is.
    /// </summary>
    /// <param name="address">The address. The caller has checked that <see cref="Uri"/> takes it.</param>
    /// <returns>The target.</returns>
    internal static Uri ToLinkTarget(string address)
    {
        return new Uri(IsValidUri(address) ? address : ToTarget(address) ?? address, UriKind.RelativeOrAbsolute);
    }

    private static bool IsDrivePath(ReadOnlySpan<char> text)
    {
        return text.Length > 2 && char.IsAsciiLetter(text[0]) && text[1] == ':' && (text[2] is '\\' or '/');
    }

    // In the path of a file, a percent sign, a number sign and a question mark are characters like others. In a URI a percent sign that already starts an escape stays.
    private static void AppendEscaped(StringBuilder target, ReadOnlySpan<char> text, bool isPath)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            bool isEscape = c == '%' && !isPath && i + 2 < text.Length && char.IsAsciiHexDigit(text[i + 1]) && char.IsAsciiHexDigit(text[i + 2]);
            if (c == '\\')
            {
                _ = target.Append('/');
            }
            else if ((c == '%' && !isEscape) || c is <= ' ' or '\u007F' or '"' or '<' or '>' or '^' or '`' or '{' or '}' or '[' or ']' || (isPath && (c is '#' or '?')))
            {
                _ = target.Append(CultureInfo.InvariantCulture, $"%{(int)c:x2}");
            }
            else
            {
                _ = target.Append(c);
            }
        }
    }

    // scheme = ALPHA *( ALPHA / DIGIT / "+" / "-" / "." )
    private static bool IsScheme(ReadOnlySpan<char> scheme)
    {
        if (scheme.IsEmpty || !char.IsAsciiLetter(scheme[0]))
        {
            return false;
        }

        foreach (char c in scheme[1..])
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    // authority = [ userinfo "@" ] host [ ":" port ]
    private static bool IsAuthority(ReadOnlySpan<char> authority)
    {
        int at = authority.IndexOf('@');
        if (at >= 0)
        {
            if (!IsEscaped(authority[..at], allowColon: true, allowAt: false, allowSlashAndQuestion: false))
            {
                return false;
            }

            authority = authority[(at + 1)..];
        }

        if (!authority.IsEmpty && authority[0] == '[')
        {
            int close = authority.IndexOf(']');
            if (close < 0 || !IsIpLiteral(authority[1..close]))
            {
                return false;
            }

            ReadOnlySpan<char> after = authority[(close + 1)..];
            return after.IsEmpty || (after[0] == ':' && IsPort(after[1..]));
        }

        int portColon = authority.LastIndexOf(':');
        if (portColon >= 0)
        {
            if (!IsPort(authority[(portColon + 1)..]))
            {
                return false;
            }

            authority = authority[..portColon];
        }

        // reg-name (which also covers IPv4address): *( unreserved / pct-encoded / sub-delims )
        return IsEscaped(authority, allowColon: false, allowAt: false, allowSlashAndQuestion: false);
    }

    // port = *DIGIT
    private static bool IsPort(ReadOnlySpan<char> port)
    {
        foreach (char c in port)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    // IP-literal = "[" ( IPv6address / IPvFuture ) "]" (without the brackets)
    private static bool IsIpLiteral(ReadOnlySpan<char> literal)
    {
        if (literal.Length > 0 && literal[0] is 'v' or 'V')
        {
            return IsIpVersionFuture(literal);
        }

        return IsIPv6(literal);
    }

    // IPvFuture = "v" 1*HEXDIG "." 1*( unreserved / sub-delims / ":" )
    private static bool IsIpVersionFuture(ReadOnlySpan<char> literal)
    {
        int dot = literal.IndexOf('.');
        if (dot < 2 || dot == literal.Length - 1)
        {
            return false;
        }

        foreach (char c in literal[1..dot])
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        foreach (char c in literal[(dot + 1)..])
        {
            if (!(IsUnreserved(c) || IsSubDelimiter(c) || c == ':'))
            {
                return false;
            }
        }

        return true;
    }

    // IPv6address (RFC 3986 section 3.2.2): eight groups of h16, or fewer around one "::", the last two groups possibly an IPv4address.
    private static bool IsIPv6(ReadOnlySpan<char> address)
    {
        int groups = 0;
        bool compressed = false;
        int i = 0;
        if (address.StartsWith("::", StringComparison.Ordinal))
        {
            compressed = true;
            i = 2;
        }
        else if (address.Length > 0 && address[0] == ':')
        {
            return false;
        }

        while (i < address.Length)
        {
            int next = address[i..].IndexOf(':');
            bool last = next < 0;
            int end = last ? address.Length : i + next;
            ReadOnlySpan<char> token = address[i..end];
            if (last && token.Contains('.'))
            {
                if (!IsIPv4(token))
                {
                    return false;
                }

                groups += 2;
            }
            else
            {
                if (token.Length is 0 or > 4)
                {
                    return false;
                }

                foreach (char c in token)
                {
                    if (!char.IsAsciiHexDigit(c))
                    {
                        return false;
                    }
                }

                groups++;
            }

            if (last)
            {
                break;
            }

            i = end + 1;
            if (i == address.Length)
            {
                return false;
            }

            if (address[i] == ':')
            {
                if (compressed)
                {
                    return false;
                }

                compressed = true;
                i++;
            }
        }

        return compressed ? groups <= 7 : groups == 8;
    }

    // IPv4address = dec-octet "." dec-octet "." dec-octet "." dec-octet, no leading zeros.
    private static bool IsIPv4(ReadOnlySpan<char> address)
    {
        int octets = 0;
        while (true)
        {
            int dot = address.IndexOf('.');
            ReadOnlySpan<char> octet = dot < 0 ? address : address[..dot];
            if (octet.Length is 0 or > 3 || (octet.Length > 1 && octet[0] == '0'))
            {
                return false;
            }

            int value = 0;
            foreach (char c in octet)
            {
                if (!char.IsAsciiDigit(c))
                {
                    return false;
                }

                value = (value * 10) + (c - '0');
            }

            if (value > 255)
            {
                return false;
            }

            octets++;
            if (dot < 0)
            {
                return octets == 4;
            }

            address = address[(dot + 1)..];
        }
    }

    // path-abempty / path-absolute / path-noscheme / path-rootless / path-empty without an authority: *( pchar / "/" ).
    // The leading "//" of an authority and a colon in the first segment of a relative reference are handled by the caller.
    private static bool IsPath(ReadOnlySpan<char> path)
    {
        return IsEscaped(path, allowColon: true, allowAt: true, allowSlashAndQuestion: true, allowQuestion: false);
    }

    // query = *( pchar / "/" / "?" ), fragment = *( pchar / "/" / "?" )
    private static bool IsQueryOrFragment(ReadOnlySpan<char> text)
    {
        return IsEscaped(text, allowColon: true, allowAt: true, allowSlashAndQuestion: true, allowQuestion: true);
    }

    // Characters of unreserved / sub-delims and pct-encoded escapes, plus the optional ones of the arguments.
    private static bool IsEscaped(ReadOnlySpan<char> text, bool allowColon, bool allowAt, bool allowSlashAndQuestion, bool allowQuestion = false)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (IsUnreserved(c) || IsSubDelimiter(c))
            {
                continue;
            }

            switch (c)
            {
                case '%':
                    if (i + 2 >= text.Length || !char.IsAsciiHexDigit(text[i + 1]) || !char.IsAsciiHexDigit(text[i + 2]))
                    {
                        return false;
                    }

                    i += 2;
                    break;
                case ':' when allowColon:
                case '@' when allowAt:
                case '/' when allowSlashAndQuestion:
                case '?' when allowQuestion:
                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    private static bool IsUnreserved(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~';
    }

    private static bool IsSubDelimiter(char c)
    {
        return c is '!' or '$' or '&' or '\'' or '(' or ')' or '*' or '+' or ',' or ';' or '=';
    }
}
